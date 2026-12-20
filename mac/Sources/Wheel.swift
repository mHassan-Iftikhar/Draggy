import AppKit

/// The format wheel: same geometry and behaviour as on Windows, drawn with the Mac's own colours and accent.
final class WheelView: NSView {
    static let size: CGFloat = 360
    private let mid = WheelView.size / 2, rOut: CGFloat = 148, rIn: CGFloat = 80

    var onChoose: (([URL], FormatDef) -> Void)?
    private(set) var dropping = false
    private var files: [URL]?
    private var targets: [FormatDef] = []
    private var levels: [(items: [FormatDef], title: String?)] = []
    private var levelTitle: String?
    private var hover = -1
    private var dwell: Timer?
    private var dwellOn = Int.min        // sector index, or -2 for the centre
    private var rest = NSPoint.zero      // where the pointer last settled in the centre

    override var isFlipped: Bool { true }

    override init(frame: NSRect) {
        super.init(frame: frame)
        registerForDraggedTypes([.fileURL])
        setAccessibilityElement(true); setAccessibilityRole(.group); setAccessibilityLabel("Draggy format wheel")
    }
    required init?(coder: NSCoder) { fatalError() }

    func reset() { files = nil; targets = []; levels = []; levelTitle = nil; hover = -1; dropping = false; stopDwell(); needsDisplay = true }

    func load(_ u: [URL]) {
        files = u; targets = Formats.targets(u); levels = []; levelTitle = nil; hover = -1; needsDisplay = true
    }

    // MARK: geometry

    private func point(_ r: CGFloat, _ deg: CGFloat) -> NSPoint {
        let a = deg * .pi / 180
        return NSPoint(x: mid + r * sin(a), y: mid - r * cos(a))
    }
    private func hit(_ p: NSPoint) -> Int {
        let dx = p.x - mid, dy = p.y - mid, dist = hypot(dx, dy), n = targets.count
        if n == 0 || dist < rIn || dist > rOut + 6 { return -1 }
        var a = atan2(dx, -dy) * 180 / .pi
        if a < 0 { a += 360 }
        let span = 360 / CGFloat(n)
        return Int((a + span / 2) / span) % n
    }
    /// Where to point for a target, in window coordinates (used by the self-test).
    func spot(of id: String) -> NSPoint? {
        guard let i = targets.firstIndex(where: { $0.id == id }) else { return nil }
        return convert(point((rIn + rOut) / 2, CGFloat(i) * 360 / CGFloat(targets.count)), to: nil)
    }

    // MARK: drawing

    override func draw(_ dirty: NSRect) {
        let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let accent = NSColor.controlAccentColor.usingColorSpace(.sRGB) ?? .systemBlue
        let lum = 0.299 * accent.redComponent + 0.587 * accent.greenComponent + 0.114 * accent.blueComponent
        let onAccent: NSColor = lum > 0.62 ? .black : .white
        let divider = NSColor(white: dark ? 1 : 0, alpha: dark ? 0.1 : 0.08)
        func circle(_ r: CGFloat) -> NSBezierPath { NSBezierPath(ovalIn: NSRect(x: mid - r, y: mid - r, width: r * 2, height: r * 2)) }

        NSGraphicsContext.saveGraphicsState()
        let shadow = NSShadow()
        shadow.shadowBlurRadius = 24; shadow.shadowOffset = NSSize(width: 0, height: -5); shadow.shadowColor = NSColor.black.withAlphaComponent(dark ? 0.5 : 0.22)
        shadow.set()
        (dark ? NSColor(white: 0.125, alpha: 0.97) : NSColor(white: 0.985, alpha: 0.98)).setFill()
        circle(rOut).fill()
        NSGraphicsContext.restoreGraphicsState()
        NSColor(white: dark ? 1 : 0, alpha: dark ? 0.16 : 0.12).setStroke()
        circle(rOut).stroke()
        divider.setStroke()
        circle(rIn).stroke()

        let n = targets.count, span = n > 0 ? 360 / CGFloat(n) : 0
        for i in 0..<n {
            let a = CGFloat(i) * span
            if n > 1 {
                let l = NSBezierPath()
                l.move(to: point(rIn + 14, a - span / 2)); l.line(to: point(rOut - 14, a - span / 2))
                divider.setStroke(); l.stroke()
            }
            if i == hover {
                // In a flipped view angles run clockwise from 3 o'clock, hence the -90.
                let s = NSBezierPath(), c = NSPoint(x: mid, y: mid), from = a - span / 2 + 1.6 - 90, to = a + span / 2 - 1.6 - 90
                s.appendArc(withCenter: c, radius: rOut - 5, startAngle: from, endAngle: to, clockwise: false)
                s.appendArc(withCenter: c, radius: rIn + 5, startAngle: to, endAngle: from, clockwise: true)
                s.close(); accent.setFill(); s.fill()
            }
            let t = targets[i]
            text(t.label, at: point((rIn + rOut) / 2, a), size: t.label.count > 8 ? 11 : t.label.count > 5 ? 12.5 : 14, weight: .semibold,
                 color: i == hover ? onAccent : t.isMenu ? .controlAccentColor : .labelColor, width: 78)
        }

        let (title, sub) = centre()
        text(title, at: NSPoint(x: mid, y: mid - (sub.isEmpty ? 0 : 8)), size: 20, weight: .semibold, color: .labelColor, width: rIn * 2 - 20)
        if !sub.isEmpty { text(sub, at: NSPoint(x: mid, y: mid + 13), size: 11.5, weight: .regular, color: .secondaryLabelColor, width: rIn * 2 - 20) }
    }

