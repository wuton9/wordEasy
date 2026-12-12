import Cocoa

// MARK: - Wordbook

final class WordbookWindowController: NSObject, NSTableViewDataSource, NSTableViewDelegate {
    var onOpenSettings: (() -> Void)?

    private var window: NSWindow?
    private var table: NSTableView?
    private var searchField: NSSearchField?
    private var sortPopup: NSPopUpButton?
    private var emptyLabel: NSTextField?
    private var rows: [WordEntry] = []
    private var query = ""
    private var sortMode = "time_desc"
    private var card: WordCardController?

    var isVisible: Bool { window?.isVisible ?? false }
    var windowForSnapshot: NSWindow? { window }

    func show() {
        if window == nil { build() }
        reload()
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func reload() {
        rows = Store.shared.wordbook.filter { entry in
            guard !query.isEmpty else { return true }
            return entry.text.localizedCaseInsensitiveContains(query)
                || entry.translation.localizedCaseInsensitiveContains(query)
                || entry.lang.localizedCaseInsensitiveContains(query)
        }
        switch sortMode {
        case "time_asc": rows.sort { $0.time < $1.time }
        case "lang": rows.sort { $0.lang == $1.lang ? $0.text < $1.text : $0.lang < $1.lang }
        case "az": rows.sort { $0.text.localizedStandardCompare($1.text) == .orderedAscending }
        case "za": rows.sort { $0.text.localizedStandardCompare($1.text) == .orderedDescending }
        default: rows.sort { $0.time > $1.time }
        }
        table?.reloadData()
        emptyLabel?.isHidden = !rows.isEmpty
    }

    private func build() {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 760, height: 520),
                              styleMask: [.titled, .closable, .resizable, .miniaturizable],
                              backing: .buffered, defer: false)
        window.title = L("wb.title")
        window.isReleasedWhenClosed = false
        window.center()
        self.window = window

        let root = NSStackView()
        root.orientation = .vertical
        root.alignment = .leading
        root.spacing = 10
        root.edgeInsets = NSEdgeInsets(top: 16, left: 18, bottom: 16, right: 18)
        root.translatesAutoresizingMaskIntoConstraints = false

        // toolbar
        let search = NSSearchField()
        search.placeholderString = L("wb.search")
        search.font = Theme.font(12)
        search.target = self
        search.action = #selector(searchChanged(_:))
        search.translatesAutoresizingMaskIntoConstraints = false
        search.widthAnchor.constraint(equalToConstant: 300).isActive = true
        searchField = search

        let sort = NSPopUpButton(frame: .zero, pullsDown: false)
        sort.controlSize = .small
        sort.font = Theme.font(12)
        let modes: [(String, String)] = [
            ("time_desc", L("wb.time_desc")), ("time_asc", L("wb.time_asc")),
            ("lang", L("wb.lang")), ("az", L("wb.az")), ("za", L("wb.za")),
        ]
        for mode in modes {
            sort.addItem(withTitle: mode.1)
            sort.lastItem?.representedObject = mode.0
        }
        sort.target = self
        sort.action = #selector(sortChanged(_:))
        sort.translatesAutoresizingMaskIntoConstraints = false
        sort.widthAnchor.constraint(equalToConstant: 200).isActive = true
        sortPopup = sort

        let sortLabel = NSTextField(labelWithString: L("wb.sort"))
        sortLabel.font = Theme.font(12)
        sortLabel.textColor = .secondaryLabelColor

        let toolbar = NSStackView(views: [search, NSView(), sortLabel, sort])
        toolbar.orientation = .horizontal
        toolbar.alignment = .centerY
        toolbar.spacing = 8
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        toolbar.widthAnchor.constraint(equalToConstant: 724).isActive = true
        root.addArrangedSubview(toolbar)

        // table
        let scroll = NSScrollView()
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.borderType = .bezelBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false

        let table = NSTableView()
        table.usesAlternatingRowBackgroundColors = false
        table.rowHeight = 26
        table.allowsMultipleSelection = false
        table.dataSource = self
        table.delegate = self
        table.target = self
        table.doubleAction = #selector(openSelectedCard)
        table.columnAutoresizingStyle = .uniformColumnAutoresizingStyle

        let columns: [(String, String, CGFloat)] = [
            ("text", L("wb.col_text"), 220),
            ("trans", L("wb.col_trans"), 300),
            ("lang", L("wb.col_lang"), 90),
            ("time", L("wb.col_time"), 150),
        ]
        for column in columns {
            let tableColumn = NSTableColumn(identifier: NSUserInterfaceItemIdentifier(column.0))
            tableColumn.title = column.1
            tableColumn.width = column.2
            tableColumn.minWidth = 60
            table.addTableColumn(tableColumn)
        }
        table.headerView = NSTableHeaderView()
        scroll.documentView = table
        table.frame = scroll.bounds
        self.table = table

