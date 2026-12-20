import Foundation

enum Kind { case image, audio, video, document, pdf, sheet, slides, unknown }

/// One sector of the wheel: a format ("png"), a tool ("tool:compress"), or a sub-wheel with `kids`.
final class FormatDef {
    let id: String, label: String, hint: String
    let kids: [FormatDef]?
    init(_ id: String, _ label: String, _ hint: String, kids: [FormatDef]? = nil) {
        self.id = id; self.label = label; self.hint = hint; self.kids = kids
    }
    var isMenu: Bool { kids != nil }
    var isTool: Bool { id.hasPrefix("tool:") }
    /// Tools whose label ends in "…" ask for settings first.
    var needsOptions: Bool { isTool && label.hasSuffix("…") }
    var title: String { label.trimmingCharacters(in: CharacterSet(charactersIn: " ›…")) }
}

enum Formats {
    private static let kinds: [String: Kind] = {
        var d: [String: Kind] = [:]
        func add(_ k: Kind, _ s: String) { s.split(separator: " ").forEach { d[String($0)] = k } }
        add(.image, "png jpg jpeg jfif bmp gif tif tiff ico icns webp svg heic heif avif jxl tga psd dds qoi pcx dng cr2 cr3 nef arw raf orf rw2")
        add(.audio, "mp3 wav flac aac m4a ogg oga opus wma aiff aif m4r amr caf")
        add(.video, "mp4 mkv avi mov webm wmv flv m4v mpeg mpg 3gp ts mts m2ts ogv vob")
        add(.document, "doc docx rtf odt txt md html htm")
        add(.pdf, "pdf")
        add(.sheet, "xls xlsx csv ods")
        add(.slides, "ppt pptx odp")
        return d
    }()

    static func kind(_ u: URL) -> Kind { kinds[u.pathExtension.lowercased()] ?? .unknown }

    static func normExt(_ u: URL) -> String {
        let e = u.pathExtension.lowercased()
        return ["jpeg": "jpg", "jfif": "jpg", "tif": "tiff", "htm": "html", "aif": "aiff", "oga": "ogg", "mpeg": "mpg", "heif": "heic"][e] ?? e
    }

    private static func f(_ id: String, _ label: String, _ hint: String) -> FormatDef { FormatDef(id, label, hint) }
    private static func menu(_ id: String, _ label: String, _ hint: String, _ kids: [FormatDef]) -> FormatDef {
        FormatDef("menu:" + id, label + " ›", hint, kids: kids)
    }

