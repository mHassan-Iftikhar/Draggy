import Accelerate
import AppKit
import AVFoundation
import CoreImage
import ImageIO
import PDFKit
import Vision

struct Failure: LocalizedError { let errorDescription: String?; init(_ s: String) { errorDescription = s } }

/// Finds the conversion engines on this Mac and runs the conversions. Call `convert` off the main thread.
enum Engine {
    // MARK: engines

    private static func firstExisting(_ p: [String]) -> String? { p.first { FileManager.default.isExecutableFile(atPath: $0) } }
    static let ffmpeg: String? = ProcessInfo.processInfo.environment["DRAGGY_NO_FFMPEG"] != nil ? nil
        : firstExisting(["/opt/homebrew/bin/ffmpeg", "/usr/local/bin/ffmpeg", "/opt/local/bin/ffmpeg", NSHomeDirectory() + "/bin/ffmpeg"])
    static let soffice = firstExisting(["/Applications/LibreOffice.app/Contents/MacOS/soffice", NSHomeDirectory() + "/Applications/LibreOffice.app/Contents/MacOS/soffice"])

    /// Encoders the installed ffmpeg was built with: builds differ, so the wheel only offers what really works.
    static let encoders: Set<String> = {
        guard let f = ffmpeg, let out = try? run(f, ["-hide_banner", "-encoders"]) else { return [] }
        return Set(out.split(separator: "\n").compactMap { l -> String? in
            let p = l.split(separator: " ")
            return p.count >= 2 && p[0].count == 6 ? String(p[1]) : nil
        })
    }()
    private static func has(_ names: String...) -> String? { names.first { encoders.contains($0) } }
    private static let writable = Set((CGImageDestinationCopyTypeIdentifiers() as? [String]) ?? [])
    private static let uti = ["png": "public.png", "jpg": "public.jpeg", "heic": "public.heic", "gif": "com.compuserve.gif", "tiff": "public.tiff",
                              "bmp": "com.microsoft.bmp", "ico": "com.microsoft.ico", "tga": "com.truevision.tga-image", "avif": "public.avif"]

    static func can(_ id: String, _ u: URL) -> Bool {
        let ext = Formats.normExt(u), ff = ffmpeg != nil
        switch Formats.kind(u) {
        case .image:
            if id == "removebg" { if #available(macOS 14, *) { return true } else { return false } }
            if id.hasPrefix("tool:") || id == "pdf" || id == "webp" { return true }
            if let t = uti[id], writable.contains(t) { return true }
            if id == "avif" { return has("libsvtav1", "libaom-av1") != nil }
            if id == "jxl" { return has("libjxl") != nil }
            return false
        case .audio:
            let native = ["mp3", "wav", "flac", "aac", "m4a", "aiff", "m4r", "caf"].contains(ext)
            switch id {
            case "wav", "flac", "m4a", "aiff", "tool:compress": return native || ff
            case "mp3": return has("libmp3lame") != nil
            case "ogg": return has("libvorbis", "vorbis") != nil
            case "opus": return has("libopus") != nil
            default: return id.hasPrefix("tool:") && ff
            }
        case .video:
            let native = ["mp4", "mov", "m4v"].contains(ext)
            switch id {
            case "mp4", "mov", "m4v", "mp4:hevc", "gif", "m4a", "tool:compress", "tool:resize", "tool:mute", "tool:trim", "tool:frame": return native || ff
            case "mp3": return has("libmp3lame") != nil
            case "webm": return has("libvpx-vp9") != nil && has("libopus", "libvorbis") != nil
            case "mp4:av1": return has("libsvtav1", "libaom-av1") != nil
            default: return ff
            }
        case .document, .pdf: return true
        case .sheet, .slides: return soffice != nil
        case .unknown: return false
        }
    }

    // MARK: running tools

    @discardableResult
    static func run(_ exe: String, _ args: [String]) throws -> String {
        let p = Process(), out = Pipe()
        p.executableURL = URL(fileURLWithPath: exe); p.arguments = args
        p.standardInput = FileHandle.nullDevice; p.standardOutput = out; p.standardError = out
        try p.run()
        let data = out.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        let text = String(decoding: data, as: UTF8.self)
        if p.terminationStatus != 0 {
            let last = text.split(separator: "\n").last.map(String.init) ?? "exit code \(p.terminationStatus)"
            throw Failure(URL(fileURLWithPath: exe).lastPathComponent + ": " + last)
        }
        return text
    }

    private static func ff(_ args: [String]) throws {
        guard let f = ffmpeg else { throw Failure("This needs ffmpeg. Install it with: brew install ffmpeg") }
        try run(f, ["-hide_banner", "-nostdin", "-loglevel", "error", "-y"] + args)
    }

    private static func tempPNG() -> URL { FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".png") }

    // MARK: output names