        let tableContainer = NSView()
        tableContainer.translatesAutoresizingMaskIntoConstraints = false
        tableContainer.addSubview(scroll)
        NSLayoutConstraint.activate([
            scroll.leadingAnchor.constraint(equalTo: tableContainer.leadingAnchor),
            scroll.trailingAnchor.constraint(equalTo: tableContainer.trailingAnchor),
            scroll.topAnchor.constraint(equalTo: tableContainer.topAnchor),
            scroll.bottomAnchor.constraint(equalTo: tableContainer.bottomAnchor),
            tableContainer.widthAnchor.constraint(equalToConstant: 724),
            tableContainer.heightAnchor.constraint(greaterThanOrEqualToConstant: 320),
        ])

        let empty = NSTextField(labelWithString: L("wb.empty"))
        empty.font = Theme.font(12)
        empty.textColor = .tertiaryLabelColor
        empty.isHidden = true
        tableContainer.addSubview(empty)
        empty.translatesAutoresizingMaskIntoConstraints = false
        NSLayoutConstraint.activate([
            empty.centerXAnchor.constraint(equalTo: tableContainer.centerXAnchor),
            empty.centerYAnchor.constraint(equalTo: tableContainer.centerYAnchor),
        ])
        emptyLabel = empty
        root.addArrangedSubview(tableContainer)