    private func text(_ s: String, at p: NSPoint, size: CGFloat, weight: NSFont.Weight, color: NSColor, width: CGFloat) {
        let style = NSMutableParagraphStyle()
        style.alignment = .center; style.lineBreakMode = .byTruncatingTail
        let a = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: size, weight: weight), .foregroundColor: color, .paragraphStyle: style])
        let h = a.size().height
        a.draw(in: NSRect(x: p.x - width / 2, y: p.y - h / 2, width: width, height: h))
    }

    private func centre() -> (String, String) {
        if hover >= 0, hover < targets.count {
            let t = targets[hover]
            return (t.title, t.isMenu ? "hold to open" : t.hint.prefix(1).uppercased() + t.hint.dropFirst())
        }
        if let t = levelTitle { return ("‹ " + t, "hover here to go back") }
        guard let f = files else { return ("Convert", "") }
        if f.isEmpty { return ("—", "Files only") }
        let exts = Set(f.map { $0.pathExtension.uppercased() })
        let count = f.count == 1 ? "1 file" : "\(f.count) files"
        if targets.isEmpty { return (exts.count == 1 ? exts.first! : "Mixed", f.contains { [.sheet, .slides].contains(Formats.kind($0)) } ? "Needs LibreOffice" : "Not supported") }
        return (exts.count == 1 ? exts.first! : "Mixed", count)
    }

    // MARK: sub-wheels

    private func startDwell(_ t: Int) {
        if dwellOn == t { return }
        stopDwell(); dwellOn = t
        let timer = Timer(timeInterval: 0.38, repeats: false) { [weak self] _ in self?.runDwell() }
        RunLoop.main.add(timer, forMode: .common); dwell = timer
    }
    private func stopDwell() { dwell?.invalidate(); dwell = nil; dwellOn = Int.min }
    private func runDwell() {
        if dwellOn == -2, let back = levels.popLast() { targets = back.items; levelTitle = back.title }
        else if dwellOn >= 0, dwellOn < targets.count, let kids = targets[dwellOn].kids {
            levels.append((targets, levelTitle)); levelTitle = targets[dwellOn].title; targets = kids
        }
        hover = -1; stopDwell(); needsDisplay = true
    }

    // MARK: drop target

    override func draggingEntered(_ s: NSDraggingInfo) -> NSDragOperation {
        if files == nil {
            let u = s.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? []
            load(u.filter { var d: ObjCBool = false; return FileManager.default.fileExists(atPath: $0.path, isDirectory: &d) && !d.boolValue })
        }
        return draggingUpdated(s)
    }
    override func draggingUpdated(_ s: NSDraggingInfo) -> NSDragOperation {
        let p = convert(s.draggingLocation, from: nil), i = hit(p)
        if i != hover { hover = i; needsDisplay = true }
        if i >= 0, targets[i].isMenu { startDwell(i); return [] }
        if i < 0, !levels.isEmpty, hypot(p.x - mid, p.y - mid) < rIn - 6 {
            // Only resting in the centre goes back; crossing it on the way to another sector doesn't.
            if hypot(p.x - rest.x, p.y - rest.y) > 4 { rest = p; stopDwell() }
            startDwell(-2)
            return []
        }
        stopDwell()
        guard i >= 0 else { return [] }
        // Only ever copy: the original file stays where it is.
        let allowed = s.draggingSourceOperationMask
        return allowed.contains(.copy) ? .copy : allowed.contains(.generic) ? .generic : allowed.contains(.link) ? .link : []
    }
    override func draggingExited(_ s: NSDraggingInfo?) { hover = -1; stopDwell(); needsDisplay = true }
    override func prepareForDragOperation(_ s: NSDraggingInfo) -> Bool { dropping = true; return true }
    override func performDragOperation(_ s: NSDraggingInfo) -> Bool {
        let i = hit(convert(s.draggingLocation, from: nil))
        guard i >= 0, !targets[i].isMenu, let f = files, !f.isEmpty else { dropping = false; return false }
        let t = targets[i]
        // Let Finder finish the drop before any dialog opens. Not DispatchQueue.main: a dialog opened from there blocks the queue.
        RunLoop.main.perform(inModes: [.common]) { self.onChoose?(f, t) }
        return true
    }

    /// Test hook: draws the wheel for these files into a PNG, with one sector highlighted.
    func snapshot(_ u: [URL], highlight: String?, open menu: String?, to: URL) throws {
        load(u)
        if let m = menu, let i = targets.firstIndex(where: { $0.id == m }) { dwellOn = i; runDwell() }
        hover = targets.firstIndex { $0.id == highlight } ?? -1
        guard let rep = bitmapImageRepForCachingDisplay(in: bounds) else { throw Failure("no bitmap") }
        cacheDisplay(in: bounds, to: rep)
        try rep.representation(using: .png, properties: [:])!.write(to: to)
    }
}

/// Borderless floating panel that never takes focus from Finder.
final class WheelPanel: NSPanel {
    let wheel = WheelView(frame: NSRect(x: 0, y: 0, width: WheelView.size, height: WheelView.size))
    init() {
        super.init(contentRect: wheel.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false
        level = .popUpMenu; hidesOnDeactivate = false; isReleasedWhenClosed = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient, .ignoresCycle]
        contentView = wheel
    }
    override var canBecomeKey: Bool { false }

    func show(at p: NSPoint) {
        wheel.reset()
        setFrameOrigin(NSPoint(x: p.x - WheelView.size / 2, y: p.y - WheelView.size / 2))
        alphaValue = 0
        orderFrontRegardless()
        NSAnimationContext.runAnimationGroup { $0.duration = 0.12; animator().alphaValue = 1 }
    }
    func hide() { orderOut(nil); wheel.reset() }
}
