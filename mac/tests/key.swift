// Presses one key: key <virtual key code> [cmd]
import CoreGraphics
import Foundation

let src = CGEventSource(stateID: .hidSystemState), cmd = CommandLine.arguments.count > 2
for down in [true, false] {
    let e = CGEvent(keyboardEventSource: src, virtualKey: CGKeyCode(CommandLine.arguments[1])!, keyDown: down)!
    e.flags = cmd ? .maskCommand : []
    e.post(tap: .cghidEventTap); usleep(80000)
}
