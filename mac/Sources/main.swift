import Cocoa

if CommandLine.arguments.contains("--selftest") {
    SelfTest.run()
}

let application = NSApplication.shared
let delegate = AppDelegate()
application.delegate = delegate
application.setActivationPolicy(.regular)
application.run()