        // footer
        let speak = Theme.button(L("wb.speak"), symbol: "speaker.wave.2", target: self, action: #selector(speakSelected))
        let edit = Theme.button(L("wb.edit"), symbol: "pencil", target: self, action: #selector(openSelectedCard))
        let delete = Theme.button(L("wb.delete"), symbol: "trash", target: self, action: #selector(deleteSelected))
        let exportButton = Theme.button(L("wb.export"), symbol: "square.and.arrow.up", target: self, action: #selector(exportTapped))
        let settings = Theme.button(L("settings.title"), symbol: "gearshape", target: self, action: #selector(settingsTapped))
        let close = Theme.button(L("common.close"), target: self, action: #selector(closeTapped))
        let footer = NSStackView(views: [speak, edit, delete, exportButton, settings, NSView(), close])
        footer.orientation = .horizontal
        footer.spacing = 8
        footer.translatesAutoresizingMaskIntoConstraints = false
        footer.widthAnchor.constraint(equalToConstant: 724).isActive = true
        root.addArrangedSubview(footer)

        let container = NSView()
        container.addSubview(root)
        NSLayoutConstraint.activate([
            root.leadingAnchor.constraint(equalTo: container.leadingAnchor),
            root.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            root.topAnchor.constraint(equalTo: container.topAnchor),
            root.bottomAnchor.constraint(equalTo: container.bottomAnchor),
        ])
        window.contentView = container
    }

    func refreshLanguage() {
        let visible = window?.isVisible ?? false
        window?.close()
        window = nil
        table = nil
        if visible { show() }
    }

    // MARK: table

    func numberOfRows(in tableView: NSTableView) -> Int { rows.count }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        guard let tableColumn, row < rows.count else { return nil }
        let identifier = tableColumn.identifier
        let entry = rows[row]
        let cell: NSTableCellView
        if let reused = tableView.makeView(withIdentifier: identifier, owner: self) as? NSTableCellView {
            cell = reused
        } else {
            cell = NSTableCellView()
            cell.identifier = identifier
            let field = NSTextField(labelWithString: "")
            field.font = Theme.font(12)
            field.lineBreakMode = .byTruncatingTail
            field.translatesAutoresizingMaskIntoConstraints = false
            cell.addSubview(field)
            cell.textField = field
            NSLayoutConstraint.activate([
                field.leadingAnchor.constraint(equalTo: cell.leadingAnchor, constant: 6),
                field.trailingAnchor.constraint(equalTo: cell.trailingAnchor, constant: -6),
                field.centerYAnchor.constraint(equalTo: cell.centerYAnchor),
            ])
        }
        switch identifier.rawValue {
        case "text": cell.textField?.stringValue = entry.text
        case "trans": cell.textField?.stringValue = entry.translation
        case "lang": cell.textField?.stringValue = LanguageCatalog.displayName(for: entry.lang)
        default: cell.textField?.stringValue = entry.time
        }
        return cell
    }

    private var selectedEntry: WordEntry? {
        guard let table, table.selectedRow >= 0, table.selectedRow < rows.count else { return nil }
        return rows[table.selectedRow]
    }

    // MARK: actions

    @objc private func searchChanged(_ sender: NSSearchField) {
        query = sender.stringValue
        reload()
    }

    @objc private func sortChanged(_ sender: NSPopUpButton) {
        sortMode = (sender.selectedItem?.representedObject as? String) ?? "time_desc"
        reload()
    }

    @objc private func openSelectedCard() {
        guard let entry = selectedEntry else { return }
        let controller = WordCardController(entry: entry, isNew: false)
        controller.onSave = { [weak self] updated in
            Store.shared.update(entry, with: updated)
            self?.reload()
        }
        controller.onDelete = { [weak self] in
            Store.shared.remove(entry)
            self?.reload()
        }
        card = controller
        controller.show(relativeTo: window)
    }

    @objc private func speakSelected() {
        guard let entry = selectedEntry else { return }
        Speech.shared.speak(entry.text, language: entry.lang)
    }

    @objc private func deleteSelected() {
        guard let entry = selectedEntry else { return }
        let alert = NSAlert()
        alert.messageText = L("wb.delete")
        alert.informativeText = String(format: L("wb.delete_confirm"), entry.text)
        alert.addButton(withTitle: L("wb.delete"))
        alert.addButton(withTitle: L("common.cancel"))
        if alert.runModal() == .alertFirstButtonReturn {
            Store.shared.remove(entry)
            reload()
        }
    }

    @objc private func exportTapped(_ sender: NSButton) {
        let menu = NSMenu()
        for (title, format, tag) in [("CSV", ExportFormat.csv, 0), ("Anki APKG", .apkg, 1), ("PDF", .pdf, 2)] {
            let item = NSMenuItem(title: title, action: #selector(exportSelected(_:)), keyEquivalent: "")
            item.target = self
            item.tag = 100 + tag
            menu.addItem(item)
        }
        menu.popUp(positioning: nil, at: NSPoint(x: 0, y: sender.bounds.height + 4), in: sender)
    }

    @objc private func exportSelected(_ item: NSMenuItem) {
        let format: ExportFormat = item.tag == 101 ? .apkg : (item.tag == 102 ? .pdf : .csv)
        let panel = NSSavePanel()
        panel.canCreateDirectories = true
        switch format {
        case .csv:
            panel.nameFieldStringValue = "沃得易-单词本.csv"
        case .apkg:
            panel.nameFieldStringValue = "沃得易-单词本.apkg"
        case .pdf:
            panel.nameFieldStringValue = "沃得易-单词本.pdf"
        }
        panel.begin { response in
            guard response == .OK, let url = panel.url else { return }
            do {
                let entries = Store.shared.wordbook
                switch format {
                case .csv:
                    try Exporter.csvData(entries).write(to: url)
                case .apkg:
                    try Exporter.writeAPKG(entries, to: url)
                case .pdf:
                    try Exporter.writePDF(entries, to: url)
                }
            } catch {
                let alert = NSAlert()
                alert.messageText = L("wb.export_failed")
                alert.informativeText = error.localizedDescription
                alert.runModal()
            }
        }
    }

    @objc private func settingsTapped() { onOpenSettings?() }
    @objc private func closeTapped() { window?.close() }
}

// MARK: - Word card

final class WordCardController: NSObject {
    var onSave: ((WordEntry) -> Void)?
    var onDelete: (() -> Void)?

    private let entry: WordEntry
    private let isNew: Bool
    private var window: NSWindow?
    private var textField: NSTextField?
    private var ipaField: NSTextField?
    private var translationField: NSTextField?
    private var languagePopup: NSPopUpButton?

    init(entry: WordEntry, isNew: Bool) {
        self.entry = entry
        self.isNew = isNew
    }

    func show(relativeTo parent: NSWindow?) {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 460, height: 360),
                              styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = L("wb.card")
        window.isReleasedWhenClosed = false
        self.window = window

        let root = NSStackView()
        root.orientation = .vertical
        root.alignment = .leading
        root.spacing = 12
        root.edgeInsets = NSEdgeInsets(top: 20, left: 22, bottom: 20, right: 22)
        root.translatesAutoresizingMaskIntoConstraints = false

        let text = NSTextField(string: entry.text)
        text.font = Theme.font(20, .semibold)
        text.translatesAutoresizingMaskIntoConstraints = false
        text.widthAnchor.constraint(equalToConstant: 416).isActive = true
        textField = text
        root.addArrangedSubview(text)

        let ipa = NSTextField(string: entry.ipa)
        ipa.font = NSFontManager.shared.convert(Theme.font(12), toHaveTrait: .italicFontMask)
        ipa.placeholderString = "IPA"
        ipa.textColor = .secondaryLabelColor
        ipa.translatesAutoresizingMaskIntoConstraints = false
        ipa.widthAnchor.constraint(equalToConstant: 416).isActive = true
        ipaField = ipa
        root.addArrangedSubview(ipa)

        let translation = NSTextField(wrappingLabelWithString: entry.translation)
        translation.font = Theme.font(17)
        translation.maximumNumberOfLines = 0
        translation.preferredMaxLayoutWidth = 416
        translationField = translation
        root.addArrangedSubview(translation)

        root.addArrangedSubview(Theme.separator())

        let translateTo = NSTextField(labelWithString: L("wb.translate_to"))
        translateTo.font = Theme.font(12)
        translateTo.textColor = .secondaryLabelColor

        let popup = NSPopUpButton(frame: .zero, pullsDown: false)
        popup.controlSize = .small
        popup.font = Theme.font(12)
        for language in LanguageCatalog.all {
            popup.addItem(withTitle: language.displayName)
            popup.lastItem?.representedObject = language.code
        }
        let current = LanguageCatalog.normalize(entry.lang.isEmpty ? Store.shared.config.targetLang : Store.shared.config.targetLang)
        if let index = LanguageCatalog.all.firstIndex(where: { $0.code == current }) {
            popup.selectItem(at: index)
        }
        popup.widthAnchor.constraint(equalToConstant: 200).isActive = true
        languagePopup = popup

        let retranslate = Theme.button(L("settings.target"), symbol: "arrow.triangle.2.circlepath", target: self, action: #selector(retranslate))
        let row = NSStackView(views: [translateTo, popup, retranslate, NSView()])
        row.orientation = .horizontal
        row.alignment = .centerY
        row.spacing = 8
        row.translatesAutoresizingMaskIntoConstraints = false
        row.widthAnchor.constraint(equalToConstant: 416).isActive = true
        root.addArrangedSubview(row)

        let speak = Theme.button(L("wb.speak"), symbol: "speaker.wave.2", target: self, action: #selector(speak))
        let remove = Theme.button(L("wb.remove"), symbol: "star.slash", target: self, action: #selector(remove))
        let save = Theme.button(L("wb.save"), symbol: "checkmark", target: self, action: #selector(save))
        let close = Theme.button(L("common.close"), target: self, action: #selector(close))
        let footer = NSStackView(views: [speak, remove, NSView(), close, save])
        footer.orientation = .horizontal
        footer.spacing = 8
        footer.translatesAutoresizingMaskIntoConstraints = false
        footer.widthAnchor.constraint(equalToConstant: 416).isActive = true
        root.addArrangedSubview(footer)

        let container = NSView()
        container.addSubview(root)
        NSLayoutConstraint.activate([
            root.leadingAnchor.constraint(equalTo: container.leadingAnchor),
            root.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            root.topAnchor.constraint(equalTo: container.topAnchor),
            root.bottomAnchor.constraint(equalTo: container.bottomAnchor),
        ])
        window.contentView = container
        container.layoutSubtreeIfNeeded()
        window.setContentSize(NSSize(width: 460, height: root.fittingSize.height))
        window.center()
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    private func edited() -> WordEntry? {
        guard let window else { return nil }
        let text = (textField?.stringValue ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return nil }
        let code = (languagePopup?.selectedItem?.representedObject as? String) ?? Store.shared.config.targetLang
        var updated = entry
        updated.text = text
        updated.ipa = ipaField?.stringValue ?? ""
        updated.translation = translationField?.stringValue ?? ""
        updated.lang = LanguageCatalog.normalize(code)
        return updated
    }

    @objc private func speak() {
        guard let edited = edited() else { return }
        Speech.shared.speak(edited.text, language: edited.lang)
    }

    @objc private func retranslate() {
        guard let edited = edited(), let window else { return }
        let code = (languagePopup?.selectedItem?.representedObject as? String) ?? Store.shared.config.targetLang
        translationField?.stringValue = L("popup.translating")
        TranslationService.shared.translate(text: edited.text, target: code, preferred: Store.shared.config.translationSource) { [weak self] result in
            DispatchQueue.main.async {
            guard let self else { return }
            switch result {
            case .success(let translation):
                self.translationField?.stringValue = translation.translation
                if let ipa = translation.ipa { self.ipaField?.stringValue = ipa }
                window.makeKeyAndOrderFront(nil)
            case .failure(let error):
                self.translationField?.stringValue = "\(L("popup.error")): \(error.localizedDescription)"
            }
            }
        }
    }

    @objc private func save() {
        guard let edited = edited() else { return }
        onSave?(edited)
        window?.close()
    }

    @objc private func remove() {
        onDelete?()
        window?.close()
    }

    @objc private func close() {
        window?.close()
    }
}
