import AppKit
import ServiceManagement

/// Small card in the corner that shows progress and, when done, opens the result in Finder on click.
final class Toast: NSPanel {
    private let heading = NSTextField(labelWithString: ""), body = NSTextField(wrappingLabelWithString: "")
    private var results: [URL] = [], timer: Timer?

    init() {
        let size = NSRect(x: 0, y: 0, width: 330, height: 76)
        super.init(contentRect: size, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        level = .floating; isOpaque = false; backgroundColor = .clear; hidesOnDeactivate = false; isReleasedWhenClosed = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        let v = NSVisualEffectView(frame: size)
        v.material = .popover; v.state = .active
        let mask = NSImage(size: NSSize(width: 29, height: 29), flipped: false) { NSBezierPath(roundedRect: $0, xRadius: 14, yRadius: 14).fill(); return true }
        mask.capInsets = NSEdgeInsets(top: 14, left: 14, bottom: 14, right: 14); mask.resizingMode = .stretch
        v.maskImage = mask
        heading.font = .systemFont(ofSize: 13, weight: .semibold); heading.lineBreakMode = .byTruncatingMiddle
        body.font = .systemFont(ofSize: 12); body.textColor = .secondaryLabelColor; body.maximumNumberOfLines = 2
        heading.frame = NSRect(x: 16, y: 47, width: 298, height: 18); body.frame = NSRect(x: 16, y: 11, width: 298, height: 33)
        v.addSubview(heading); v.addSubview(body)
        contentView = v
    }

    // Any click on the card counts, including one on its text.
    override func sendEvent(_ e: NSEvent) {
        guard e.type == .leftMouseDown else { super.sendEvent(e); return }
        if !results.isEmpty { NSWorkspace.shared.activateFileViewerSelecting(results) }
        orderOut(nil)
    }

    func show(_ t: String, _ b: String, _ r: [URL] = [], for seconds: Double? = nil) {
        heading.stringValue = t; body.stringValue = b; results = r
        let area = (NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main)?.visibleFrame ?? .zero
        setFrameOrigin(NSPoint(x: area.maxX - frame.width - 16, y: area.maxY - frame.height - 16))
        orderFrontRegardless()
        invalidateShadow()
        timer?.invalidate(); timer = nil
        if let s = seconds { timer = Timer.scheduledTimer(withTimeInterval: s, repeats: false) { [weak self] _ in self?.orderOut(nil) } }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let panel = WheelPanel(), toast = Toast()
    private var item: NSStatusItem!
    private var monitors: [Any?] = []
    private var poll: Timer?
    private var seen = NSPasteboard(name: .drag).changeCount
    private var running = 0
    private let queue: OperationQueue = {
        let q = OperationQueue()
        q.maxConcurrentOperationCount = 3; q.qualityOfService = .userInitiated
        return q
    }()

    func applicationDidFinishLaunching(_ n: Notification) {
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = AppDelegate.ring()
        item.button?.setAccessibilityLabel("Draggy")
        let m = NSMenu()
        m.delegate = self; item.menu = m

        panel.wheel.onChoose = { [weak self] files, f in self?.panel.hide(); self?.start(files, f) }
        // Mouse events from other apps need no special permission.
        monitors.append(NSEvent.addGlobalMonitorForEvents(matching: .leftMouseDown) { [weak self] _ in self?.seen = NSPasteboard(name: .drag).changeCount })
        monitors.append(NSEvent.addGlobalMonitorForEvents(matching: .leftMouseDragged) { [weak self] _ in self?.dragged() })

        DispatchQueue.global().async { _ = Engine.encoders }   // so the first wheel opens instantly
        if !UserDefaults.standard.bool(forKey: "welcomed") {
            UserDefaults.standard.set(true, forKey: "welcomed")
            RunLoop.main.perform(inModes: [.common]) { Prompts.welcome() }
        }
    }

    // MARK: the gesture

    /// A new drag pasteboard holding files means something is really being dragged: watch Shift until the button is released.
    private func dragged() {
        guard poll == nil else { return }
        let pb = NSPasteboard(name: .drag)
        guard pb.changeCount != seen, pb.types?.contains(.fileURL) == true else { return }
        let t = Timer(timeInterval: 0.03, repeats: true) { [weak self] _ in self?.tick() }
        RunLoop.main.add(t, forMode: .common)
        poll = t
        tick()
    }

    private func tick() {
        if NSEvent.pressedMouseButtons & 1 == 0 {
            poll?.invalidate(); poll = nil
            seen = NSPasteboard(name: .drag).changeCount
            // The drop itself arrives just after the button is released.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in
                guard let s = self, s.poll == nil, !s.panel.wheel.dropping else { return }
                s.panel.hide()
            }
            return
        }
        guard !panel.isVisible, NSEvent.modifierFlags.contains(.shift) else { return }
        // Trying the gesture closes the welcome window. Any other dialog has to be answered first.
        if Prompts.welcoming { NSApp.abortModal() } else if NSApp.modalWindow != nil { return }
        panel.show(at: NSEvent.mouseLocation)
    }

    // MARK: converting

    private func start(_ files: [URL], _ f: FormatDef) {
        var spec = f.id, dir: URL?
        let tool = f.isTool || f.id == "removebg", total = files.count, name = files[0].lastPathComponent
        if f.needsOptions {
            guard let s = Prompts.options(f, files) else { return }
            spec = s
        }
        if total > 1 {
            guard let d = Prompts.destination(files, tool ? f.title : "Converted to \(f.label)") else { return }
            if case .folder(let u) = d { dir = u }
        }
        var done = 0, out: [URL] = [], errors: [String] = []
        running += 1
        item.button?.image = AppDelegate.ring(busy: true)
        toast.show(total == 1 ? name : "\(total) files", tool ? "\(f.title)…" : "Converting to \(f.label)…")

        func finish() {
            running -= 1
            if running == 0 { item.button?.image = AppDelegate.ring() }
            if errors.isEmpty, let first = out.first {
                let place = total == 1 ? first.lastPathComponent : "In “\((dir ?? first.deletingLastPathComponent()).lastPathComponent)”"
                toast.show(total == 1 ? "\(f.title) is done" : "\(total) files are ready", place + "\nClick to show in Finder", out, for: 6)
            } else if out.isEmpty {
                toast.show("Couldn't convert \(total == 1 ? name : "these files")", errors.first ?? "", for: 12)
            } else {
                toast.show("\(total - errors.count) ready, \(errors.count) failed", errors[0], out, for: 12)
            }
        }
        for u in files {
            queue.addOperation {
                let r = Result { try Engine.convert(u, spec, to: dir) }
                DispatchQueue.main.async {
                    done += 1
                    switch r {
                    case .success(let x): out += x
                    case .failure(let e): errors.append((total > 1 ? u.lastPathComponent + ": " : "") + e.localizedDescription)
                    }
                    if done < total { self.toast.show("\(done) of \(total) done", tool ? "\(f.title)…" : "Converting to \(f.label)…") } else { finish() }
                }
            }
        }
    }

    // MARK: menu bar

    static func ring(busy: Bool = false) -> NSImage {
        let i = NSImage(size: NSSize(width: 18, height: 18), flipped: false) { _ in
            let c = NSPoint(x: 9, y: 9)
            NSColor.black.setStroke(); NSColor.black.setFill()
            for q in 0..<4 {
                let p = NSBezierPath()
                p.lineWidth = 2.2; p.lineCapStyle = .round
                p.appendArc(withCenter: c, radius: 6.7, startAngle: CGFloat(q) * 90 + 16, endAngle: CGFloat(q) * 90 + 74)
                p.stroke()
            }
            let r: CGFloat = busy ? 3.4 : 1.9
            NSBezierPath(ovalIn: NSRect(x: c.x - r, y: c.y - r, width: r * 2, height: r * 2)).fill()
            return true
        }
        i.isTemplate = true
        return i
    }

    func menuNeedsUpdate(_ m: NSMenu) {
        m.removeAllItems()
        func add(_ t: String, _ s: Selector? = nil, _ key: String = "") -> NSMenuItem {
            let i = NSMenuItem(title: t, action: s, keyEquivalent: key)
            i.target = self
            m.addItem(i)
            return i
        }
        _ = add("Drag a file, press Shift, drop on a format")
        m.addItem(.separator())
        _ = add("How to use Draggy…", #selector(help))
        _ = add("Made by Hassan Iftikhar", #selector(author))
        add("Open at Login", #selector(login)).state = SMAppService.mainApp.status == .enabled ? .on : .off
        m.addItem(.separator())
        _ = add("ffmpeg: " + (Engine.ffmpeg != nil ? "installed" : "not installed"))
        _ = add("LibreOffice: " + (Engine.soffice != nil ? "installed" : "not installed"))
        m.addItem(.separator())
        _ = add("Quit Draggy", #selector(quit), "q")
    }
    @objc private func help() { Prompts.welcome() }
    @objc private func author() { NSWorkspace.shared.open(URL(string: "https://www.linkedin.com/in/hassaniftikhardev")!) }
    @objc private func quit() { NSApp.terminate(nil) }
    @objc private func login() {
        do {
            if SMAppService.mainApp.status == .enabled { try SMAppService.mainApp.unregister() } else { try SMAppService.mainApp.register() }
        } catch { toast.show("Couldn't change Open at Login", error.localizedDescription, for: 8) }
    }

    func applicationShouldTerminate(_ s: NSApplication) -> NSApplication.TerminateReply {
        guard running > 0 else { return .terminateNow }
        let a = NSAlert()
        a.messageText = "Draggy is still converting"; a.informativeText = "Quit anyway?"
        a.addButton(withTitle: "Keep converting"); a.addButton(withTitle: "Quit")
        return a.runModal() == .alertFirstButtonReturn ? .terminateCancel : .terminateNow
    }
}
