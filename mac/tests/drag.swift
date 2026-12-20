// Plays the real gesture with synthetic input: press on (x,y), drag a little, press Shift, visit each (dx,dy), drop.
// drag x y screenshot.png dx dy [dx dy…]
import CoreGraphics
import Foundation

// The moves are offsets from the wheel's centre; it pauses at each one, so "Tools ›" has time to open.
let args = CommandLine.arguments
let a = (args[1...2] + args[4...]).map { Double($0)! }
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

let p = CGPoint(x: a[0], y: a[1]), q = CGPoint(x: a[0] + 120, y: a[1] + 130)
mouse(.mouseMoved, p); usleep(300000)
mouse(.leftMouseDown, p); usleep(300000)
slide(p, q); usleep(400000)
key(true); usleep(400000)
var at = q
for i in stride(from: 2, to: a.count, by: 2) {
    let next = CGPoint(x: q.x + a[i], y: q.y + a[i + 1])
    slide(at, next); usleep(700000)
    at = CGPoint(x: next.x + 1, y: next.y)
    mouse(.leftMouseDragged, at); usleep(300000)
}
let s = Process()
s.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); s.arguments = ["-x", args[3]]
try? s.run(); s.waitUntilExit()
mouse(.leftMouseUp, at); usleep(100000)
key(false)
