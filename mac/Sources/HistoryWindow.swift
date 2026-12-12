import Cocoa

final class HistoryWindowController: NSObject, NSTableViewDataSource, NSTableViewDelegate {
    private var window: NSWindow?
    private var table: NSTableView?
    private var searchField: NSSearchField?
    private var emptyLabel: NSTextField?
    private var rows: [HistoryEntry] = []
    private var query = ""

    var isVisible: Bool { window?.isVisible ?? false }
    var windowForSnapshot: NSWindow? { window }

    func show() {
        if window == nil { build() }
        reload()
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func refreshLanguage() {
        let visible = window?.isVisible ?? false
        window?.close()
        window = nil
        table = nil
        if visible { show() }
    }

    private func reload() {
        rows = Store.shared.history.filter { entry in
            guard !query.isEmpty else { return true }
            return entry.text.localizedCaseInsensitiveContains(query)
                || entry.meanings.joined(separator: " ").localizedCaseInsensitiveContains(query)
                || entry.lang.localizedCaseInsensitiveContains(query)
        }
        rows.sort { $0.lastTime > $1.lastTime }
        table?.reloadData()
        emptyLabel?.isHidden = !rows.isEmpty
        window?.title = "\(L("history.title")) (\(rows.count))"
    }

    private func build() {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 720, height: 460),
                              styleMask: [.titled, .closable, .resizable, .miniaturizable],
                              backing: .buffered, defer: false)
        window.title = L("history.title")
        window.isReleasedWhenClosed = false
        window.center()
        self.window = window

        let root = NSStackView()
        root.orientation = .vertical
        root.alignment = .leading
        root.spacing = 10
        root.edgeInsets = NSEdgeInsets(top: 16, left: 18, bottom: 16, right: 18)
        root.translatesAutoresizingMaskIntoConstraints = false

        let search = NSSearchField()
        search.placeholderString = L("history.search")
        search.font = Theme.font(12)
        search.target = self
        search.action = #selector(searchChanged(_:))
        search.translatesAutoresizingMaskIntoConstraints = false
        search.widthAnchor.constraint(equalToConstant: 300).isActive = true
        searchField = search

        let toolbar = NSStackView(views: [search, NSView()])
        toolbar.orientation = .horizontal
        toolbar.spacing = 8
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        toolbar.widthAnchor.constraint(equalToConstant: 684).isActive = true
        root.addArrangedSubview(toolbar)

        let scroll = NSScrollView()
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.borderType = .bezelBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false

        let table = NSTableView()
        table.rowHeight = 26
        table.usesAlternatingRowBackgroundColors = false
        table.dataSource = self
        table.delegate = self
        table.target = self
        table.doubleAction = #selector(copySelected)
        table.columnAutoresizingStyle = .uniformColumnAutoresizingStyle
        for column in [("text", L("wb.col_text"), 180.0),
                       ("meanings", L("wb.col_trans"), 300.0),
                       ("count", L("history.count"), 60.0),
                       ("lastTime", L("history.last"), 150.0)] {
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

        let container = NSView()
        container.translatesAutoresizingMaskIntoConstraints = false
        container.addSubview(scroll)
        NSLayoutConstraint.activate([
            scroll.leadingAnchor.constraint(equalTo: container.leadingAnchor),
            scroll.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            scroll.topAnchor.constraint(equalTo: container.topAnchor),
            scroll.bottomAnchor.constraint(equalTo: container.bottomAnchor),
            container.widthAnchor.constraint(equalToConstant: 684),
            container.heightAnchor.constraint(greaterThanOrEqualToConstant: 300),
        ])

        let empty = NSTextField(labelWithString: L("history.empty"))
        empty.font = Theme.font(12)
        empty.textColor = .tertiaryLabelColor
        empty.isHidden = true
        container.addSubview(empty)
        empty.translatesAutoresizingMaskIntoConstraints = false
        NSLayoutConstraint.activate([
            empty.centerXAnchor.constraint(equalTo: container.centerXAnchor),
            empty.centerYAnchor.constraint(equalTo: container.centerYAnchor),
        ])
        emptyLabel = empty
        root.addArrangedSubview(container)

        let copy = Theme.button(L("history.copy"), symbol: "doc.on.doc", target: self, action: #selector(copySelected))
        let favorite = Theme.button(L("popup.fav"), symbol: "star", target: self, action: #selector(favoriteSelected))
        let clear = Theme.button(L("history.clear"), symbol: "trash", target: self, action: #selector(clearHistory))
        let close = Theme.button(L("common.close"), target: self, action: #selector(closeTapped))
        let footer = NSStackView(views: [copy, favorite, clear, NSView(), close])
        footer.orientation = .horizontal
        footer.spacing = 8
        footer.translatesAutoresizingMaskIntoConstraints = false
        footer.widthAnchor.constraint(equalToConstant: 684).isActive = true
        root.addArrangedSubview(footer)

        let wrapper = NSView()
        wrapper.addSubview(root)
        NSLayoutConstraint.activate([
            root.leadingAnchor.constraint(equalTo: wrapper.leadingAnchor),
            root.trailingAnchor.constraint(equalTo: wrapper.trailingAnchor),
            root.topAnchor.constraint(equalTo: wrapper.topAnchor),
            root.bottomAnchor.constraint(equalTo: wrapper.bottomAnchor),
        ])
        window.contentView = wrapper
    }

    func numberOfRows(in tableView: NSTableView) -> Int { rows.count }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        guard let tableColumn, row < rows.count else { return nil }
        let entry = rows[row]
        let identifier = tableColumn.identifier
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
        case "meanings": cell.textField?.stringValue = entry.meanings.joined(separator: " / ")
        case "count": cell.textField?.stringValue = "\(entry.count)"
        default: cell.textField?.stringValue = entry.lastTime
        }
        return cell
    }

    private var selectedEntry: HistoryEntry? {
        guard let table, table.selectedRow >= 0, table.selectedRow < rows.count else { return nil }
        return rows[table.selectedRow]
    }

    @objc private func searchChanged(_ sender: NSSearchField) {
        query = sender.stringValue
        reload()
    }

    @objc private func copySelected() {
        guard let entry = selectedEntry else { return }
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(entry.meanings.joined(separator: " / "), forType: .string)
    }

    @objc private func favoriteSelected() {
        guard let entry = selectedEntry else { return }
        _ = Store.shared.toggleFavorite(text: entry.text, ipa: "",
                                        translation: entry.meanings.first ?? "",
                                        lang: entry.lang)
    }

    @objc private func clearHistory() {
        let alert = NSAlert()
        alert.messageText = L("history.clear")
        alert.informativeText = L("history.clear_confirm")
        alert.addButton(withTitle: L("history.clear"))
        alert.addButton(withTitle: L("common.cancel"))
        if alert.runModal() == .alertFirstButtonReturn {
            Store.shared.clearHistory()
            reload()
        }
    }

    @objc private func closeTapped() { window?.close() }
}
