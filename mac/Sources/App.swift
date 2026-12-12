import Cocoa
import ServiceManagement

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var statusItem: NSStatusItem?
    private var monitor: InputMonitor?
    private let popup = PopupController()
    private let settings = SettingsWindowController()
    private let wordbook = WordbookWindowController()
    private let history = HistoryWindowController()
    private var fullscreenTimer: Timer?
    private var pausedByFullscreen = false
    private var permissionTimer: Timer?
    private var instanceLockFD: Int32 = -1
    private var lastLookupText: String?
    private var lastLookupContext: String?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let headless = CommandLine.arguments.contains("--selftest")
            || CommandLine.arguments.contains("--snapshot")
            || CommandLine.arguments.contains("--uitest")
            || CommandLine.arguments.contains("--contexttest")
            || CommandLine.arguments.contains("--exporttest")
        if CommandLine.arguments.contains("--snapshot") {
            NSApp.appearance = NSAppearance(named: .aqua)
        }
        if !headless, !acquireInstanceLock() {
            Store.shared.log("another instance is running, asking it to show settings")
            DistributedNotificationCenter.default().post(
                name: .init("com.wodeyi.easyword.activate"), object: nil)
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) { exit(0) }
            return
        }

        DistributedNotificationCenter.default().addObserver(
            forName: .init("com.wodeyi.easyword.activate"),
            object: nil, queue: .main) { [weak self] _ in
            Store.shared.log("activate request from second instance")
            self?.settings.show()
        }

        L10n.shared.load(setting: Store.shared.config.systemLanguage)
        LanguageCatalog.load()

        buildMainMenu()
        buildStatusItem()

        let monitor = InputMonitor()
        self.monitor = monitor
        InputMonitorShared.monitor = monitor
        monitor.onTrigger = { [weak self] in self?.manualTrigger() }
        monitor.onAutoSelect = { [weak self] in self?.autoSelect() }
        monitor.onQuitHotkey = { NSApp.terminate(nil) }
        monitor.onEscape = { [weak self] in
            if self?.popup.isOpen == true { self?.popup.close() }
        }

        settings.onOpenWordbook = { [weak self] in self?.wordbook.show() }
        settings.onOpenHistory = { [weak self] in self?.history.show() }
        settings.onQuit = { NSApp.terminate(nil) }
        settings.onLanguageChanged = { [weak self] in self?.applyLanguage() }
        settings.onTriggerChanged = { [weak self] in
            self?.monitor?.reloadTrigger()
            self?.buildStatusItem()
        }

        wordbook.onOpenSettings = { [weak self] in self?.settings.show() }

        popup.onSourceLanguageChanged = { [weak self] code in self?.retranslate(source: code) }
        popup.onOpenWordbook = { [weak self] in self?.wordbook.show() }
        popup.onOpenSettings = { [weak self] in self?.settings.show() }

        if monitor.start() {
            Store.shared.log("started, hook running")
        } else {
            Store.shared.log("accessibility not granted (waiting for user action)")
        }
        buildStatusItem()

        NotificationCenter.default.addObserver(self, selector: #selector(appBecameActive),
                                               name: NSApplication.didBecomeActiveNotification, object: nil)

        fullscreenTimer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            self?.checkFullscreen()
        }

        if CommandLine.arguments.contains("--exporttest") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in
                _ = self
                let entries = [
                    WordEntry(time: "2026-12-12 10:00:00", text: "propagation",
                              ipa: "/ˌprɒpəˈɡeɪʃən/", translation: "传播", lang: "en",
                              id: "vocab_000001", pos: "noun",
                              example: "Signal propagation in free space, with a comma.",
                              exampleTranslation: "自由空间中的信号传播。",
                              context: "The signal undergoes propagation loss.", source: "Lecture 3.pdf"),
                    WordEntry(time: "2026-12-12 10:05:00", text: "attenuation",
                              ipa: "/əˌtenjʊˈeɪʃən/", translation: "衰减", lang: "en",
                              id: "vocab_000002", pos: "noun",
                              example: "He said \"attenuation\" matters.",
                              exampleTranslation: "他说\"衰减\"很重要。",
                              context: "The attenuation of the transmitted signal.", source: "Lecture 4.pdf"),
                    WordEntry(time: "2026-12-12 10:10:00", text: "=SUM(A1:A2)",
                              ipa: "", translation: "公式测试", lang: "en",
                              id: "vocab_000003", pos: "", example: "", exampleTranslation: "",
                              context: "", source: "")
                ]
                let fm = FileManager.default
                try? fm.createDirectory(atPath: "/tmp/we_export", withIntermediateDirectories: true)
                try? Exporter.csvData(entries).write(to: URL(fileURLWithPath: "/tmp/we_export/wordbook.csv"))
                try? Exporter.writeAPKG(entries, to: URL(fileURLWithPath: "/tmp/we_export/wordbook.apkg"))
                try? Exporter.writePDF(entries, to: URL(fileURLWithPath: "/tmp/we_export/wordbook.pdf"))
                print("exporttest done")
                exit(0)
            }
        }

        if CommandLine.arguments.contains("--contexttest") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in
                let point = NSPoint(x: 420, y: (NSScreen.main?.frame.height ?? 900) - 160)
                self?.popup.presentLoading(at: point)
                let sample = TranslationResult(text: "bank", translation: "银行",
                                               detected: "en", provider: "google", ipa: nil)
                self?.finishTranslation(sample, context: "You can bank on me to help you.")
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 8) {
                print("contexttest finished")
                exit(0)
            }
        }

        if CommandLine.arguments.contains("--uitest") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in
                let point = NSPoint(x: 420, y: (NSScreen.main?.frame.height ?? 900) - 160)
                self?.popup.presentLoading(at: point)
                self?.translate("hello", context: nil)
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 10) {
                print("uitest finished")
                exit(0)
            }
        }

        if CommandLine.arguments.contains("--snapshot") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) { [weak self] in
                self?.runSnapshot()
            }
        }

        if CommandLine.arguments.contains("--demo") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.7) { [weak self] in
                let point = NSPoint(x: 420, y: (NSScreen.main?.frame.height ?? 900) - 160)
                self?.popup.presentLoading(at: point)
                self?.popup.show(result: TranslationResult(text: "bonjour",
                                                          translation: "你好；日安",
                                                          detected: "fr", provider: "google",
                                                          ipa: "/bɔ̃.ʒuʁ/"))
                self?.settings.show()
            }
        }

        let demo = CommandLine.arguments.contains("--demo") || CommandLine.arguments.contains("--snapshot")
        let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0"
        if !demo, !monitor.isTrusted {
            if UserDefaults.standard.string(forKey: "permissionNoticeVersion") != version {
                UserDefaults.standard.set(version, forKey: "permissionNoticeVersion")
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in
                    self?.settings.show()
                }
            }
        }

        if !demo, !Store.shared.config.firstRunDone {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in
                self?.showOnboarding()
            }
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        Store.shared.saveConfig()
        Store.shared.log("terminated")
    }

    // MARK: status item

    private func buildStatusItem() {
        if statusItem == nil {
            statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        }
        guard let statusItem, let button = statusItem.button else { return }
        let trusted = monitor?.isTrusted ?? AXIsProcessTrusted()
        let symbol = trusted ? "character.book.closed.fill" : "exclamationmark.triangle.fill"
        let image = NSImage(systemSymbolName: symbol, accessibilityDescription: L10n.shared.appName)
        image?.isTemplate = true
        button.image = image
        button.toolTip = trusted ? L10n.shared.appName : L("menu.perm")
        statusItem.menu = buildMenu()
    }

    private func buildMenu() -> NSMenu {
        let menu = NSMenu()
        menu.delegate = self
        let config = Store.shared.config

        let title = NSMenuItem(title: L10n.shared.appName, action: nil, keyEquivalent: "")
        title.isEnabled = false
        menu.addItem(title)
        menu.addItem(.separator())

        if !(monitor?.isTrusted ?? false) {
            let permission = NSMenuItem(title: "⚠︎ " + L("menu.perm"),
                                        action: #selector(openAccessibility), keyEquivalent: "")
            permission.target = self
            menu.addItem(permission)
            menu.addItem(.separator())
        }

        let settingsItem = NSMenuItem(title: L("menu.settings"), action: #selector(openSettings), keyEquivalent: ",")
        settingsItem.target = self
        menu.addItem(settingsItem)

        let wordbookItem = NSMenuItem(title: L("menu.wordbook"), action: #selector(openWordbook), keyEquivalent: "b")
        wordbookItem.target = self
        menu.addItem(wordbookItem)
        menu.addItem(.separator())

        let auto = NSMenuItem(title: L("menu.autotranslate"), action: #selector(toggleAuto), keyEquivalent: "")
        auto.target = self
        auto.state = config.autoTranslateSelection ? .on : .off
        menu.addItem(auto)

        let pause = NSMenuItem(title: L("menu.pause"), action: #selector(togglePause), keyEquivalent: "")
        pause.target = self
        pause.state = config.autoPauseFullscreen ? .on : .off
        menu.addItem(pause)

        let login = NSMenuItem(title: L("menu.launch"), action: #selector(toggleLogin), keyEquivalent: "")
        login.target = self
        login.state = Store.shared.config.launchAtLogin ? .on : .off
        menu.addItem(login)
        menu.addItem(.separator())

        let about = NSMenuItem(title: L("menu.about"), action: #selector(showAbout), keyEquivalent: "")
        about.target = self
        menu.addItem(about)

        let uninstall = NSMenuItem(title: L("menu.uninstall"), action: #selector(clearData), keyEquivalent: "")
        uninstall.target = self
        menu.addItem(uninstall)

        let quit = NSMenuItem(title: L("common.quit"), action: #selector(quit), keyEquivalent: "q")
        quit.target = self
        menu.addItem(quit)
        return menu
    }

    func menuWillOpen(_ menu: NSMenu) {
        monitor?.refreshPermission()
        if monitor?.isTrusted == true, monitor?.isRunning == false {
            monitor?.start()
            Store.shared.log("hook started from menu")
        }
        statusItem?.menu = buildMenu()
    }

    // MARK: language

    private func applyLanguage() {
        buildStatusItem()
        settings.refreshLanguage()
        wordbook.refreshLanguage()
        history.refreshLanguage()
        popup.close()
        Store.shared.log("ui language changed: \(L10n.shared.language)")
    }

    // MARK: triggers

    private func manualTrigger() {
        guard !monitorPaused() else { return }
        Store.shared.log("manual trigger")
        popup.presentLoading(at: NSEvent.mouseLocation)
        captureAndTranslate(manual: true)
    }

    private func autoSelect() {
        guard !monitorPaused() else { return }
        guard popup.isOpen else {
            Store.shared.log("auto selection skipped: translation window closed")
            return
        }
        captureAndTranslate(manual: false)
    }

    private func captureAndTranslate(manual: Bool) {
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            guard let self else { return }
            // Accessibility queries can block briefly; keep them off the main thread.
            let selection = AXSelectionReader.inspect()
            if let rect = selection.rect {
                DispatchQueue.main.async { self.popup.setAnchor(rect: rect) }
            }
            guard let text = SelectionReader.copySelectedText() else {
                DispatchQueue.main.async {
                    self.popup.showError(L("popup.empty"), original: nil)
                }
                Store.shared.log("selection empty")
                return
            }
            Store.shared.log("selection: \(text.prefix(60))")
            let context = selection.sentence
            DispatchQueue.main.async {
                self.translate(text, context: context)
            }
        }
    }

    private func translate(_ text: String, context: String?) {
        let config = Store.shared.config
        lastLookupText = text
        lastLookupContext = context
        Store.shared.log("lookup: '\(text.prefix(60))'")

        TranslationService.shared.translate(text: text,
                                            target: config.targetLang,
                                            preferred: config.translationSource) { [weak self] result in
            // URLSession callbacks arrive on a background queue: all AppKit work
            // must hop back to the main thread, otherwise NSWindow throws.
            DispatchQueue.main.async {
                guard let self else { return }
                switch result {
                case .success(let translation):
                    self.presentTranslation(translation, context: context, sourceText: text)
                case .failure(let error):
                    let message = (error as? TranslationError)?.errorDescription ?? error.localizedDescription
                    self.popup.showError(message == "empty" ? L("popup.empty") : "\(L("popup.error")): \(message)",
                                         original: text)
                    Store.shared.log("translate error: \(message)")
                }
            }
        }
    }

    /// Re-translates the current lookup with a language chosen in the popup.
    /// The override only lasts for this lookup; the next lookup auto-detects.
    private func retranslate(source: String) {
        guard let text = lastLookupText else { return }
        let config = Store.shared.config
        Store.shared.log("retranslate as \(source)")
        popup.beginReload()
        TranslationService.shared.translate(text: text,
                                            target: config.targetLang,
                                            preferred: config.translationSource,
                                            source: source) { [weak self] result in
            DispatchQueue.main.async {
                guard let self else { return }
                switch result {
                case .success(let translation):
                    self.presentTranslation(translation, context: self.lastLookupContext, sourceText: text)
                case .failure(let error):
                    let message = (error as? TranslationError)?.errorDescription ?? error.localizedDescription
                    self.popup.showError("\(L("popup.error")): \(message)", original: text)
                }
            }
        }
    }

    private func presentTranslation(_ incoming: TranslationResult,
                                    context: String?,
                                    sourceText: String) {
        var translation = incoming
        guard popup.isOpen else { return }
        let deliver: (TranslationResult) -> Void = { value in
            self.finishTranslation(value, context: context)
        }
        let normalized = LanguageCatalog.normalize(translation.detected)
        let ipaRequest: ((@escaping (String?) -> Void) -> Void)?
        if normalized == "fr" {
            ipaRequest = { done in TranslationService.shared.frenchIPA(for: sourceText, completion: done) }
        } else if normalized == "en", Store.shared.config.showIPA {
            ipaRequest = { done in TranslationService.shared.englishIPA(for: sourceText, completion: done) }
        } else {
            ipaRequest = nil
        }
        if let ipaRequest, Store.shared.config.showIPA {
            ipaRequest { ipa in
                DispatchQueue.main.async {
                    translation.ipa = ipa
                    deliver(translation)
                }
            }
        } else {
            deliver(translation)
        }
    }

    /// Resolves context, dictionary data and the phrase-window meaning BEFORE
    /// showing the result, so the popup never flips from "银行" to "指望我".
    private func finishTranslation(_ translation: TranslationResult, context: String?) {
        guard popup.isOpen else { return }
        let config = Store.shared.config
        let sameLanguage = LanguageCatalog.normalize(translation.detected)
            == LanguageCatalog.normalize(config.targetLang)
        let isWord = translation.text.split(whereSeparator: { $0.isWhitespace }).count == 1
        let validContext: String? = {
            guard !sameLanguage, let context, !context.isEmpty,
                  context != translation.text, context.count <= 240 else { return nil }
            return context
        }()
        guard let context = validContext, isWord else {
            var plain = translation
            plain.context = validContext
            Store.shared.addHistory(text: plain.text,
                                    translation: plain.translation,
                                    lang: plain.detected,
                                    context: validContext)
            popup.show(result: plain)
            return
        }

        var updated = translation
        updated.context = context
        popup.beginReload()

        let box = ExtrasBox()
        let group = DispatchGroup()
        group.enter()
        TranslationService.shared.translate(text: context,
                                            target: config.targetLang,
                                            preferred: config.translationSource) { result in
            if case .success(let value) = result,
               !value.translation.isEmpty, value.translation != context {
                box.lock.lock()
                box.sentence = value.translation
                box.lock.unlock()
            }
            group.leave()
        }

        if isWord {
            group.enter()
            loadGroups(for: translation.text, detected: translation.detected) { groups in
                box.lock.lock()
                box.groups = groups
                box.lock.unlock()
                group.leave()
            }
            if (config.showPOS || config.showExamples),
               LanguageCatalog.normalize(translation.detected) == "en" {
                group.enter()
                DictionaryService.shared.senses(for: translation.text, context: context) { senses in
                    box.lock.lock()
                    box.senses = senses
                    box.lock.unlock()
                    group.leave()
                }
            }
            group.enter()
            contextualGloss(word: translation.text, sentence: context,
                            target: config.targetLang,
                            wordTranslation: translation.translation) { gloss in
                box.lock.lock()
                box.gloss = gloss
                box.lock.unlock()
                group.leave()
            }
        }

        var delivered = false
        let deliver: () -> Void = { [weak self] in
            guard let self, !delivered else { return }
            delivered = true
            let (sentence, groups, senses, gloss) = box.snapshot()
            var final = updated
            final.contextTranslation = sentence
            final.groups = groups
            final.senses = senses
            if let gloss, !gloss.isEmpty {
                final.translation = gloss
            } else if let sentence,
                      let adjusted = Self.matchCandidate(groups: groups,
                                                         sentence: sentence,
                                                         current: final.translation) {
                final.translation = adjusted
            }
            Store.shared.log("extras delivered: sentence=\(sentence?.prefix(30) ?? "nil") groups=\(groups.count) final=\(final.translation.prefix(20))")
            Store.shared.addHistory(text: final.text,
                                    translation: final.translation,
                                    lang: final.detected,
                                    context: context)
            self.popup.show(result: final)
        }

        group.notify(queue: .main, execute: deliver)
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.0, execute: deliver)
    }

    private static func matchCandidate(groups: [DictionaryGroup],
                                       sentence: String,
                                       current: String) -> String? {
        groups.flatMap { $0.terms }
            .sorted { $0.count > $1.count }
            .first { !$0.isEmpty && $0 != current && sentence.contains($0) }
    }

    /// Loads dictionary groups.    /// Loads dictionary groups. Google only returns them for some language
    /// pairs; otherwise the word is pivoted through English, then through
    /// Chinese (which Google translates reliably) as a last resort.
    private func loadGroups(for word: String, detected: String,
                            completion: @escaping ([DictionaryGroup]) -> Void) {
        let target = Store.shared.config.targetLang
        TranslationService.shared.dictionaryGroups(text: word, target: target) { groups in
            if !groups.isEmpty {
                completion(groups)
                return
            }
            let normalized = LanguageCatalog.normalize(detected)
            let source = normalized == "en" ? "auto" : normalized
            TranslationService.shared.translate(text: word, target: "en",
                                                preferred: "google", source: source) { result in
                let english = (try? result.get())?.translation
                    .trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                if !english.isEmpty,
                   english.lowercased() != word.lowercased(),
                   english.split(separator: " ").count <= 3 {
                    TranslationService.shared.dictionaryGroups(text: english, target: target) { groups in
                        if !groups.isEmpty {
                            completion(groups)
                        } else {
                            self.pivotThroughChinese(word: word, target: target, completion: completion)
                        }
                    }
                } else {
                    self.pivotThroughChinese(word: word, target: target, completion: completion)
                }
            }
        }
    }

    private func pivotThroughChinese(word: String, target: String,
                                     completion: @escaping ([DictionaryGroup]) -> Void) {
        TranslationService.shared.translate(text: word, target: "zh-CN", preferred: "google") { zhResult in
            guard case .success(let zh) = zhResult else {
                completion([])
                return
            }
            let chinese = zh.translation.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !chinese.isEmpty, chinese != word else {
                completion([])
                return
            }
            TranslationService.shared.translate(text: chinese, target: "en", preferred: "google") { enResult in
                guard case .success(let en) = enResult else {
                    completion([])
                    return
                }
                let english = en.translation.trimmingCharacters(in: .whitespacesAndNewlines)
                guard !english.isEmpty, english != chinese,
                      english.split(separator: " ").count <= 3 else {
                    completion([])
                    return
                }
                TranslationService.shared.dictionaryGroups(text: english, target: target) { completion($0) }
            }
        }
    }

    /// Translates a short window around the word ("bank on me to") which
    /// usually captures the collocation/phrasal meaning better than the word alone.
    private func contextualGloss(word: String, sentence: String?, target: String,
                                 wordTranslation: String,
                                 completion: @escaping (String?) -> Void) {
        guard let sentence, !sentence.isEmpty,
              let phrase = phraseWindow(for: word, in: sentence) else {
            completion(nil)
            return
        }
        TranslationService.shared.translate(text: phrase, target: target, preferred: "auto") { result in
            guard case .success(let value) = result else {
                completion(nil)
                return
            }
            let gloss = value.translation.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !gloss.isEmpty, gloss != wordTranslation else {
                completion(nil)
                return
            }
            completion(gloss)
        }
    }

    private func phraseWindow(for word: String, in sentence: String) -> String? {
        let tokens = sentence.split(whereSeparator: { $0.isWhitespace }).map(String.init)
        guard tokens.count > 1 else { return nil }
        let cleaned = tokens.map {
            $0.trimmingCharacters(in: CharacterSet.punctuationCharacters.union(.symbols))
        }
        guard let index = cleaned.firstIndex(where: { $0.caseInsensitiveCompare(word) == .orderedSame }) else {
            return nil
        }
        let end = min(tokens.count, index + 4)
        let phrase = tokens[index..<end].joined(separator: " ")
        return phrase.caseInsensitiveCompare(word) == .orderedSame ? nil : phrase
    }

    // MARK: pause / fullscreen

    private func monitorPaused() -> Bool {
        pausedByFullscreen || monitor?.isPaused == true
    }

    private func checkFullscreen() {
        guard Store.shared.config.autoPauseFullscreen else {
            setPaused(false)
            return
        }
        let fullscreen = Fullscreen.frontmostFullscreenApp()
        setPaused(fullscreen)
    }

    private func setPaused(_ paused: Bool) {
        guard paused != pausedByFullscreen else { return }
        pausedByFullscreen = paused
        monitor?.isPaused = paused
        if paused { popup.close() }
        Store.shared.log(paused ? "paused: fullscreen app detected" : "resumed")
    }

    // MARK: menu actions

    @objc private func openSettings() { settings.show() }

    @objc private func openAccessibility() {
        monitor?.requestPermissionPrompt()
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
    }
    @objc private func openWordbook() { wordbook.show() }

    @objc private func toggleAuto() {
        Store.shared.updateConfig { $0.autoTranslateSelection.toggle() }
        buildStatusItem()
    }

    @objc private func togglePause() {
        Store.shared.updateConfig { $0.autoPauseFullscreen.toggle() }
        if !Store.shared.config.autoPauseFullscreen { setPaused(false) }
        buildStatusItem()
    }

    @objc private func toggleLogin() {
        let service = SMAppService.mainApp
        let enabled = service.status == .enabled
        do {
            if enabled { try service.unregister() } else { try service.register() }
            Store.shared.updateConfig { $0.launchAtLogin = !enabled }
        } catch {
            Store.shared.log("login item toggle failed: \(error.localizedDescription)")
        }
        buildStatusItem()
    }

    @objc private func showAbout() {
        let alert = NSAlert()
        alert.messageText = L10n.shared.appName
        let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "1.0"
        alert.informativeText = "\(version) · macOS\n" + L("settings.trigger_hint")
        alert.addButton(withTitle: L("common.ok"))
        alert.runModal()
    }

    @objc private func quit() { NSApp.terminate(nil) }

    // MARK: onboarding / permission

    @objc private func appBecameActive() {
        monitor?.refreshPermission()
        buildStatusItem()
        if !(monitor?.isTrusted ?? false) { return }
        if monitor?.isRunning == false {
            monitor?.start()
            Store.shared.log("hook restarted after permission")
            if !Store.shared.config.firstRunDone {
                showOnboarding()
            }
        }
    }

    private func acquireInstanceLock() -> Bool {
        let path = Store.shared.dataDir.appendingPathComponent("instance.lock").path
        let fd = open(path, O_CREAT | O_RDWR, 0o644)
        guard fd >= 0 else { return true }
        if flock(fd, LOCK_EX | LOCK_NB) == 0 {
            instanceLockFD = fd
            return true
        }
        close(fd)
        return false
    }

    private func runSnapshot() {
        let point = NSPoint(x: 420, y: (NSScreen.main?.frame.height ?? 900) - 160)
        popup.presentLoading(at: point)
        let long = CommandLine.arguments.contains("--long")
        let source = long ? "bonjour, comment allez-vous ? Je voudrais réserver une table pour deux personnes ce soir, si possible près de la fenêtre, et demander si le menu propose des options végétariennes." : "bonjour, comment allez-vous ?"
        let target = long ? String(repeating: "你好，我想预订今晚两人桌，最好靠窗，并想询问菜单是否有素食选项。", count: 20) : "你好，你好吗？"
        var sample = TranslationResult(text: source,
                                       translation: target,
                                       detected: long ? "fr" : "fr", provider: "google",
                                       ipa: "/bɔ̃.ʒuʁ/")
        if CommandLine.arguments.contains("--gloss") {
            sample.text = "bank"
            sample.translation = "银行"
            sample.detected = "en"
            sample.ipa = "/bæŋk/"
            sample.context = "You can bank on me to help you."
            sample.contextTranslation = "你可以指望我来帮助你。"
            sample.translation = "指望我"
            sample.senses = []
            sample.groups = [DictionaryGroup(partOfSpeech: "noun", terms: ["银行", "岸"])]
        }
        if CommandLine.arguments.contains("--groups") {
            sample.text = "banque"
            sample.translation = "银行"
            sample.detected = "fr"
            sample.ipa = "/bɑ̃k/"
            sample.context = "Je vais à la banque pour ouvrir un compte."
            sample.contextTranslation = "我去银行开一个账户。"
            sample.senses = []
            sample.groups = [
                DictionaryGroup(partOfSpeech: "n.", terms: ["银行", "岸", "柜台"]),
                DictionaryGroup(partOfSpeech: "v.", terms: ["存钱"]),
            ]
        }
        if CommandLine.arguments.contains("--extras") {
            sample.text = "engineer"
            sample.translation = "工程师"
            sample.detected = "en"
            sample.ipa = "/ˌendʒɪˈnɪr/"
            sample.context = "The engineers who designed the bridge checked every calculation before construction began."
            sample.contextTranslation = "设计这座桥的工程师在施工开始前检查了每一项计算。"
            sample.senses = [
                Sense(partOfSpeech: "n.", definition: "a person who designs or builds machines, engines or structures", example: "The engineer inspected the bridge."),
                Sense(partOfSpeech: "v.", definition: "to design or build something using scientific principles", example: "They engineered a new cooling system."),
            ]
        }
        popup.show(result: sample)
        settings.show()
        wordbook.show()
        if CommandLine.arguments.contains("--collapsed") {
            self.popup.collapseForTesting()
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) {
            Self.render(self.popup.windowForSnapshot, "/tmp/we_popup.png")
            Self.render(self.settings.windowForSnapshot, "/tmp/we_settings.png")
            Self.render(self.wordbook.windowForSnapshot, "/tmp/we_wordbook.png")
            exit(0)
        }
    }

    private static func render(_ window: NSWindow?, _ path: String) {
        guard let window, let view = window.contentView else { return }
        view.layoutSubtreeIfNeeded()
        guard let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return }
        view.cacheDisplay(in: view.bounds, to: rep)
        if let data = rep.representation(using: .png, properties: [:]) {
            try? data.write(to: URL(fileURLWithPath: path))
            print("snapshot:", path, view.bounds.size)
        }
    }

    private func buildMainMenu() {
        let main = NSMenu()

        let appItem = NSMenuItem()
        main.addItem(appItem)
        let appMenu = NSMenu()
        let about = NSMenuItem(title: L("menu.about"), action: #selector(showAbout), keyEquivalent: "")
        about.target = self
        appMenu.addItem(about)
        appMenu.addItem(.separator())
        let settingsItem = NSMenuItem(title: L("menu.settings"), action: #selector(openSettings), keyEquivalent: ",")
        settingsItem.target = self
        appMenu.addItem(settingsItem)
        let wordbookItem = NSMenuItem(title: L("menu.wordbook"), action: #selector(openWordbook), keyEquivalent: "b")
        wordbookItem.target = self
        appMenu.addItem(wordbookItem)
        let historyItem = NSMenuItem(title: L("menu.history"), action: #selector(openHistory), keyEquivalent: "")
        historyItem.target = self
        appMenu.addItem(historyItem)
        appMenu.addItem(.separator())
        let logItem = NSMenuItem(title: L("menu.log"), action: #selector(revealLog), keyEquivalent: "")
        logItem.target = self
        appMenu.addItem(logItem)
        let folderItem = NSMenuItem(title: L("menu.datafolder"), action: #selector(revealDataFolder), keyEquivalent: "")
        folderItem.target = self
        appMenu.addItem(folderItem)
        appMenu.addItem(.separator())
        let clearItem = NSMenuItem(title: L("menu.uninstall"), action: #selector(clearData), keyEquivalent: "")
        clearItem.target = self
        appMenu.addItem(clearItem)
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: L("common.quit"),
                        action: #selector(NSApplication.terminate(_:)),
                        keyEquivalent: "q")
        appItem.submenu = appMenu

        let editItem = NSMenuItem()
        main.addItem(editItem)
        let editMenu = NSMenu(title: L("menu.edit"))
        for (title, selector, key) in [
            (L("menu.undo"), "undo:", "z"),
            (L("menu.redo"), "redo:", "Z"),
        ] {
            editMenu.addItem(withTitle: title, action: Selector((selector)), keyEquivalent: key)
        }
        editMenu.addItem(.separator())
        for (title, selector, key) in [
            (L("menu.cut"), "cut:", "x"),
            (L("menu.copy"), "copy:", "c"),
            (L("menu.paste"), "paste:", "v"),
            (L("menu.selectall"), "selectAll:", "a"),
        ] {
            editMenu.addItem(withTitle: title, action: Selector((selector)), keyEquivalent: key)
        }
        editItem.submenu = editMenu

        let windowItem = NSMenuItem()
        main.addItem(windowItem)
        let windowMenu = NSMenu(title: "Window")
        windowMenu.addItem(withTitle: L("popup.collapse"),
                           action: #selector(NSWindow.performMiniaturize(_:)),
                           keyEquivalent: "m")
        windowMenu.addItem(withTitle: L("common.close"),
                           action: #selector(NSWindow.performClose(_:)),
                           keyEquivalent: "w")
        windowItem.submenu = windowMenu
        NSApp.windowsMenu = windowMenu

        NSApp.mainMenu = main
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        settings.show()
        return true
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    func applicationDockMenu(_ sender: NSApplication) -> NSMenu? {
        let menu = NSMenu()
        let settingsItem = NSMenuItem(title: L("menu.settings"), action: #selector(openSettings), keyEquivalent: "")
        settingsItem.target = self
        menu.addItem(settingsItem)
        let wordbookItem = NSMenuItem(title: L("menu.wordbook"), action: #selector(openWordbook), keyEquivalent: "")
        wordbookItem.target = self
        menu.addItem(wordbookItem)
        let historyItem = NSMenuItem(title: L("menu.history"), action: #selector(openHistory), keyEquivalent: "")
        historyItem.target = self
        menu.addItem(historyItem)
        menu.addItem(.separator())
        let pauseItem = NSMenuItem(title: L("menu.pause"), action: #selector(togglePause), keyEquivalent: "")
        pauseItem.target = self
        pauseItem.state = Store.shared.config.autoPauseFullscreen ? .on : .off
        menu.addItem(pauseItem)
        menu.addItem(.separator())
        let quitItem = NSMenuItem(title: L("common.quit"), action: #selector(quit), keyEquivalent: "")
        quitItem.target = self
        menu.addItem(quitItem)
        return menu
    }

    @objc private func openHistory() { history.show() }

    @objc private func clearData() {
        let alert = NSAlert()
        alert.messageText = L("menu.uninstall")
        alert.informativeText = L10n.shared.language == "zh-CN"
            ? "将删除单词本、历史记录、配置与缓存，然后退出。应用本体不会自动删除，请把 沃得易.app 拖到废纸篓。"
            : "This deletes the wordbook, history, settings and caches, then quits. The app itself is not removed; drag it to the Trash."
        alert.addButton(withTitle: L("menu.uninstall"))
        alert.addButton(withTitle: L("common.cancel"))
        if alert.runModal() == .alertFirstButtonReturn {
            try? FileManager.default.removeItem(at: Store.shared.dataDir)
            NSApp.terminate(nil)
        }
    }

    @objc private func revealLog() {
        NSWorkspace.shared.activateFileViewerSelecting([Store.shared.logURL])
    }

    @objc private func revealDataFolder() {
        NSWorkspace.shared.open(Store.shared.dataDir)
    }

    private func showOnboarding() {
        let alert = NSAlert()
        alert.messageText = L("onboard.title")
        alert.informativeText = L("onboard.body")
        alert.addButton(withTitle: L("onboard.open"))
        alert.addButton(withTitle: L("common.cancel"))
        Store.shared.updateConfig { $0.firstRunDone = true }
        if alert.runModal() == .alertFirstButtonReturn {
            monitor?.requestPermissionPrompt()
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
        }
        settings.show()
    }

}



final class ExtrasBox {
    let lock = NSLock()
    var sentence: String?
    var groups: [DictionaryGroup] = []
    var senses: [Sense] = []
    var gloss: String?

    func snapshot() -> (String?, [DictionaryGroup], [Sense], String?) {
        lock.lock()
        defer { lock.unlock() }
        return (sentence, groups, senses, gloss)
    }
}