    private static func all(_ k: Kind) -> [FormatDef] {
        switch k {
        case .image:
            return [
                menu("tools", "Tools", "crop, resize, compress", [
                    f("tool:crop", "Crop…", "one size for all"), f("tool:resize", "Resize…", "percent or pixels"),
                    f("tool:compress", "Compress…", "smaller file"), f("tool:rotate", "Rotate", "90° clockwise"),
                    f("tool:flip", "Flip", "mirror"), f("tool:enhance", "Enhance", "auto colour"), f("tool:bw", "B&W", "black & white")]),
                f("removebg", "Remove BG", "transparent PNG"),
                f("png", "PNG", "lossless"), f("jpg", "JPG", "small photo"), f("webp", "WEBP", "web"),
                f("pdf", "PDF", "document"), f("heic", "HEIC", "Apple photo"),
                menu("more", "More", "other formats", [
                    f("avif", "AVIF", "next-gen web"), f("gif", "GIF", "256 colours"), f("tiff", "TIFF", "print"), f("bmp", "BMP", "bitmap"),
                    f("ico", "ICO", "icon"), f("jxl", "JXL", "JPEG XL"), f("tga", "TGA", "Targa")])]
        case .audio:
            return [
                menu("tools", "Tools", "trim & compress", [
                    f("tool:trim", "Trim…", "cut start & end"), f("tool:compress", "Compress…", "smaller file"), f("tool:speed", "Speed…", "faster or slower"),
                    f("tool:normalize", "Normalize", "even loudness"), f("tool:mono", "Mono", "one channel"),
                    f("tool:fade", "Fade", "in & out"), f("tool:silence", "Trim silence", "start & end"), f("tool:ringtone", "Ringtone", "30 s iPhone")]),
                f("mp3", "MP3", "universal"), f("wav", "WAV", "uncompressed"), f("flac", "FLAC", "lossless"), f("m4a", "M4A", "AAC"),
                f("ogg", "OGG", "vorbis"), f("opus", "OPUS", "tiny"), f("aiff", "AIFF", "studio")]
        case .video:
            return [
                menu("tools", "Tools", "trim & compress", [
                    f("tool:trim", "Trim…", "cut start & end"), f("tool:compress", "Compress…", "smaller file"), f("tool:resize", "Resize…", "1080p, 720p…"),
                    f("tool:speed", "Speed…", "faster or slower"), f("tool:mute", "Mute", "remove sound"),
                    f("tool:rotate", "Rotate", "90° clockwise"), f("tool:frame", "Snapshot", "still frame")]),
                f("mp4", "MP4", "H.264"), f("mov", "MOV", "QuickTime"), f("webm", "WEBM", "web"), f("gif", "GIF", "animation"),
                f("mp3", "MP3", "audio only"), f("m4a", "M4A", "audio only"),
                menu("more", "More", "other formats", [
                    f("mp4:hevc", "HEVC", "H.265 MP4"), f("mp4:av1", "AV1", "AV1 MP4"), f("mkv", "MKV", "matroska"), f("avi", "AVI", "legacy"),
                    f("wmv", "WMV", "windows"), f("m4v", "M4V", "Apple"), f("mpg", "MPG", "MPEG-2"), f("flv", "FLV", "Flash")])]
        case .document:
            return [f("pdf", "PDF", "fixed layout"), f("docx", "DOCX", "Word"), f("doc", "DOC", "Word 97"), f("rtf", "RTF", "rich text"),
                    f("odt", "ODT", "OpenDoc"), f("txt", "TXT", "plain text"), f("html", "HTML", "web page")]
        case .pdf:
            return [f("png", "PNG", "page images"), f("jpg", "JPG", "page images"), f("txt", "TXT", "plain text"), f("docx", "DOCX", "text only"),
                    f("rtf", "RTF", "text only"), f("html", "HTML", "text only")]
        case .sheet:
            return [f("xlsx", "XLSX", "Excel"), f("csv", "CSV", "UTF-8"), f("pdf", "PDF", "print"), f("xls", "XLS", "Excel 97"), f("ods", "ODS", "OpenDoc")]
        case .slides:
            return [f("pdf", "PDF", "handout"), f("pptx", "PPTX", "PowerPoint"), f("ppt", "PPT", "PPT 97"), f("odp", "ODP", "OpenDoc")]
        case .unknown: return []
        }
    }

    private static func filter(_ items: [FormatDef], _ keep: (FormatDef) -> Bool) -> [FormatDef] {
        items.compactMap { i in
            guard let kids = i.kids else { return keep(i) ? i : nil }
            let k = filter(kids, keep)
            return k.isEmpty ? nil : FormatDef(i.id, i.label, i.hint, kids: k)
        }
    }

    private static func flat(_ items: [FormatDef]) -> [FormatDef] { items.flatMap { $0.kids.map(flat) ?? [$0] } }

    /// What every one of these files can become on this Mac (formats whose engine is missing are left out).
    static func targets(_ files: [URL]) -> [FormatDef] {
        guard let first = files.first, !files.contains(where: { kind($0) == .unknown }) else { return [] }
        let usable: (FormatDef) -> Bool = { d in files.allSatisfy { Engine.can(d.id, $0) && normExt($0) != d.id } }
        if files.allSatisfy({ kind($0) == kind(first) }) { return Array(filter(all(kind(first)), usable).prefix(8)) }
        // Mixed kinds: plain formats they all share.
        var r = flat(all(kind(first)))
        for x in files { let ids = Set(flat(all(kind(x))).map { $0.id }); r = r.filter { ids.contains($0.id) } }
        return Array(r.filter { !$0.isTool && usable($0) }.prefix(8))
    }

    static func flatTargets(_ files: [URL]) -> [FormatDef] { flat(targets(files)) }
}
