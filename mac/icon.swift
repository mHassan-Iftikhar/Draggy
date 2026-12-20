// Draws the app icon: swift icon.swift Draggy.iconset
import AppKit

let dir = CommandLine.arguments[1]
try! FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
for base in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let px = base * scale
        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: px, pixelsHigh: px, bitsPerSample: 8, samplesPerPixel: 4,
                                   hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        let t = NSAffineTransform()
        t.scale(by: CGFloat(px) / 1024); t.concat()
        NSColor(srgbRed: 0.07, green: 0.075, blue: 0.086, alpha: 1).setFill()
        NSBezierPath(roundedRect: NSRect(x: 100, y: 100, width: 824, height: 824), xRadius: 186, yRadius: 186).fill()
        NSColor(srgbRed: 0.95, green: 0.945, blue: 0.933, alpha: 1).setStroke()
        for q in 0..<4 {
            let p = NSBezierPath()
            p.lineWidth = 92; p.lineCapStyle = .round
            p.appendArc(withCenter: NSPoint(x: 512, y: 512), radius: 256, startAngle: CGFloat(q) * 90 + 16, endAngle: CGFloat(q) * 90 + 74)
            p.stroke()
        }
        NSColor(srgbRed: 0.455, green: 0.667, blue: 1, alpha: 1).setFill()
        NSBezierPath(ovalIn: NSRect(x: 446, y: 446, width: 132, height: 132)).fill()
        NSGraphicsContext.current?.flushGraphics()
        let name = "icon_\(base)x\(base)" + (scale == 2 ? "@2x" : "") + ".png"
        try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: dir + "/" + name))
    }
}
