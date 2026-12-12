import Cocoa
import ApplicationServices

// MARK: - Trigger helpers

enum Trigger {
    static func mouseButton(_ raw: String) -> Int? {
        switch raw {
        case "xbutton1": return 3
        case "xbutton2": return 4
        case "middle": return 2
        case "right": return 1
        default: return nil
        }
    }

    static let mouseNames: [String: (zh: String, en: String)] = [
        "xbutton2": ("鼠标前侧键", "Front side button"),
        "xbutton1": ("鼠标后侧键", "Back side button"),
        "middle": ("鼠标中键", "Middle button"),
        "right": ("鼠标右键", "Right button"),
        "none": ("未设置", "Not set"),
    ]

    static func describe(_ raw: String) -> String {
        if let mouse = mouseNames[raw] {
            return L10n.shared.language == "zh-CN" ? mouse.zh : mouse.en
        }
        if raw.hasPrefix("key:") {
            return prettyKey(String(raw.dropFirst(4)))
        }
        return raw.isEmpty ? (L10n.shared.language == "zh-CN" ? "未设置" : "Not set") : raw
    }

    static func prettyKey(_ combo: String) -> String {
        let map = ["ctrl": "⌃", "alt": "⌥", "shift": "⇧", "cmd": "⌘"]
        var parts: [String] = []
        for token in combo.split(separator: "+").map(String.init) {
            parts.append(map[token] ?? token.uppercased())
        }
        return parts.joined()
    }

    static func combo(ctrl: Bool, alt: Bool, shift: Bool, cmd: Bool, key: String) -> String? {
        var mods: [String] = []
        if ctrl { mods.append("ctrl") }
        if alt { mods.append("alt") }
        if shift { mods.append("shift") }
        if cmd { mods.append("cmd") }
        let isFunction = key.hasPrefix("f") && Int(key.dropFirst()) != nil
        if mods.isEmpty && !isFunction && !["space", "return", "tab"].contains(key) { return nil }
        return (mods + [key]).joined(separator: "+")
    }

    static func combo(from flags: CGEventFlags, key: String) -> String? {
        combo(ctrl: flags.contains(.maskControl),
              alt: flags.contains(.maskAlternate),
              shift: flags.contains(.maskShift),
              cmd: flags.contains(.maskCommand),
              key: key)
    }

    static func combo(from flags: NSEvent.ModifierFlags, key: String) -> String? {
        combo(ctrl: flags.contains(.control),
              alt: flags.contains(.option),
              shift: flags.contains(.shift),
              cmd: flags.contains(.command),
              key: key)
    }

    static func matches(combo: String, flags: CGEventFlags, key: String) -> Bool {
        Self.combo(from: flags, key: key) == combo
    }
}

enum KeyNames {
    static let map: [Int: String] = [
        0: "a", 1: "s", 2: "d", 3: "f", 4: "h", 5: "g", 6: "z", 7: "x", 8: "c", 9: "v",
        11: "b", 12: "q", 13: "w", 14: "e", 15: "r", 16: "y", 17: "t",
        45: "n", 46: "m", 10: "§",
        18: "1", 19: "2", 20: "3", 21: "4", 22: "6", 23: "5", 25: "9", 26: "7", 28: "8", 29: "0",
        24: "=", 27: "-", 30: "]", 33: "[", 39: "'", 41: ";", 42: "\\", 43: ",", 44: "/", 47: ".", 50: "`",
        36: "return", 52: "enter", 48: "tab", 49: "space", 51: "delete", 53: "escape", 117: "forwarddelete",
        96: "f5", 97: "f6", 98: "f7", 99: "f3", 100: "f8", 101: "f9", 103: "f11",
        105: "f13", 107: "f14", 109: "f10", 111: "f12", 113: "f15", 118: "f4", 122: "f1",
        115: "home", 116: "pageup", 119: "end", 121: "pagedown",
        123: "left", 124: "right", 125: "down", 126: "up",
    ]

    static func name(for code: UInt16) -> String? { map[Int(code)] }
}

// MARK: - Global input monitor

final class InputMonitor {
    var onTrigger: (() -> Void)?
    var onAutoSelect: (() -> Void)?
    var onQuitHotkey: (() -> Void)?
    var onEscape: (() -> Void)?
    var onCapture: ((String) -> Void)?
    var onCaptureCancel: (() -> Void)?

    private(set) var isTrusted = false
    private(set) var isRunning = false
    var isPaused = false { didSet { Store.shared.log("paused: \(isPaused)") } }

    private var tap: CFMachPort?
    private var runLoopSource: CFRunLoopSource?
    private var captureActive = false

