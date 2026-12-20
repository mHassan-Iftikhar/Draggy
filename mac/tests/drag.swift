// Plays the real gesture with synthetic input: press on (x,y), drag a little, press Shift, move by (dx,dy), drop.
// drag x y dx dy [screenshot.png]
import CoreGraphics
import Foundation

let a = CommandLine.arguments.dropFirst().prefix(4).map { Double($0)! }
let src = CGEventSource(stateID: .hidSystemState)
var shift = false

func mouse(_ t: CGEventType, _ p: CGPoint) {
    let e = CGEvent(mouseEventSource: src, mouseType: t, mouseCursorPosition: p, mouseButton: .left)!
    e.flags = shift ? .maskShift : []
    e.post(tap: .cghidEventTap); usleep(20000)
}
func key(_ down: Bool) {
    shift = down
    let e = CGEvent(keyboardEventSource: src, virtualKey: 56, keyDown: down)!
    e.flags = down ? .maskShift : []
    e.post(tap: .cghidEventTap); usleep(50000)
}
func slide(_ p: CGPoint, _ q: CGPoint) {
    for i in 1...20 { let k = Double(i) / 20; mouse(.leftMouseDragged, CGPoint(x: p.x + (q.x - p.x) * k, y: p.y + (q.y - p.y) * k)) }
}

let p = CGPoint(x: a[0], y: a[1]), q = CGPoint(x: a[0] + 220, y: a[1] + 130), r = CGPoint(x: q.x + a[2], y: q.y + a[3])
mouse(.mouseMoved, p); usleep(300000)
mouse(.leftMouseDown, p); usleep(300000)
slide(p, q); usleep(500000)
key(true); usleep(500000)
slide(q, r); usleep(700000)
mouse(.leftMouseDragged, CGPoint(x: r.x + 1, y: r.y)); usleep(400000)
if CommandLine.arguments.count > 5 {
    let s = Process()
    s.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); s.arguments = ["-x", CommandLine.arguments[5]]
    try? s.run(); s.waitUntilExit()
}
mouse(.leftMouseUp, CGPoint(x: r.x + 1, y: r.y)); usleep(100000)
key(false)
