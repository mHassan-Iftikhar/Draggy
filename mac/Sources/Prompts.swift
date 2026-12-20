import AppKit

/// The small dialogs: tool settings, where to save a batch, and the first-run welcome.
enum Prompts {
    private struct Pick { let label: String; let options: [(String, String)]; let start: Int }

    /// Asks for a tool's settings. Returns "tool:resize?px=1920", or nil if cancelled.
    static func options(_ f: FormatDef, _ files: [URL]) -> String? {
        let image = Formats.kind(files[0]) == .image, audio = Formats.kind(files[0]) == .audio
        switch f.id {
        case "tool:crop": return crop(f, files)
        case "tool:resize" where image:
            return ask(f, files, [Pick(label: "Size", options: [("75%", "mode=pct&pct=75"), ("50%", "mode=pct&pct=50"), ("25%", "mode=pct&pct=25"),
                ("Longest side 3840 px", "px=3840"), ("Longest side 1920 px", "px=1920"), ("Longest side 1280 px", "px=1280"), ("Longest side 800 px", "px=800")], start: 4)])
        case "tool:resize":
            return ask(f, files, [Pick(label: "Resolution", options: [("2160p (4K)", "h=2160"), ("1080p", "h=1080"), ("720p", "h=720"), ("480p", "h=480")], start: 2)])
        case "tool:compress" where image:
            return ask(f, files, [Pick(label: "Quality", options: [("High", "q=82"), ("Balanced", "q=70"), ("Smallest file", "q=50")], start: 1),
                                  Pick(label: "Longest side", options: [("Keep size", "max=0"), ("3840 px", "max=3840"), ("2560 px", "max=2560"), ("1600 px", "max=1600")], start: 2)])
        case "tool:compress" where audio:
            return ask(f, files, [Pick(label: "Bitrate", options: [("192 kbps", "br=192"), ("128 kbps", "br=128"), ("96 kbps", "br=96"), ("64 kbps (speech)", "br=64")], start: 1)])
        case "tool:compress":
            return ask(f, files, [Pick(label: "Quality", options: [("High", "crf=24"), ("Balanced", "crf=28"), ("Smallest file", "crf=33")], start: 1),
                                  Pick(label: "Resolution", options: [("Keep", "h=0"), ("1080p", "h=1080"), ("720p", "h=720"), ("480p", "h=480")], start: 1)])
        case "tool:speed":
            return ask(f, files, [Pick(label: "Speed", options: ["0.5", "0.75", "1.25", "1.5", "2", "3"].map { ($0 + "×", "x=" + $0) }, start: 3)])
        case "tool:trim": return trim(f, files)
        default: return f.id
        }
    }

    private static func label(_ s: String) -> NSTextField { let l = NSTextField(labelWithString: s); l.alignment = .right; return l }

    private static func alert(_ title: String, _ info: String, _ ok: String, _ rows: [[NSView]]) -> NSAlert {
        let a = NSAlert()
        a.messageText = title; a.informativeText = info
        a.addButton(withTitle: ok); a.addButton(withTitle: "Cancel")
        let g = NSGridView(views: rows)
        g.rowSpacing = 10; g.columnSpacing = 10; g.rowAlignment = .firstBaseline
        g.column(at: 0).xPlacement = .trailing
        g.setFrameSize(g.fittingSize)
        a.accessoryView = g
        return a
    }
    /// Draggy has no Dock icon, so a dialog has to be brought in front of Finder and given the keyboard explicitly.
    private static func show(_ a: NSAlert) -> NSApplication.ModalResponse {
        a.window.level = .floating
        NSApp.activate(ignoringOtherApps: true)
        let t = Timer(timeInterval: 0.15, repeats: false) { _ in
            NSApp.activate(ignoringOtherApps: true)
            a.window.makeKeyAndOrderFront(nil)
        }
        RunLoop.main.add(t, forMode: .common)
        defer { t.invalidate(); a.window.orderOut(nil) }
        return a.runModal()
    }
    private static func run(_ a: NSAlert, focus: NSView? = nil) -> Bool {
        a.layout()
        if let f = focus { a.window.initialFirstResponder = f }
        return show(a) == .alertFirstButtonReturn
    }
    private static func popup(_ titles: [String], _ start: Int) -> NSPopUpButton {
        let p = NSPopUpButton()
        p.addItems(withTitles: titles); p.selectItem(at: start)
        p.widthAnchor.constraint(equalToConstant: 220).isActive = true
        return p
    }
    private static func field(_ text: String, _ placeholder: String) -> NSTextField {
        let t = NSTextField(string: text)
        t.placeholderString = placeholder
        t.widthAnchor.constraint(equalToConstant: 220).isActive = true
        return t
    }
    private static func about(_ files: [URL]) -> String { files.count == 1 ? files[0].lastPathComponent : "\(files.count) files" }

    private static func ask(_ f: FormatDef, _ files: [URL], _ picks: [Pick]) -> String? {
        let pops = picks.map { popup($0.options.map { $0.0 }, $0.start) }
        let a = alert(f.title, about(files), f.title, zip(picks, pops).map { [label($0.label), $1] })
        guard run(a) else { return nil }
        return f.id + "?" + zip(picks, pops).map { $0.options[$1.indexOfSelectedItem].1 }.joined(separator: "&")
    }