    private var downPoint: CGPoint = .zero
    private var downTime: Date = .distantPast
    private var dragDistance: CGFloat = 0
    private var lastAutoTrigger = Date.distantPast
    private var swallowedKeyUpCode: Int64?
    private var disableCount = 0
    private var lastDisableTime = Date.distantPast
    private var cachedTrigger = "xbutton2"

    private static let syntheticTag: Int64 = 0x5764_6579  // "Wdey"

    func requestPermissionPrompt() {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        let options = [key: true] as CFDictionary
        isTrusted = AXIsProcessTrustedWithOptions(options)
    }

    func refreshPermission() {
        isTrusted = AXIsProcessTrusted()
    }

    func reloadTrigger() {
        cachedTrigger = Store.shared.config.mouseTrigger
    }

    @discardableResult
    func start() -> Bool {
        if isRunning || tap != nil { return true }
        reloadTrigger()
        refreshPermission()
        guard isTrusted else { return false }

        let mask: CGEventMask =
            (1 << CGEventType.leftMouseDown.rawValue) |
            (1 << CGEventType.leftMouseUp.rawValue) |
            (1 << CGEventType.leftMouseDragged.rawValue) |
            (1 << CGEventType.otherMouseDown.rawValue) |
            (1 << CGEventType.otherMouseUp.rawValue) |
            (1 << CGEventType.keyDown.rawValue) |
            (1 << CGEventType.keyUp.rawValue)

        guard let tap = CGEvent.tapCreate(tap: .cgSessionEventTap,
                                          place: .headInsertEventTap,
                                          options: .defaultTap,
                                          eventsOfInterest: mask,
                                          callback: { _, type, event, refcon in
                                              guard let refcon else {
                                                  return Unmanaged.passUnretained(event)
                                              }
                                              let monitor = Unmanaged<InputMonitor>
                                                  .fromOpaque(refcon).takeUnretainedValue()
                                              return monitor.handle(type: type, event: event)
                                          },
                                          userInfo: Unmanaged.passUnretained(self).toOpaque()) else {
            Store.shared.log("event tap creation failed")
            return false
        }

        self.tap = tap
        let source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, tap, 0)
        runLoopSource = source
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
        CGEvent.tapEnable(tap: tap, enable: true)
        isRunning = true
        Store.shared.log("mouse hook ready")
        return true
    }

    func stop() {
        if let tap {
            CGEvent.tapEnable(tap: tap, enable: false)
        }
        if let runLoopSource {
            CFRunLoopRemoveSource(CFRunLoopGetMain(), runLoopSource, .commonModes)
        }
        tap = nil
        runLoopSource = nil
        isRunning = false
    }

    func beginCapture() {
        captureActive = true
    }

    func endCapture() {
        captureActive = false
    }

    private func handle(type: CGEventType, event: CGEvent) -> Unmanaged<CGEvent>? {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            let now = Date()
            if now.timeIntervalSince(lastDisableTime) > 10 { disableCount = 0 }
            lastDisableTime = now
            disableCount += 1
            if disableCount > 5 {
                Store.shared.log("event tap disabled repeatedly, stopping monitor")
                stop()
            } else if let tap {
                CGEvent.tapEnable(tap: tap, enable: true)
            }
            return Unmanaged.passUnretained(event)
        }
        if event.getIntegerValueField(.eventSourceUserData) == Self.syntheticTag {
            return Unmanaged.passUnretained(event)
        }

        let flags = event.flags

        if captureActive {
            if type == .keyDown {
                let code = Int(event.getIntegerValueField(.keyboardEventKeycode))
                if code == 53 {
                    captureActive = false
                    DispatchQueue.main.async { [weak self] in self?.onCaptureCancel?() }
                    return nil
                }
                if flags.contains(.maskCommand) || flags.contains(.maskControl)
                    || flags.contains(.maskAlternate) || flags.contains(.maskShift)
                    || (KeyNames.map[code]?.hasPrefix("f") ?? false) {
                    if let key = KeyNames.map[code], let combo = Trigger.combo(from: flags, key: key) {
                        captureActive = false
                        DispatchQueue.main.async { [weak self] in self?.onCapture?("key:" + combo) }
                        return nil
                    }
                }
                return Unmanaged.passUnretained(event)
            }
            if type == .otherMouseDown {
                let button = Int(event.getIntegerValueField(.mouseEventButtonNumber))
                if let name = ["xbutton1": 3, "xbutton2": 4, "middle": 2].first(where: { $0.value == button })?.key {
                    captureActive = false
                    DispatchQueue.main.async { [weak self] in self?.onCapture?("mouse:" + name) }
                    return nil
                }
            }
            return Unmanaged.passUnretained(event)
        }

        if isPaused {
            return Unmanaged.passUnretained(event)
        }

        switch type {
        case .otherMouseDown:
            let button = Int(event.getIntegerValueField(.mouseEventButtonNumber))
            let configured = Trigger.mouseButton(cachedTrigger)
            if button == configured {
                DispatchQueue.main.async { [weak self] in self?.onTrigger?() }
                if configured == 2 || configured == 3 || configured == 4 {
                    return nil  // swallow side / middle button
                }
            }

        case .leftMouseDown:
            downPoint = event.location
            downTime = Date()
            dragDistance = 0

        case .leftMouseDragged:
            let point = event.location
            dragDistance = max(dragDistance, hypot(point.x - downPoint.x, point.y - downPoint.y))

        case .leftMouseUp:
            guard Store.shared.config.autoTranslateSelection else { break }
            let clickCount = event.getIntegerValueField(.mouseEventClickState)
            let duration = Date().timeIntervalSince(downTime)
            let isDrag = dragDistance > 6 && duration < 1.6
            let isDoubleClick = clickCount >= 2 && duration < 0.8
            guard isDrag || isDoubleClick else { break }
            guard Date().timeIntervalSince(lastAutoTrigger) > 0.35 else { break }
            lastAutoTrigger = Date()
            DispatchQueue.main.async { [weak self] in self?.onAutoSelect?() }

        case .keyDown:
            let code = Int(event.getIntegerValueField(.keyboardEventKeycode))
            if code == 53 {
                DispatchQueue.main.async { [weak self] in self?.onEscape?() }
                break
            }
            guard let key = KeyNames.map[code] else { break }
            let isRepeat = event.getIntegerValueField(.keyboardEventAutorepeat) != 0
            let trigger = cachedTrigger
            var swallow = false
            if trigger.hasPrefix("key:"), !isRepeat,
               Trigger.matches(combo: String(trigger.dropFirst(4)), flags: flags, key: key) {
                DispatchQueue.main.async { [weak self] in self?.onTrigger?() }
                swallow = true
            }
            if Trigger.matches(combo: "ctrl+alt+q", flags: flags, key: key) {
                DispatchQueue.main.async { [weak self] in self?.onQuitHotkey?() }
            }
            if swallow || (trigger.hasPrefix("key:") && isRepeat
                && Trigger.matches(combo: String(trigger.dropFirst(4)), flags: flags, key: key)) {
                swallowedKeyUpCode = Int64(code)
                return nil
            }

        case .keyUp:
            let code = Int64(event.getIntegerValueField(.keyboardEventKeycode))
            if let pending = swallowedKeyUpCode, pending == code {
                swallowedKeyUpCode = nil
                return nil
            }

        default:
            break
        }
        return Unmanaged.passUnretained(event)
    }
}