    /// Runs `body` on a hidden temp file, then gives it a name that isn't taken. Never overwrites anything.
    private static func write(_ src: URL, _ dir: URL?, _ suffix: String, _ ext: String, _ body: (URL) throws -> Void) throws -> URL {
        let folder = dir ?? src.deletingLastPathComponent(), fm = FileManager.default
        let tmp = folder.appendingPathComponent(".draggy-\(UUID().uuidString).\(ext)")
        defer { try? fm.removeItem(at: tmp) }
        try body(tmp)
        guard let size = (try? fm.attributesOfItem(atPath: tmp.path))?[.size] as? Int, size > 0 else { throw Failure("Nothing was written") }
        let base = src.deletingPathExtension().lastPathComponent + suffix
        for n in 0..<10000 {
            let to = folder.appendingPathComponent(base + (n == 0 ? "" : " (\(n))") + "." + ext)
            if fm.fileExists(atPath: to.path) { continue }
            do { try fm.moveItem(at: tmp, to: to); return to }
            catch { if fm.fileExists(atPath: to.path) { continue }; throw error }
        }
        throw Failure("Couldn't find a free file name")
    }

    /// Converts one file. `spec` is a format id, or a tool with options: "tool:resize?mode=long&px=1920".
    static func convert(_ src: URL, _ spec: String, to dir: URL?) throws -> [URL] {
        let parts = spec.split(separator: "?", maxSplits: 1).map(String.init)
        var o: [String: String] = [:]
        if parts.count > 1 {
            for kv in parts[1].split(separator: "&") {
                let p = kv.split(separator: "=", maxSplits: 1)
                if p.count == 2 { o[String(p[0])] = String(p[1]) }
            }
        }
        let id = parts[0]
        switch Formats.kind(src) {
        case .image: return [try image(src, id, o, dir)]
        case .audio: return [try audio(src, id, o, dir)]
        case .video: return [try video(src, id, o, dir)]
        case .document: return [try document(src, id, dir)]
        case .pdf: return try pdf(src, id, dir)
        case .sheet, .slides: return [try office(src, id, dir)]
        case .unknown: throw Failure("Draggy doesn't know this kind of file")
        }
    }

    private static func notBigger(_ u: URL, than src: URL) throws -> URL {
        func size(_ x: URL) -> Int { ((try? FileManager.default.attributesOfItem(atPath: x.path))?[.size] as? Int) ?? 0 }
        if size(u) >= size(src) && size(src) > 0 {
            try? FileManager.default.removeItem(at: u)
            throw Failure("Already as small as it gets")
        }
        return u
    }

    // MARK: images

    private static let ci = CIContext()

