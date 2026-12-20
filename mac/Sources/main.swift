import AppKit

// Command line, used by the tests:
//   Draggy --list file…                         what the wheel offers: top level, then everything
//   Draggy --convert file spec [folder]         convert one file and print the results
//   Draggy --wheel out.png menu|- id|- file…    draw the wheel
let args = Array(CommandLine.arguments.dropFirst())
let app = NSApplication.shared

func cli(_ body: () throws -> Void) -> Never {
    do { try body(); exit(0) }
    catch { FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8)); exit(1) }
}
func url(_ s: String) -> URL { URL(fileURLWithPath: s) }

if args.first == "--list" {
    cli {
        let files = args.dropFirst().map(url)
        print(Formats.targets(files).map { $0.id }.joined(separator: " "))
        print(Formats.flatTargets(files).map { $0.id }.joined(separator: " "))
    }
}
if args.first == "--convert", args.count >= 3 {
    cli { for u in try Engine.convert(url(args[1]), args[2], to: args.count > 3 ? url(args[3]) : nil) { print(u.path) } }
}
if args.first == "--wheel", args.count >= 5 {
    cli {
        app.appearance = NSAppearance(named: ProcessInfo.processInfo.environment["DRAGGY_DARK"] != nil ? .darkAqua : .aqua)
        let p = WheelPanel()
        try p.wheel.snapshot(args[4...].map(url), highlight: args[3], open: args[2] == "-" ? nil : args[2], to: url(args[1]))
    }
}

// Only one Draggy at a time.
if let id = Bundle.main.bundleIdentifier,
   NSRunningApplication.runningApplications(withBundleIdentifier: id).contains(where: { $0.processIdentifier != getpid() }) { exit(0) }
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