// MARK: - Selected text reader

enum SelectionReader {
    static func copySelectedText(timeout: TimeInterval = 0.7) -> String? {
        let pasteboard = NSPasteboard.general
        let before = pasteboard.changeCount

        let source = CGEventSource(stateID: .combinedSessionState)

        guard let down = CGEvent(keyboardEventSource: source, virtualKey: 8, keyDown: true),
              let up = CGEvent(keyboardEventSource: source, virtualKey: 8, keyDown: false) else {
            return nil
        }
        down.flags = .maskCommand
        up.flags = .maskCommand
        down.setIntegerValueField(.eventSourceUserData, value: 0x5764_6579)
        up.setIntegerValueField(.eventSourceUserData, value: 0x5764_6579)
        down.post(tap: .cghidEventTap)
        up.post(tap: .cghidEventTap)

        let deadline = Date().addingTimeInterval(timeout)
        while Date() < deadline {
            if pasteboard.changeCount != before {
                let text = pasteboard.string(forType: .string)?
                    .trimmingCharacters(in: .whitespacesAndNewlines)
                return (text?.isEmpty ?? true) ? nil : text
            }
            usleep(20_000)
        }
        return nil
    }
}

// MARK: - Fullscreen detection

enum Fullscreen {
    static func frontmostFullscreenApp() -> Bool {
        guard let app = NSWorkspace.shared.frontmostApplication else { return false }
        if app.processIdentifier == ProcessInfo.processInfo.processIdentifier { return false }
        let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements],
                                                 kCGNullWindowID) as? [[String: Any]] ?? []
        guard let screen = NSScreen.main else { return false }
        let frame = screen.frame
        for window in windows {
            guard let owner = (window[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value,
                  owner == app.processIdentifier,
                  let layer = window[kCGWindowLayer as String] as? Int, layer == 0,
                  let boundsDict = window[kCGWindowBounds as String] as? [String: Any],
                  let rect = CGRect(dictionaryRepresentation: boundsDict as CFDictionary) else { continue }
            if rect.width >= frame.width - 2 && rect.height >= frame.height - 2 {
                return true
            }
        }
        return false
    }
}