    /// Reads any picture upright (EXIF orientation applied) at full size.
    static func readImage(_ u: URL) throws -> CGImage {
        if Formats.normExt(u) == "svg" {
            guard let img = NSImage(contentsOf: u), img.size.width > 0, img.size.height > 0 else { throw Failure("Couldn't read this SVG") }
            let k = max(2, 1024 / max(img.size.width, img.size.height))
            let c = try canvas(Int(img.size.width * k), Int(img.size.height * k), opaque: false)
            NSGraphicsContext.saveGraphicsState()
            defer { NSGraphicsContext.restoreGraphicsState() }
            NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
            img.draw(in: NSRect(x: 0, y: 0, width: c.width, height: c.height))
            return try made(c)
        }
        if let s = CGImageSourceCreateWithURL(u as CFURL, nil), CGImageSourceGetCount(s) > 0 {
            // Icons hold several sizes: take the largest.
            var best = 0, side = 0
            let count = ["ico", "icns"].contains(Formats.normExt(u)) ? CGImageSourceGetCount(s) : 1
            for i in 0..<count {
                let p = CGImageSourceCopyPropertiesAtIndex(s, i, nil) as? [CFString: Any]
                let m = max(p?[kCGImagePropertyPixelWidth] as? Int ?? 0, p?[kCGImagePropertyPixelHeight] as? Int ?? 0)
                if m > side { side = m; best = i }
            }
            let opt: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true,
                                        kCGImageSourceThumbnailMaxPixelSize: max(side, 1)]
            if side > 0, let img = CGImageSourceCreateThumbnailAtIndex(s, best, opt as CFDictionary) { return img }
        }
        guard ffmpeg != nil else { throw Failure("macOS can't read this picture") }
        let tmp = tempPNG()
        defer { try? FileManager.default.removeItem(at: tmp) }
        try ff(["-i", u.path, "-frames:v", "1", tmp.path])
        guard let s = CGImageSourceCreateWithURL(tmp as CFURL, nil),
              let img = CGImageSourceCreateImageAtIndex(s, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary) else { throw Failure("Couldn't read this picture") }
        return img
    }

    private static func canvas(_ w: Int, _ h: Int, opaque: Bool) throws -> CGContext {
        let info = opaque ? CGImageAlphaInfo.noneSkipLast : CGImageAlphaInfo.premultipliedLast
        guard let c = CGContext(data: nil, width: max(1, w), height: max(1, h), bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: info.rawValue) else { throw Failure("Not enough memory for this picture") }
        c.interpolationQuality = .high
        if opaque { c.setFillColor(CGColor(red: 1, green: 1, blue: 1, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height)) }
        return c
    }
    private static func made(_ c: CGContext) throws -> CGImage {
        guard let i = c.makeImage() else { throw Failure("Couldn't draw the picture") }
        return i
    }
    private static func redraw(_ i: CGImage, opaque: Bool) throws -> CGImage {
        let c = try canvas(i.width, i.height, opaque: opaque)
        c.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height))
        return try made(c)
    }
    private static func hasAlpha(_ i: CGImage) -> Bool { i.alphaInfo != .none && i.alphaInfo != .noneSkipFirst && i.alphaInfo != .noneSkipLast }
    private static func render(_ c: CIImage, opaque: Bool) throws -> CGImage {
        guard let i = ci.createCGImage(c, from: c.extent, format: .RGBA8, colorSpace: CGColorSpace(name: CGColorSpace.sRGB)) else { throw Failure("Couldn't process the picture") }
        return opaque ? try redraw(i, opaque: true) : i
    }

    /// Scales to exactly w × h. "fill" crops to fill, "pad" fits inside, anything else stretches.
    static func sized(_ i: CGImage, _ w: Int, _ h: Int, _ fit: String = "stretch") throws -> CGImage {
        let c = try canvas(w, h, opaque: !hasAlpha(i))
        let W = CGFloat(w), H = CGFloat(h), iw = CGFloat(i.width), ih = CGFloat(i.height)
        var r = CGRect(x: 0, y: 0, width: W, height: H)
        if fit == "fill" || fit == "pad" {
            let k = fit == "fill" ? max(W / iw, H / ih) : min(W / iw, H / ih)
            r = CGRect(x: (W - iw * k) / 2, y: (H - ih * k) / 2, width: iw * k, height: ih * k)
        }
        c.draw(i, in: r)
        return try made(c)
    }
    private static func longest(_ i: CGImage, _ px: Int) throws -> CGImage {
        let m = max(i.width, i.height)
        if px <= 0 || m <= px { return i }
        let k = Double(px) / Double(m)
        return try sized(i, max(1, Int((Double(i.width) * k).rounded())), max(1, Int((Double(i.height) * k).rounded())))
    }

    static func save(_ img: CGImage, _ ext: String, _ q: Double, _ to: URL) throws {
        let i = ["jpg", "bmp", "pdf"].contains(ext) && hasAlpha(img) ? try redraw(img, opaque: true) : img
        if ext == "pdf" {
            let k = min(1, 842 / CGFloat(max(i.width, i.height)))
            var box = CGRect(x: 0, y: 0, width: CGFloat(i.width) * k, height: CGFloat(i.height) * k)
            guard let c = CGContext(to as CFURL, mediaBox: &box, nil) else { throw Failure("Couldn't create the PDF") }
            c.beginPDFPage(nil); c.draw(i, in: box); c.endPDFPage(); c.closePDF()
            return
        }
        if ext == "webp" { try webp(i, q).write(to: to); return }
        if ext == "jxl" || (ext == "avif" && !writable.contains("public.avif")) {
            let tmp = tempPNG()
            defer { try? FileManager.default.removeItem(at: tmp) }
            try save(i, "png", 1, tmp)
            if ext == "jxl" {
                try ff(["-i", tmp.path, "-c:v", "libjxl", "-q:v", "\(Int(q * 100))", to.path])
            } else {
                try ff(["-i", tmp.path, "-c:v", has("libsvtav1", "libaom-av1") ?? "libaom-av1", "-crf", "28", "-vf", even, "-pix_fmt", "yuv420p", "-frames:v", "1", to.path])
            }
            return
        }
        guard let type = uti[ext] else { throw Failure("Can't write \(ext.uppercased())") }
        let sizes = ext == "ico" ? [256, 128, 48, 32, 16] : [0]
        guard let d = CGImageDestinationCreateWithURL(to as CFURL, type as CFString, sizes.count, nil) else { throw Failure("Can't write \(ext.uppercased())") }
        let full = ext == "ico" && !hasAlpha(i) ? try redraw(i, opaque: false) : i
        for s in sizes {
            CGImageDestinationAddImage(d, s == 0 ? full : try sized(full, s, s, "pad"), [kCGImageDestinationLossyCompressionQuality: q] as CFDictionary)
        }
        guard CGImageDestinationFinalize(d) else { throw Failure("Couldn't write \(ext.uppercased())") }
    }

    /// macOS can read WebP but not write it, so Google's libwebp is built into the app.
    private static func webp(_ i: CGImage, _ q: Double) throws -> Data {
        guard max(i.width, i.height) <= 16383 else { throw Failure("WebP pictures can't be larger than 16383 pixels") }
        let c = try canvas(i.width, i.height, opaque: false)
        c.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height))
        guard let px = c.data else { throw Failure("Not enough memory for this picture") }
        var b = vImage_Buffer(data: px, height: vImagePixelCount(i.height), width: vImagePixelCount(i.width), rowBytes: c.bytesPerRow)
        var flat = b
        vImageUnpremultiplyData_RGBA8888(&b, &flat, vImage_Flags(kvImageNoFlags))
        var out: UnsafeMutablePointer<UInt8>?
        let n = WebPEncodeRGBA(px.assumingMemoryBound(to: UInt8.self), Int32(i.width), Int32(i.height), Int32(c.bytesPerRow), Float(q * 100), &out)
        defer { WebPFree(out) }
        guard n > 0, let o = out else { throw Failure("Couldn't write WEBP") }
        return Data(bytes: o, count: n)
    }

    private static func image(_ src: URL, _ id: String, _ o: [String: String], _ dir: URL?) throws -> URL {
        let img = try readImage(src), solid = !hasAlpha(img)
        // Tools keep the original format when it can be written, and fall back to PNG or JPG.
        let same = Formats.normExt(src)
        let keep = same != "ico" && (uti[same] != nil || same == "webp") && can(same, src) ? same : (solid ? "jpg" : "png")
        func out(_ i: CGImage, _ suffix: String, _ ext: String? = nil, _ q: Double = 0.92) throws -> URL {
            try write(src, dir, suffix, ext ?? keep) { try save(i, ext ?? keep, q, $0) }
        }
        let c = CIImage(cgImage: img)
        switch id {
        case "removebg": return try out(try cutout(img), " (no bg)", "png")
        case "tool:rotate": return try out(try render(c.oriented(.right), opaque: solid), " (rotated)")
        case "tool:flip": return try out(try render(c.oriented(.upMirrored), opaque: solid), " (flipped)")
        case "tool:bw": return try out(try render(c.applyingFilter("CIPhotoEffectMono"), opaque: solid), " (b&w)")
        case "tool:enhance":
            var e = c
            for f in c.autoAdjustmentFilters(options: [.redEye: false]) { f.setValue(e, forKey: kCIInputImageKey); e = f.outputImage ?? e }
            return try out(try render(e.cropped(to: c.extent), opaque: solid), " (enhanced)")
        case "tool:crop":
            let w = Int(o["w"] ?? "") ?? 1080, h = Int(o["h"] ?? "") ?? 1080
            guard (1...20000).contains(w), (1...20000).contains(h) else { throw Failure("Pick a size between 1 and 20000 pixels") }
            return try out(try sized(img, w, h, "fill"), " (\(w)x\(h))")
        case "tool:resize":
            if o["mode"] == "pct" {
                let k = (Double(o["pct"] ?? "") ?? 50) / 100
                return try out(try sized(img, max(1, Int(Double(img.width) * k)), max(1, Int(Double(img.height) * k))), " (resized)")
            }
            return try out(try longest(img, Int(o["px"] ?? "") ?? 1920), " (resized)")
        case "tool:compress":
            let small = try longest(img, Int(o["max"] ?? "") ?? 2560), q = (Double(o["q"] ?? "") ?? 72) / 100
            return try notBigger(try out(small, " (compressed)", solid ? "jpg" : "webp", q), than: src)
        default: return try out(img, "", id, 0.9)
        }
    }

    private static func cutout(_ img: CGImage) throws -> CGImage {
        guard #available(macOS 14, *) else { throw Failure("Background removal needs macOS 14 or later") }
        let h = VNImageRequestHandler(cgImage: img), r = VNGenerateForegroundInstanceMaskRequest()
        try h.perform([r])
        guard let o = r.results?.first, !o.allInstances.isEmpty else { throw Failure("Couldn't find a clear subject") }
        return try render(CIImage(cvPixelBuffer: try o.generateMaskedImage(ofInstances: o.allInstances, from: h, croppedToInstancesExtent: false)), opaque: false)
    }

    // MARK: audio

    private static func audio(_ src: URL, _ id: String, _ o: [String: String], _ dir: URL?) throws -> URL {
        let same = Formats.normExt(src)
        let keep = ["mp3", "wav", "flac", "m4a", "ogg", "opus", "aiff"].contains(same) && can(same, src) ? same : "m4a"
        func af(_ args: [String], _ suffix: String) throws -> URL {
            try write(src, dir, suffix, keep) { try ff(["-i", src.path, "-vn"] + args + audioArgs(keep) + [$0.path]) }
        }
        switch id {
        case "tool:trim":
            let (a, b) = try range(o)
            var cut = ["-ss", "\(a)"]
            if let b = b { cut += ["-to", "\(b)"] }
            return try af(cut, " (trimmed)")
        case "tool:speed": return try af(["-af", tempo(try speed(o))], " (\(o["x"] ?? "1.5")x)")
        case "tool:normalize": return try af(["-af", "loudnorm=I=-16:TP=-1.5:LRA=11", "-ar", "44100"], " (normalized)")
        case "tool:mono": return try af(["-ac", "1"], " (mono)")
        case "tool:fade": return try af(["-af", "afade=t=in:d=2,afade=t=out:st=\(max(0, seconds(src) - 2)):d=2"], " (faded)")
        case "tool:silence":
            let cut = "silenceremove=start_periods=1:start_threshold=-50dB,areverse"
            return try af(["-af", cut + "," + cut], " (no silence)")
        case "tool:ringtone":
            return try write(src, dir, " (ringtone)", "m4r") {
                try ff(["-i", src.path, "-vn", "-t", "30", "-af", "afade=t=out:st=28:d=2", "-c:a", "aac", "-b:a", "192k", "-f", "ipod", $0.path])
            }
        case "tool:compress":
            let br = Int(o["br"] ?? "") ?? 128, mp3 = has("libmp3lame") != nil
            let u = try write(src, dir, " (compressed)", mp3 ? "mp3" : "m4a") {
                if ffmpeg != nil { try ff(["-i", src.path, "-vn", "-c:a", mp3 ? "libmp3lame" : "aac", "-b:a", "\(br)k", $0.path]) }
                else { try run("/usr/bin/afconvert", ["-f", "m4af", "-d", "aac", "-b", "\(br * 1000)", src.path, $0.path]) }
            }
            return try notBigger(u, than: src)
        default:
            let native = ["wav": ["WAVE", "LEI16"], "m4a": ["m4af", "aac"], "flac": ["flac", "flac"], "aiff": ["AIFF", "BEI16"]]
            return try write(src, dir, "", id) {
                if ffmpeg == nil, let n = native[id] { try run("/usr/bin/afconvert", ["-f", n[0], "-d", n[1], src.path, $0.path]) }
                else { try ff(["-i", src.path, "-vn"] + audioArgs(id) + [$0.path]) }
            }
        }
    }

    private static func audioArgs(_ ext: String) -> [String] {
        switch ext {
        case "mp3": return ["-c:a", "libmp3lame", "-q:a", "2"]
        case "m4a": return ["-c:a", "aac", "-b:a", "192k"]
        case "ogg": return has("libvorbis") != nil ? ["-c:a", "libvorbis", "-q:a", "6"] : ["-c:a", "vorbis", "-strict", "-2", "-ac", "2", "-b:a", "192k"]
        case "opus": return ["-c:a", "libopus", "-b:a", "128k"]
        default: return []
        }
    }
    private static func range(_ o: [String: String]) throws -> (Double, Double?) {
        let a = Double(o["a"] ?? "0") ?? 0, b = Double(o["b"] ?? "")
        if a < 0 || (b ?? .infinity) <= a { throw Failure("The end has to come after the start") }
        return (a, b)
    }
    private static func speed(_ o: [String: String]) throws -> Double {
        let x = Double(o["x"] ?? "1.5") ?? 1.5
        guard (0.25...4).contains(x) else { throw Failure("Pick a speed from 0.25× to 4×") }
        return x
    }
    private static func tempo(_ x: Double) -> String { x < 0.5 ? "atempo=0.5,atempo=\(x / 0.5)" : x > 2 ? "atempo=2,atempo=\(x / 2)" : "atempo=\(x)" }
    private static func hasSound(_ u: URL) -> Bool {
        let a = AVURLAsset(url: u)
        if !a.tracks(withMediaType: .video).isEmpty { return !a.tracks(withMediaType: .audio).isEmpty }
        return probe(u, ["-select_streams", "a", "-show_entries", "stream=codec_type"])?.isEmpty == false
    }
    /// Asks ffprobe (it ships with ffmpeg) about formats Apple's frameworks can't open.
    private static func probe(_ u: URL, _ what: [String]) -> String? {
        guard let f = ffmpeg else { return nil }
        let exe = URL(fileURLWithPath: f).deletingLastPathComponent().appendingPathComponent("ffprobe").path
        return try? run(exe, ["-v", "error"] + what + ["-of", "csv=p=0", u.path]).trimmingCharacters(in: .whitespacesAndNewlines)
    }
    private static func seconds(_ u: URL) -> Double {
        let d = CMTimeGetSeconds(AVURLAsset(url: u).duration)
        if d.isFinite, d > 0 { return d }
        return Double(probe(u, ["-show_entries", "format=duration"]) ?? "") ?? 0
    }

    // MARK: video

    private static let even = "scale=trunc(iw/2)*2:trunc(ih/2)*2"
    private static func h264(_ crf: Int) -> [String] {
        has("libx264") != nil ? ["-c:v", "libx264", "-preset", "fast", "-crf", "\(crf)", "-pix_fmt", "yuv420p"]
                              : ["-c:v", "h264_videotoolbox", "-q:v", "\(max(30, 100 - crf * 2))", "-pix_fmt", "yuv420p"]
    }

    private static func video(_ src: URL, _ id: String, _ o: [String: String], _ dir: URL?) throws -> URL {
        func go(_ suffix: String, _ ext: String, _ args: [String], native: ((URL) throws -> Void)? = nil) throws -> URL {
            try write(src, dir, suffix, ext) { t in
                if ffmpeg == nil, let n = native { try n(t); return }
                var all = ["-i", src.path] + args
                if ["mp4", "mov", "m4v"].contains(ext) { all += ["-movflags", "+faststart"] }
                try ff(all + [t.path])
            }
        }
        let aac = ["-c:a", "aac", "-b:a", "160k"]
        func av(_ filter: String, _ v: [String], _ a: [String]) -> [String] { var x = ["-vf", filter]; x += v; x += a; return x }
        // The short side, so portrait clips work too.
        func scale(_ h: Int) -> String { h <= 0 ? even : "scale='if(gt(iw,ih),-2,min(iw,\(h)))':'if(gt(iw,ih),min(ih,\(h)),-2)'" }
        func preset(_ h: Int) -> String {
            h >= 2160 ? AVAssetExportPreset3840x2160 : h >= 1080 ? AVAssetExportPreset1920x1080 : h >= 720 ? AVAssetExportPreset1280x720 : AVAssetExportPreset640x480
        }
        switch id {
        case "mp4": return try go("", id, av(even, h264(20), aac), native: { try export(src, $0, .mp4) })
        case "m4v": return try go("", id, av(even, h264(20), aac), native: { try export(src, $0, .m4v) })
        case "mov": return try go("", id, av(even, h264(20), aac), native: { try export(src, $0, .mov) })
        case "mp4:hevc":
            let v = has("libx265") != nil ? ["-c:v", "libx265", "-preset", "fast", "-crf", "26", "-pix_fmt", "yuv420p"] : ["-c:v", "hevc_videotoolbox", "-q:v", "55"]
            return try go(" (hevc)", "mp4", av(even, v, ["-tag:v", "hvc1"] + aac), native: { try export(src, $0, .mp4, AVAssetExportPresetHEVCHighestQuality) })
        case "mp4:av1":
            let v = has("libsvtav1") != nil ? ["-c:v", "libsvtav1", "-preset", "8", "-crf", "32"] : ["-c:v", "libaom-av1", "-cpu-used", "6", "-crf", "32"]
            return try go(" (av1)", "mp4", av(even, v, ["-pix_fmt", "yuv420p"] + aac))
        case "webm":
            return try go("", id, ["-vf", even, "-c:v", "libvpx-vp9", "-crf", "32", "-b:v", "0", "-row-mt", "1", "-cpu-used", "4", "-pix_fmt", "yuv420p",
                                   "-c:a", has("libopus", "libvorbis") ?? "libopus", "-b:a", "128k"])
        case "mkv": return try go("", id, av(even, h264(20), aac))
        case "avi": return try go("", id, ["-vf", even, "-c:v", "mpeg4", "-q:v", "4", "-c:a", has("libmp3lame") ?? "ac3"])
        case "wmv": return try go("", id, ["-vf", even, "-c:v", "wmv2", "-q:v", "4", "-c:a", "wmav2"])
        case "mpg": return try go("", id, ["-vf", even, "-r", "25", "-c:v", "mpeg2video", "-q:v", "4", "-c:a", "mp2", "-b:a", "192k"])
        case "flv": return try go("", id, av(even, h264(22), ["-ar", "44100"] + aac))
        case "mp3", "m4a":
            guard hasSound(src) else { throw Failure("This video has no sound") }
            if id == "mp3" { return try go("", id, ["-vn"] + audioArgs("mp3")) }
            return try go("", id, ["-vn"] + audioArgs("m4a"), native: { try export(src, $0, .m4a, AVAssetExportPresetAppleM4A) })
        case "gif":
            return try go("", id, ["-filter_complex", "[0:v]fps=12,scale='min(480,iw)':-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse", "-loop", "0"],
                          native: { try gif(src, $0) })
        case "tool:frame":
            let mid = seconds(src) / 2
            return try go(" (frame)", "png", ["-ss", "\(mid)", "-frames:v", "1"], native: { t in
                let g = grabber(src, 0)
                try save(try g.copyCGImage(at: CMTime(seconds: mid, preferredTimescale: 600), actualTime: nil), "png", 1, t)
            })
        case "tool:mute":
            let e = Formats.normExt(src)
            return try go(" (muted)", e, ["-c:v", "copy", "-an"], native: { try export(src, $0, e == "mov" ? .mov : e == "m4v" ? .m4v : .mp4, mute: true) })
        case "tool:rotate": return try go(" (rotated)", "mp4", av("transpose=1," + even, h264(20), aac))
        case "tool:speed":
            let x = try speed(o)
            return try go(" (\(o["x"] ?? "1.5")x)", "mp4", av("setpts=PTS/\(x)," + even, h264(20), ["-af", tempo(x)] + aac))
        case "tool:trim":
            let (a, b) = try range(o)
            var cut = ["-ss", "\(a)"]
            if let b = b { cut += ["-to", "\(b)"] }
            return try go(" (trimmed)", "mp4", cut + av(even, h264(20), aac),
                          native: { try export(src, $0, .mp4, from: a, to: b) })
        case "tool:resize":
            let h = Int(o["h"] ?? "") ?? 720
            return try go(" (\(h)p)", "mp4", av(scale(h), h264(22), aac), native: { try export(src, $0, .mp4, preset(h)) })
        case "tool:compress":
            let h = Int(o["h"] ?? "") ?? 1080, crf = Int(o["crf"] ?? "") ?? 28
            let limit = min(h == 0 ? 1080 : h, crf >= 32 ? 480 : crf >= 28 ? 720 : 1080)
            let u = try go(" (compressed)", "mp4", av(scale(h), h264(crf), ["-c:a", "aac", "-b:a", "128k"]), native: { try export(src, $0, .mp4, preset(limit)) })
            return try notBigger(u, than: src)
        default: throw Failure("Can't convert to \(id.uppercased())")
        }
    }

    /// Apple's own exporter, used when ffmpeg isn't installed.
    private static func export(_ src: URL, _ out: URL, _ type: AVFileType, _ preset: String = AVAssetExportPresetHighestQuality,
                               mute: Bool = false, from a: Double? = nil, to b: Double? = nil) throws {
        var asset: AVAsset = AVURLAsset(url: src)
        if mute {
            let c = AVMutableComposition()
            guard let v = asset.tracks(withMediaType: .video).first,
                  let t = c.addMutableTrack(withMediaType: .video, preferredTrackID: kCMPersistentTrackID_Invalid) else { throw Failure("No picture in this video") }
            try t.insertTimeRange(v.timeRange, of: v, at: .zero)
            t.preferredTransform = v.preferredTransform
            asset = c
        }
        guard let s = AVAssetExportSession(asset: asset, presetName: preset) else { throw Failure("macOS can't convert this video") }
        s.outputURL = out; s.outputFileType = type; s.shouldOptimizeForNetworkUse = true
        if let a = a {
            let end = b.map { CMTime(seconds: $0, preferredTimescale: 600) } ?? asset.duration
            s.timeRange = CMTimeRange(start: CMTime(seconds: a, preferredTimescale: 600), end: CMTimeMinimum(end, asset.duration))
        }
        let done = DispatchSemaphore(value: 0)
        s.exportAsynchronously { done.signal() }
        done.wait()
        if s.status != .completed { throw s.error ?? Failure("The video couldn't be converted") }
    }
    private static func grabber(_ src: URL, _ side: CGFloat) -> AVAssetImageGenerator {
        let g = AVAssetImageGenerator(asset: AVURLAsset(url: src))
        g.appliesPreferredTrackTransform = true
        g.maximumSize = CGSize(width: side, height: side)
        g.requestedTimeToleranceBefore = CMTime(value: 1, timescale: 25); g.requestedTimeToleranceAfter = CMTime(value: 1, timescale: 25)
        return g
    }
    private static func gif(_ src: URL, _ out: URL) throws {
        let n = max(1, Int(seconds(src) * 12)), g = grabber(src, 480)
        guard let d = CGImageDestinationCreateWithURL(out as CFURL, "com.compuserve.gif" as CFString, n, nil) else { throw Failure("Couldn't create the GIF") }
        CGImageDestinationSetProperties(d, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
        // Read every frame before adding any, so a frame that can't be decoded repeats its neighbour.
        let delay = [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFUnclampedDelayTime: 1.0 / 12]] as CFDictionary
        guard var last = try? g.copyCGImage(at: .zero, actualTime: nil) else { throw Failure("Couldn't read this video") }
        for i in 0..<n {
            if let f = try? g.copyCGImage(at: CMTime(seconds: Double(i) / 12, preferredTimescale: 600), actualTime: nil) { last = f }
            CGImageDestinationAddImage(d, last, delay)
        }
        guard CGImageDestinationFinalize(d) else { throw Failure("Couldn't create the GIF") }
    }

    // MARK: documents

    private static func onMain<T>(_ f: () throws -> T) throws -> T { Thread.isMainThread ? try f() : try DispatchQueue.main.sync(execute: f) }

    private static func document(_ src: URL, _ id: String, _ dir: URL?) throws -> URL {
        let ext = Formats.normExt(src)
        if id == "pdf", soffice != nil, ["doc", "docx", "odt", "rtf"].contains(ext) { return try office(src, id, dir) }
        return try write(src, dir, "", id) { t in
            if id == "pdf" { try onMain { try paginate(try readText(src), t) }; return }
            let plain = ["md", "txt"].contains(ext) ? ["-format", "txt", "-inputencoding", "UTF-8"] : []
            try run("/usr/bin/textutil", ["-convert", id] + plain + ["-encoding", "UTF-8", "-output", t.path, src.path])
        }
    }
    private static func readText(_ u: URL) throws -> NSAttributedString {
        if ["txt", "md"].contains(Formats.normExt(u)) {
            var enc = String.Encoding.utf8
            let s = try (try? String(contentsOf: u, encoding: .utf8)) ?? String(contentsOf: u, usedEncoding: &enc)
            return NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: 11), .foregroundColor: NSColor.black])
        }
        return try NSAttributedString(url: u, options: [:], documentAttributes: nil)
    }

    /// Lays text out on A4 or Letter pages (tables and pictures included) and writes a PDF with real, selectable text.
    private static func paginate(_ text: NSAttributedString, _ to: URL) throws {
        let metric = Locale.current.measurementSystem != .us
        var page = CGRect(x: 0, y: 0, width: metric ? 595 : 612, height: metric ? 842 : 792)
        let margin: CGFloat = 60, area = NSSize(width: page.width - margin * 2, height: page.height - margin * 2)
        let storage = NSTextStorage(attributedString: text), lm = NSLayoutManager()
        storage.addLayoutManager(lm)
        guard let c = CGContext(to as CFURL, mediaBox: &page, nil) else { throw Failure("Couldn't create the PDF") }
        var end = 0
        repeat {
            let box = NSTextContainer(size: area)
            box.lineFragmentPadding = 0
            lm.addTextContainer(box)
            let r = lm.glyphRange(for: box)
            c.beginPDFPage(nil)
            c.translateBy(x: 0, y: page.height); c.scaleBy(x: 1, y: -1)
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: true)
            let at = NSPoint(x: margin, y: margin)
            lm.drawBackground(forGlyphRange: r, at: at)
            lm.drawGlyphs(forGlyphRange: r, at: at)
            NSGraphicsContext.restoreGraphicsState()
            c.endPDFPage()
            if r.length == 0 { break }
            end = NSMaxRange(r)
        } while end < lm.numberOfGlyphs
        c.closePDF()
    }

    private static func pdf(_ src: URL, _ id: String, _ dir: URL?) throws -> [URL] {
        guard let d = PDFDocument(url: src), !d.isLocked, d.pageCount > 0 else { throw Failure("This PDF is locked or damaged") }
        if id == "png" || id == "jpg" {
            var out: [URL] = []
            for n in 0..<d.pageCount {
                guard let p = d.page(at: n) else { continue }
                var size = p.bounds(for: .cropBox).size
                if p.rotation % 180 != 0 { size = CGSize(width: size.height, height: size.width) }
                let k: CGFloat = 200 / 72, c = try canvas(Int(size.width * k), Int(size.height * k), opaque: true)
                c.scaleBy(x: k, y: k)
                p.draw(with: .cropBox, to: c)
                let img = try made(c)
                out.append(try write(src, dir, d.pageCount > 1 ? " - page \(n + 1)" : "", id) { try save(img, id, 0.9, $0) })
            }
            return out
        }
        let text = NSMutableAttributedString()
        for n in 0..<d.pageCount {
            if let s = d.page(at: n)?.attributedString { text.append(s); text.append(NSAttributedString(string: "\n")) }
        }
        guard !text.string.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { throw Failure("This PDF has no text in it (it may be a scan)") }
        return [try write(src, dir, "", id) { t in
            if id == "txt" { try text.string.write(to: t, atomically: false, encoding: .utf8); return }
            let type: NSAttributedString.DocumentType = id == "docx" ? .officeOpenXML : id == "html" ? .html : .rtf
            try onMain { try text.data(from: NSRange(location: 0, length: text.length), documentAttributes: [.documentType: type]).write(to: t) }
        }]
    }

    /// Spreadsheets and slides (and the most faithful Word → PDF) go through LibreOffice when it is installed.
    private static func office(_ src: URL, _ id: String, _ dir: URL?) throws -> URL {
        guard let so = soffice else { throw Failure("This needs LibreOffice (free, from libreoffice.org)") }
        let fm = FileManager.default, work = fm.temporaryDirectory.appendingPathComponent("draggy-" + UUID().uuidString)
        try fm.createDirectory(at: work, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: work) }
        // Its own profile, so it works while LibreOffice is open.
        try run(so, ["-env:UserInstallation=" + work.appendingPathComponent("profile").absoluteString, "--headless", "--convert-to", id, "--outdir", work.path, src.path])
        let result = work.appendingPathComponent(src.deletingPathExtension().lastPathComponent + "." + id)
        guard fm.fileExists(atPath: result.path) else { throw Failure("LibreOffice couldn't convert this file") }
        return try write(src, dir, "", id) { try fm.copyItem(at: result, to: $0) }
    }
}