    private static func crop(_ f: FormatDef, _ files: [URL]) -> String? {
        let sizes = [("Square · 1080 × 1080", "1080x1080"), ("Portrait · 1080 × 1350", "1080x1350"), ("Story · 1080 × 1920", "1080x1920"),
                     ("Full HD · 1920 × 1080", "1920x1080"), ("HD · 1280 × 720", "1280x720")]
        let pop = popup(sizes.map { $0.0 }, 0), custom = field("", "or your own, like 800x600")
        let a = alert("Crop to an exact size", about(files) + "\nThe centre of each picture is kept and scaled to fill the size.", "Crop",
                      [[label("Size"), pop], [label("Custom"), custom]])
        while run(a) {
            let t = custom.stringValue.lowercased().replacingOccurrences(of: "×", with: "x").filter { !$0.isWhitespace }
            let n = (t.isEmpty ? sizes[pop.indexOfSelectedItem].1 : t).split(separator: "x").compactMap { Int($0) }
            if n.count == 2, n.allSatisfy({ (1...20000).contains($0) }) { return "\(f.id)?w=\(n[0])&h=\(n[1])" }
            a.informativeText = "Write the size as width x height, for example 800x600."
        }
        return nil
    }

    private static func time(_ s: String) -> Double? {
        var total = 0.0
        let parts = s.split(separator: ":")
        if parts.isEmpty { return nil }
        for p in parts {
            guard let v = Double(p.trimmingCharacters(in: .whitespaces)), v >= 0 else { return nil }
            total = total * 60 + v
        }
        return total
    }
    private static func trim(_ f: FormatDef, _ files: [URL]) -> String? {
        let from = field("0:00", "0:00"), to = field("", "end of the file")
        let a = alert("Trim", about(files) + "\nTimes look like 1:30, or just seconds.", "Trim", [[label("Start"), from], [label("End"), to]])
        while run(a, focus: from) {
            if let s = time(from.stringValue) {
                if to.stringValue.trimmingCharacters(in: .whitespaces).isEmpty { return "\(f.id)?a=\(s)" }
                if let e = time(to.stringValue), e > s { return "\(f.id)?a=\(s)&b=\(e)" }
            }
            a.informativeText = "The end has to come after the start. Times look like 1:30, or just seconds."
        }
        return nil
    }

    enum Destination { case beside, folder(URL) }

    /// Where a batch should go, or nil if cancelled. The choice is remembered.
    static func destination(_ files: [URL], _ what: String) -> Destination? {
        let d = UserDefaults.standard, parent = files[0].deletingLastPathComponent(), fm = FileManager.default
        let pop = popup(["New folder", "Next to the originals", "Choose a folder…"], min(2, max(0, d.integer(forKey: "saveMode"))))
        var name = what, n = 2
        while fm.fileExists(atPath: parent.appendingPathComponent(name).path) { name = "\(what) \(n)"; n += 1 }
        let folder = field(name, name)
        let a = alert("Save \(files.count) files", "Your originals are never changed.", "Continue", [[label("Save to"), pop], [label("New folder name"), folder]])
        while run(a) {
            d.set(pop.indexOfSelectedItem, forKey: "saveMode")
            if pop.indexOfSelectedItem == 1 { return .beside }
            if pop.indexOfSelectedItem == 2 {
                let o = NSOpenPanel()
                o.canChooseFiles = false; o.canChooseDirectories = true; o.canCreateDirectories = true
                o.prompt = "Save here"; o.directoryURL = parent
                if o.runModal() == .OK, let u = o.url { return .folder(u) }
                continue
            }
            let clean = folder.stringValue.replacingOccurrences(of: "/", with: "-").replacingOccurrences(of: ":", with: "-").trimmingCharacters(in: .whitespaces)
            let u = parent.appendingPathComponent(clean.isEmpty || clean.hasPrefix(".") ? name : clean)
            do { try fm.createDirectory(at: u, withIntermediateDirectories: true); return .folder(u) }
            catch { a.informativeText = error.localizedDescription }
        }
        return nil
    }

    private(set) static var welcoming = false
    static func welcome() {
        if NSApp.modalWindow != nil { return }
        let a = NSAlert(), command = "brew install ffmpeg"
        a.messageText = "Draggy is ready"
        let engine = Engine.ffmpeg != nil ? "ffmpeg was found, so the audio and video formats it supports are on the wheel too."
            : "Pictures, documents, MP4, MOV, GIF, M4A, WAV and FLAC work right away. For MP3, WEBM, OGG, MKV and the audio tools, install ffmpeg with Homebrew:\n\n" + command
        a.informativeText = "1. Start dragging a file in Finder.\n2. Press Shift while you drag. The wheel opens under the pointer.\n3. Drop the file on a format.\n\nDraggy lives in the menu bar (the ring icon). " + engine
        a.addButton(withTitle: "Got it")
        if Engine.ffmpeg == nil { a.addButton(withTitle: "Copy ffmpeg command") }
        welcoming = true
        defer { welcoming = false }
        if show(a) == .alertSecondButtonReturn {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(command, forType: .string)
        }
    }
}
