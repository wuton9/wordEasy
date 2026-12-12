import Cocoa
import ApplicationServices
import ServiceManagement

final class SettingsWindowController: NSObject, NSWindowDelegate {
    var onOpenWordbook: (() -> Void)?
    var onOpenHistory: (() -> Void)?
    var onQuit: (() -> Void)?
    var onLanguageChanged: (() -> Void)?
    var onTriggerChanged: (() -> Void)?

    private var window: NSWindow?
    private var triggerLabel: NSTextField?
    private var captureHint: NSTextField?
    private var latencyLabel: NSTextField?
    private var opacityLabel: NSTextField?
    private var capturing = false
    private var localMonitor: Any?

    var isVisible: Bool { window?.isVisible ?? false }
    var windowForSnapshot: NSWindow? { window }

    func show() {
        if window == nil {
            let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 520),
                                  styleMask: [.titled, .closable, .miniaturizable],
                                  backing: .buffered, defer: false)
            window.title = L("settings.title")
            window.isReleasedWhenClosed = false
            window.delegate = self
            window.center()
            self.window = window
        }
        rebuild()
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func close() {
        window?.close()
    }

    func refreshLanguage() {
        window?.title = L("settings.title")
        rebuild()
    }

    // MARK: build

    private func rebuild() {
        guard let window else { return }
        let config = Store.shared.config

        let root = NSStackView()
        root.orientation = .vertical
        root.alignment = .leading
        root.spacing = 14
        root.edgeInsets = NSEdgeInsets(top: 22, left: 24, bottom: 22, right: 24)
        root.translatesAutoresizingMaskIntoConstraints = false

        // title
        let title = NSTextField(labelWithString: L10n.shared.appName)
        title.font = Theme.font(22, .bold)
        let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "1.0"
        let subtitle = NSTextField(labelWithString: "\(L("settings.version")) \(version) · macOS")
        subtitle.font = Theme.font(11)
        subtitle.textColor = .secondaryLabelColor
        let titleStack = NSStackView(views: [title, subtitle])
        titleStack.orientation = .vertical
        titleStack.alignment = .leading
        titleStack.spacing = 2

        root.addArrangedSubview(titleStack)
        root.addArrangedSubview(Theme.separator())
        root.setCustomSpacing(16, after: root.arrangedSubviews.last!)

        // permission
        if !InputMonitorShared.isTrusted {
            let status = NSTextField(labelWithString: L("settings.not_granted"))
            status.font = Theme.font(12)
            status.textColor = .systemOrange
            let button = Theme.button(L("settings.grant"), target: self, action: #selector(grantTapped))
            root.addArrangedSubview(row(L("settings.perm"), [status, button]))
        }

        // trigger
        let value = NSTextField(labelWithString: Trigger.describe(config.mouseTrigger))
        value.font = Theme.font(13, .medium)
        value.textColor = .labelColor
        triggerLabel = value
        let change = Theme.button(L("settings.change"), target: self, action: #selector(changeTriggerTapped))
        root.addArrangedSubview(row(L("settings.trigger"), [value, change]))

        captureHint = NSTextField(labelWithString: capturing ? L("settings.press") : L("settings.trigger_hint"))
        captureHint?.font = Theme.font(11)
        captureHint?.textColor = capturing ? .systemBlue : .tertiaryLabelColor
        root.addArrangedSubview(captureHint!)

        // target language
        let targetPopup = NSPopUpButton(frame: .zero, pullsDown: false)
        targetPopup.controlSize = .small
        targetPopup.font = Theme.font(12)
        for language in LanguageCatalog.all {
            targetPopup.addItem(withTitle: language.displayName)
            targetPopup.lastItem?.representedObject = language.code
        }
        if let index = LanguageCatalog.all.firstIndex(where: { $0.code == config.targetLang }) {
            targetPopup.selectItem(at: index)
        }
        targetPopup.target = self
        targetPopup.action = #selector(targetChanged(_:))
        targetPopup.widthAnchor.constraint(equalToConstant: 240).isActive = true
        root.addArrangedSubview(row(L("settings.target"), [targetPopup]))

        // ui language
        let uiPopup = NSPopUpButton(frame: .zero, pullsDown: false)
        uiPopup.controlSize = .small
        uiPopup.font = Theme.font(12)
        uiPopup.addItem(withTitle: L("lang.system"))
        uiPopup.lastItem?.representedObject = "system"
        for code in L10n.supported {
            uiPopup.addItem(withTitle: L10n.languageNames[code] ?? code)
            uiPopup.lastItem?.representedObject = code
        }
        if let index = uiPopup.itemArray.firstIndex(where: { ($0.representedObject as? String) == config.systemLanguage }) {
            uiPopup.selectItem(at: index)
        }
        uiPopup.target = self
        uiPopup.action = #selector(uiLanguageChanged(_:))
        uiPopup.widthAnchor.constraint(equalToConstant: 240).isActive = true
        root.addArrangedSubview(row(L("settings.ui"), [uiPopup]))

        // display mode
        let modePopup = NSPopUpButton(frame: .zero, pullsDown: false)
        modePopup.controlSize = .small
        modePopup.font = Theme.font(12)
        for mode in PopupMode.allCases {
            modePopup.addItem(withTitle: mode.title)
            modePopup.lastItem?.representedObject = mode.rawValue
        }
        if let index = PopupMode.allCases.firstIndex(where: { $0.rawValue == config.displayMode }) {
            modePopup.selectItem(at: index)
        }
        modePopup.target = self
        modePopup.action = #selector(displayModeChanged(_:))
        modePopup.widthAnchor.constraint(equalToConstant: 240).isActive = true
        root.addArrangedSubview(row(L("settings.mode"), [modePopup]))

        // bubble transparency
        let slider = NSSlider(value: config.bubbleTransparency, minValue: 0, maxValue: 0.9,
                              target: self, action: #selector(opacityChanged(_:)))
        slider.controlSize = .small
        slider.isContinuous = true
        slider.widthAnchor.constraint(equalToConstant: 150).isActive = true
        let percent = NSTextField(labelWithString: "\(Int((config.bubbleTransparency * 100).rounded()))%")
        percent.font = Theme.font(11)
        percent.textColor = .secondaryLabelColor
        opacityLabel = percent
        root.addArrangedSubview(row(L("settings.opacity"), [slider, percent]))

        // fixed corner
        let cornerPopup = NSPopUpButton(frame: .zero, pullsDown: false)
        cornerPopup.controlSize = .small
        cornerPopup.font = Theme.font(12)
        for corner in PopupCorner.allCases {
            cornerPopup.addItem(withTitle: corner.title)
            cornerPopup.lastItem?.representedObject = corner.rawValue
        }
        if let index = PopupCorner.allCases.firstIndex(where: { $0.rawValue == config.fixedCorner }) {
            cornerPopup.selectItem(at: index)
        }
        cornerPopup.target = self
        cornerPopup.action = #selector(cornerChanged(_:))
        cornerPopup.widthAnchor.constraint(equalToConstant: 240).isActive = true
        root.addArrangedSubview(row(L("settings.corner"), [cornerPopup]))

        // display content
        root.addArrangedSubview(Theme.separator())
        root.setCustomSpacing(16, after: root.arrangedSubviews.last!)

        let contentHeader = NSTextField(labelWithString: L("settings.content"))
        contentHeader.font = Theme.font(12, .semibold)
        contentHeader.textColor = .secondaryLabelColor
        root.addArrangedSubview(contentHeader)

        for (title, value, action) in [
            (L("settings.show_ipa"), config.showIPA, #selector(showIPAChanged(_:))),
            (L("settings.show_pos"), config.showPOS, #selector(showPOSChanged(_:))),
            (L("settings.show_examples"), config.showExamples, #selector(showExamplesChanged(_:))),
            (L("settings.show_context"), config.showContext, #selector(showContextChanged(_:))),
        ] {
            let toggle = NSSwitch()
            toggle.state = value ? .on : .off
            toggle.target = self
            toggle.action = action
            root.addArrangedSubview(row(title, [toggle]))
        }

        // translation source
        let sourcePopup = NSPopUpButton(frame: .zero, pullsDown: false)
        sourcePopup.controlSize = .small
        sourcePopup.font = Theme.font(12)
        let sources: [(String, String)] = [
            ("auto", L("settings.auto")),
            ("google", "Google"),
            ("google_alt", "Google (alt)"),
            ("mymemory", "MyMemory"),
        ]
        for source in sources {
            sourcePopup.addItem(withTitle: source.1)
            sourcePopup.lastItem?.representedObject = source.0
        }
        if let index = sources.firstIndex(where: { $0.0 == config.translationSource }) {
            sourcePopup.selectItem(at: index)
        }
        sourcePopup.target = self
        sourcePopup.action = #selector(sourceChanged(_:))
        sourcePopup.widthAnchor.constraint(equalToConstant: 210).isActive = true
        let testButton = Theme.button(L("settings.test"), target: self, action: #selector(testTapped))
        root.addArrangedSubview(row(L("settings.source"), [sourcePopup, testButton]))

        latencyLabel = NSTextField(labelWithString: latencySummary())
        latencyLabel?.font = Theme.font(11)
        latencyLabel?.textColor = .tertiaryLabelColor
        root.addArrangedSubview(latencyLabel!)

        // switches
        root.addArrangedSubview(Theme.separator())
        root.setCustomSpacing(16, after: root.arrangedSubviews.last!)

        let autoSwitch = NSSwitch()
        autoSwitch.state = config.autoTranslateSelection ? .on : .off
        autoSwitch.target = self
        autoSwitch.action = #selector(autoTranslateChanged(_:))
        root.addArrangedSubview(row(L("settings.autotranslate"), [autoSwitch]))

        let pauseSwitch = NSSwitch()
        pauseSwitch.state = config.autoPauseFullscreen ? .on : .off
        pauseSwitch.target = self
        pauseSwitch.action = #selector(pauseChanged(_:))
        root.addArrangedSubview(row(L("settings.pause"), [pauseSwitch]))

        let loginSwitch = NSSwitch()
        loginSwitch.state = SMAppService.mainApp.status == .enabled ? .on : .off
        loginSwitch.target = self
        loginSwitch.action = #selector(loginChanged(_:))
        root.addArrangedSubview(row(L("settings.launch"), [loginSwitch]))

        // footer
        root.addArrangedSubview(Theme.separator())
        root.setCustomSpacing(16, after: root.arrangedSubviews.last!)

        let wordbookButton = Theme.button(L("settings.wordbook"), symbol: "book", target: self, action: #selector(wordbookTapped))
        let historyButton = Theme.button(L("menu.history"), symbol: "clock.arrow.circlepath", target: self, action: #selector(historyTapped))
        let quitButton = Theme.button(L("settings.quit"), symbol: "power", target: self, action: #selector(quitTapped))
        let footer = NSStackView(views: [wordbookButton, historyButton, NSView(), quitButton])
        footer.orientation = .horizontal
        footer.spacing = 10
        footer.translatesAutoresizingMaskIntoConstraints = false
        footer.widthAnchor.constraint(equalToConstant: 512).isActive = true
        root.addArrangedSubview(footer)

        // install
        let container = NSView()
        container.addSubview(root)
        NSLayoutConstraint.activate([
            root.leadingAnchor.constraint(equalTo: container.leadingAnchor),
            root.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            root.topAnchor.constraint(equalTo: container.topAnchor),
            root.bottomAnchor.constraint(equalTo: container.bottomAnchor),
        ])
        for view in root.arrangedSubviews where !(view is NSBox) {
            view.widthAnchor.constraint(equalToConstant: 512).isActive = true
        }

        window.contentView = container
        container.layoutSubtreeIfNeeded()
        var frame = window.frame
        let height = root.fittingSize.height
        frame.size = NSSize(width: 560, height: height)
        window.setContentSize(frame.size)
        window.center()
    }

    private func row(_ title: String, _ controls: [NSView]) -> NSStackView {
        let label = NSTextField(labelWithString: title)
        label.font = Theme.font(13)
        label.textColor = .labelColor
        let stack = NSStackView(views: [label, NSView()] + controls)
        stack.orientation = .horizontal
        stack.alignment = .centerY
        stack.spacing = 10
        stack.translatesAutoresizingMaskIntoConstraints = false
        stack.widthAnchor.constraint(equalToConstant: 512).isActive = true
        return stack
    }

    private func latencySummary() -> String {
        let latency = Store.shared.config.translationLatency
        guard !latency.isEmpty else { return "" }
        let parts = TranslationService.orderedProviders
            .filter { latency[$0] != nil }
            .map { provider -> String in
                let seconds = latency[provider] ?? 0
                let name = TranslationService.providerNames[provider] ?? provider
                return seconds >= 90 ? "\(name) —" : String(format: "%@ %.2fs", name, seconds)
            }
        return L("settings.latency") + "  " + parts.joined(separator: "   ")
    }

    // MARK: actions

    @objc private func grantTapped() {
        InputMonitorShared.requestPermissionPrompt()
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
            InputMonitorShared.refreshPermission()
            self?.rebuild()
        }
    }

    @objc private func changeTriggerTapped() {
        startCapture()
    }

    private func startCapture() {
        capturing = true
        captureHint?.stringValue = L("settings.press")
        captureHint?.textColor = .systemBlue
        stopLocalMonitor()
        localMonitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .otherMouseDown]) { [weak self] event in
            guard let self, self.capturing else { return event }
            return self.handleCaptureEvent(event) ? nil : event
        }
    }

    private func stopLocalMonitor() {
        if let localMonitor {
            NSEvent.removeMonitor(localMonitor)
            self.localMonitor = nil
        }
    }

    private func handleCaptureEvent(_ event: NSEvent) -> Bool {
        if event.type == .otherMouseDown {
            let button = Int(event.buttonNumber)
            if let name = ["xbutton1": 3, "xbutton2": 4, "middle": 2]
                .first(where: { $0.value == button })?.key {
                didCapture("mouse:" + name)
                return true
            }
            return false
        }

        if event.keyCode == 53 {
            didCancelCapture()
            return true
        }
        guard let key = KeyNames.name(for: event.keyCode) else { return true }
        if let combo = Trigger.combo(from: event.modifierFlags, key: key) {
            captureHint?.stringValue = Trigger.prettyKey(combo)
            didCapture("key:" + combo)
        } else {
            captureHint?.stringValue = L("settings.need_combo")
            captureHint?.textColor = .systemOrange
            NSSound.beep()
        }
        return true
    }

    func windowWillClose(_ notification: Notification) {
        if capturing { didCancelCapture() }
    }

    func didCapture(_ trigger: String) {
        capturing = false
        stopLocalMonitor()
        var value = trigger
        if value.hasPrefix("mouse:") {
            value = String(value.dropFirst(6))
        }
        Store.shared.updateConfig { $0.mouseTrigger = value }
        triggerLabel?.stringValue = Trigger.describe(value)
        captureHint?.stringValue = L("settings.trigger_hint")
        captureHint?.textColor = .tertiaryLabelColor
        onTriggerChanged?()
        Store.shared.log("trigger changed: \(value)")
    }

    func didCancelCapture() {
        capturing = false
        stopLocalMonitor()
        captureHint?.stringValue = L("settings.trigger_hint")
        captureHint?.textColor = .tertiaryLabelColor
    }

    @objc private func targetChanged(_ sender: NSPopUpButton) {
        guard let code = sender.selectedItem?.representedObject as? String else { return }
        Store.shared.updateConfig { $0.targetLang = code }
    }

    @objc private func uiLanguageChanged(_ sender: NSPopUpButton) {
        guard let code = sender.selectedItem?.representedObject as? String else { return }
        Store.shared.updateConfig { $0.systemLanguage = code }
        L10n.shared.load(setting: code)
        rebuild()
        onLanguageChanged?()
    }

    @objc private func displayModeChanged(_ sender: NSPopUpButton) {
        guard let value = sender.selectedItem?.representedObject as? String else { return }
        Store.shared.updateConfig { $0.displayMode = value }
    }

    @objc private func opacityChanged(_ sender: NSSlider) {
        Store.shared.updateConfig { $0.bubbleTransparency = sender.doubleValue }
        opacityLabel?.stringValue = "\(Int((sender.doubleValue * 100).rounded()))%"
    }

    @objc private func cornerChanged(_ sender: NSPopUpButton) {
        guard let value = sender.selectedItem?.representedObject as? String else { return }
        Store.shared.updateConfig { $0.fixedCorner = value }
    }

    @objc private func sourceChanged(_ sender: NSPopUpButton) {
        guard let code = sender.selectedItem?.representedObject as? String else { return }
        Store.shared.updateConfig { $0.translationSource = code }
        _ = code
    }

    @objc private func testTapped() {
        latencyLabel?.stringValue = L("settings.testing")
        let target = Store.shared.config.targetLang
        TranslationService.shared.testLatency(target: target) { [weak self] results in
            Store.shared.updateConfig { $0.translationLatency = results }
            self?.latencyLabel?.stringValue = self?.latencySummary() ?? ""
        }
    }

    @objc private func autoTranslateChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.autoTranslateSelection = sender.state == .on }
    }

    @objc private func pauseChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.autoPauseFullscreen = sender.state == .on }
    }

    @objc private func loginChanged(_ sender: NSSwitch) {
        let service = SMAppService.mainApp
        do {
            if sender.state == .on {
                try service.register()
            } else {
                try service.unregister()
            }
            Store.shared.updateConfig { $0.launchAtLogin = sender.state == .on }
        } catch {
            Store.shared.log("login item error: \(error.localizedDescription)")
            sender.state = service.status == .enabled ? .on : .off
            let alert = NSAlert()
            alert.messageText = L("settings.launch")
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
    }

    @objc private func showIPAChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.showIPA = sender.state == .on }
    }

    @objc private func showPOSChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.showPOS = sender.state == .on }
    }

    @objc private func showExamplesChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.showExamples = sender.state == .on }
    }

    @objc private func showContextChanged(_ sender: NSSwitch) {
        Store.shared.updateConfig { $0.showContext = sender.state == .on }
    }

    @objc private func historyTapped() {
        onOpenHistory?()
    }

    @objc private func wordbookTapped() {
        onOpenWordbook?()
    }

    @objc private func quitTapped() {
        onQuit?()
    }
}

// Shared monitor accessor used by the UI layer.
enum InputMonitorShared {
    static var monitor: InputMonitor?

    static var isTrusted: Bool {
        guard let monitor else { return AXIsProcessTrusted() }
        monitor.refreshPermission()
        return monitor.isTrusted
    }

    static func beginCapture() { monitor?.beginCapture() }
    static func endCapture() { monitor?.endCapture() }
    static func requestPermissionPrompt() { monitor?.requestPermissionPrompt() }
    static func refreshPermission() { monitor?.refreshPermission() }
}

