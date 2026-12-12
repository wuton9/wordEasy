import Cocoa

// MARK: - Popup model

enum PopupMode: String, CaseIterable {
    case bubble, card, fixed

    var title: String {
        switch self {
        case .bubble: return L("mode.bubble")
        case .card: return L("mode.card")
        case .fixed: return L("mode.fixed")
        }
    }
}

enum PopupCorner: String, CaseIterable {
    case topLeft, topRight, bottomLeft, bottomRight

    var title: String {
        switch self {
        case .topLeft: return L("corner.tl")
        case .topRight: return L("corner.tr")
        case .bottomLeft: return L("corner.bl")
        case .bottomRight: return L("corner.br")
        }
    }

    var isLeft: Bool { self == .topLeft || self == .bottomLeft }
    var isTop: Bool { self == .topLeft || self == .topRight }
}

enum TailEdge {
    case none, top, bottom
}

// MARK: - Window

final class PopupWindow: NSPanel {
    var onClose: (() -> Void)?

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 {
            close()
        } else {
            super.keyDown(with: event)
        }
    }

    override func close() {
        super.close()
        onClose?()
    }
}

// MARK: - Background (rounded card / comic bubble)

final class PopupBackgroundView: NSView {
    var mode: PopupMode = .card { didSet { needsDisplay = true } }
    var bubbleAlpha: CGFloat = 0.7 { didSet { needsDisplay = true } }
    var tailEdge: TailEdge = .none { didSet { needsDisplay = true } }
    var tailX: CGFloat = 60 { didSet { needsDisplay = true } }
    let tailLength: CGFloat = 13
    let cornerRadius: CGFloat = 15

    override var isFlipped: Bool { true }

    private var cardRect: NSRect {
        var rect = bounds.insetBy(dx: 0.5, dy: 0.5)
        switch tailEdge {
        case .top:
            rect.origin.y += tailLength
            rect.size.height -= tailLength
        case .bottom:
            rect.size.height -= tailLength
        case .none:
            break
        }
        return rect
    }

    override func draw(_ dirtyRect: NSRect) {
        let path = NSBezierPath(roundedRect: cardRect,
                                xRadius: cornerRadius, yRadius: cornerRadius)
        if tailEdge != .none {
            let tail = NSBezierPath()
            let x = min(max(tailX, cardRect.minX + 26), cardRect.maxX - 26)
            if tailEdge == .bottom {
                let base = cardRect.maxY
                tail.move(to: NSPoint(x: x - 11, y: base - 1))
                tail.line(to: NSPoint(x: x + 11, y: base - 1))
                tail.line(to: NSPoint(x: x, y: base + tailLength))
            } else {
                let base = cardRect.minY
                tail.move(to: NSPoint(x: x - 11, y: base + 1))
                tail.line(to: NSPoint(x: x + 11, y: base + 1))
                tail.line(to: NSPoint(x: x, y: base - tailLength))
            }
            tail.close()
            path.append(tail)
        }

        let alpha: CGFloat
        switch mode {
        case .bubble: alpha = bubbleAlpha
        case .card: alpha = 0.97
        case .fixed: alpha = 0.97
        }
        let tint = ProcessInfo.processInfo.environment["WODEYI_TINT_BG"] != nil
        let fillColor = tint ? NSColor.systemBlue.withAlphaComponent(0.35) : NSColor.windowBackgroundColor.withAlphaComponent(alpha)
        fillColor.setFill()
        path.fill()

        if mode != .bubble {
            NSColor.separatorColor.withAlphaComponent(0.55).setStroke()
            path.lineWidth = 1
            path.stroke()
        }
    }
}

// MARK: - Resize grip

final class ResizeGrip: NSView {
    var onResize: ((NSSize) -> Void)?

    private var startFrame: NSRect = .zero
    private var startPoint: NSPoint = .zero

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: .crosshair)
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.tertiaryLabelColor.setStroke()
        for offset in stride(from: 4.0, through: 10.0, by: 3.0) {
            let path = NSBezierPath()
            path.move(to: NSPoint(x: bounds.width - offset, y: bounds.height - 1))
            path.line(to: NSPoint(x: bounds.width - 1, y: bounds.height - offset))
            path.lineWidth = 1
            path.stroke()
        }
    }

    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

// MARK: - Popup controller

final class PopupController: NSObject {
    var onOpenWordbook: (() -> Void)?
    var onOpenSettings: (() -> Void)?
    var onSourceLanguageChanged: ((String) -> Void)?

    private var window: PopupWindow?
    private var background: PopupBackgroundView!
    private var headerLabel: NSTextField!
    private var collapseButton: NSButton!
    private var closeButton: NSButton!
    private var languageButton: NSButton!
    private var scrollView: NSScrollView!
    private var documentView: FlippedView!
    private var originalLabel: NSTextField!
    private var translationLabel: NSTextField!
    private var divider: NSView!
    private var extrasDivider: NSView!
    private var contextLabel: DragTextView!
    private var sensesLabel: DragTextView!
    private var footer: NSStackView!
    private var grip: ResizeGrip!
    private var collapsedButton: NSButton!
    private var collapsedClose: NSButton!

    private var result: TranslationResult?
    private var anchor: NSPoint = .zero
    private var mode: PopupMode = .card
    private var tailEdge: TailEdge = .none
    private var collapsed = false
    private var userResized = false
    private var showsOriginal = false
    private var contextText: NSAttributedString?
    private var sensesText: NSAttributedString?
    private var selectionTextHeight: CGFloat?
    private var handles: [ResizeHandle] = []
    private var cursorMonitor: Any?
    private var localCursorMonitor: Any?
    private var showingResizeCursor = false
    private var userMoved = false

    private let padding: CGFloat = 18
    private let headerHeight: CGFloat = 20
    private let footerHeight: CGFloat = 26
    private let defaultWidth: CGFloat = 430
    private let minWidth: CGFloat = 320
    private let tailLength: CGFloat = 13

    var isOpen: Bool { window?.isVisible ?? false }
    var windowForSnapshot: NSWindow? { window }

    // MARK: lifecycle

    func presentLoading(at point: NSPoint? = nil) {
        dispatchPrecondition(condition: .onQueue(.main))
        if let point { anchor = point }
        ensureWindow()
        // A fresh manual lookup always re-anchors; manual dragging only holds
        // for the current popup session.
        userMoved = false
        guard let window else { return }

        if collapsed { restore() }
        showExpandedChrome()

        mode = PopupMode(rawValue: Store.shared.config.displayMode) ?? .card
        background.mode = mode
        background.bubbleAlpha = CGFloat(1 - Store.shared.config.bubbleTransparency)

        result = nil
        showsOriginal = false
        contextText = nil
        sensesText = nil
        headerLabel.stringValue = L("popup.translating")
        originalLabel.stringValue = ""
        originalLabel.isHidden = true
        translationLabel.attributedStringValue = Self.translationText(L("popup.translating"),
                                                                     color: .secondaryLabelColor,
                                                                     size: 15)
        autoSize()
        placeWindow()
        layoutContents()

        window.orderFrontRegardless()
        startCursorTracking()
    }

    func show(result: TranslationResult) {
        dispatchPrecondition(condition: .onQueue(.main))
        guard let window else { return }
        Store.shared.log("popup show: '\(result.translation.prefix(20))'")

        if collapsed { restore() }
        showExpandedChrome()
        self.result = result
        mode = PopupMode(rawValue: Store.shared.config.displayMode) ?? .card
        background.mode = mode
        background.bubbleAlpha = CGFloat(1 - Store.shared.config.bubbleTransparency)

        updateHeader()
        originalLabel.attributedStringValue = Self.originalText(result)
        originalLabel.isHidden = false
        showsOriginal = true
        let fontSize = translationFontSize(for: result.translation)
        translationLabel.attributedStringValue = Self.translationText(result.translation,
                                                                     color: .labelColor,
                                                                     size: fontSize)
        contextText = buildContextText(result)
        sensesText = buildSensesText(result)
        updateFavoriteButton()

        autoSize()
        placeWindow()
        layoutContents()
        window.orderFrontRegardless()
        startCursorTracking()
    }

    func showError(_ message: String, original: String?) {
        dispatchPrecondition(condition: .onQueue(.main))
        ensureWindow()
        guard let window else { return }

        if collapsed { restore() }
        showExpandedChrome()
        result = nil
        contextText = nil
        sensesText = nil
        if let original, !original.isEmpty {
            headerLabel.stringValue = L("popup.error")
            originalLabel.stringValue = original
            originalLabel.isHidden = false
            showsOriginal = true
        } else {
            headerLabel.stringValue = L("popup.empty")
            originalLabel.stringValue = ""
            originalLabel.isHidden = true
            showsOriginal = false
        }
        translationLabel.attributedStringValue = Self.translationText(message,
                                                                     color: .systemRed, size: 15)
        autoSize()
        placeWindow()
        layoutContents()
        window.orderFrontRegardless()
        startCursorTracking()
    }

    func close() {
        window?.close()
    }

    func setAnchor(rect: CGRect?) {
        guard let rect else { return }
        anchor = NSPoint(x: rect.midX, y: rect.minY - 4)
        selectionTextHeight = rect.height
        guard isOpen, !userResized else { return }
        placeWindow()
        layoutContents()
    }

    // MARK: window construction

    private func ensureWindow() {
        if window != nil { return }
        let panel = PopupWindow(contentRect: NSRect(x: 0, y: 0, width: defaultWidth, height: 200),
                                styleMask: [.nonactivatingPanel, .borderless, .fullSizeContentView, .resizable],
                                backing: .buffered, defer: false)
        panel.isFloatingPanel = true
        panel.becomesKeyOnlyIfNeeded = true
        panel.hidesOnDeactivate = false
        panel.worksWhenModal = true
        panel.level = .floating
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.minSize = NSSize(width: 320, height: 120)
        panel.acceptsMouseMovedEvents = true
        panel.isMovableByWindowBackground = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.isReleasedWhenClosed = false
        panel.onClose = { [weak self] in
            guard let self else { return }
            self.window?.orderOut(nil)
            self.result = nil
            self.collapsed = false
            self.userResized = false
            self.userMoved = false
            self.stopCursorTracking()
            Store.shared.log("popup closed")
        }

        let background = PopupBackgroundView(frame: NSRect(x: 0, y: 0, width: defaultWidth, height: 200))
        background.autoresizingMask = [.width, .height]
        panel.contentView = background

        headerLabel = Theme.pill(L("popup.translating"))

        collapseButton = PopupController.iconButton("minus.circle", tooltip: L("popup.collapse"), target: self,
                                                    action: #selector(collapseTapped))
        closeButton = PopupController.iconButton("xmark.circle.fill", tooltip: L("popup.close"), target: self,
                                                 action: #selector(closeTapped))
        languageButton = PopupController.iconButton("globe", tooltip: L("popup.language"), target: self,
                                                    action: #selector(languageTapped))
        languageButton.toolTip = L("popup.language")

        scrollView = NSScrollView(frame: .zero)
        scrollView.drawsBackground = false
        scrollView.borderType = .noBorder
        scrollView.hasVerticalScroller = true
        scrollView.autohidesScrollers = true
        scrollView.horizontalScrollElasticity = .none
        scrollView.scrollerStyle = .overlay
        documentView = FlippedView()
        scrollView.documentView = documentView

        originalLabel = DragTextView()
        originalLabel.isHidden = true

        translationLabel = DragTextView()

        divider = NSView()
        divider.wantsLayer = true
        divider.layer?.backgroundColor = NSColor.separatorColor.withAlphaComponent(0.7).cgColor

        extrasDivider = NSView()
        extrasDivider.wantsLayer = true
        extrasDivider.layer?.backgroundColor = NSColor.separatorColor.withAlphaComponent(0.5).cgColor

        contextLabel = DragTextView()
        contextLabel.isHidden = true
        sensesLabel = DragTextView()
        sensesLabel.isHidden = true

        let speak = PopupController.iconButton("speaker.wave.2.fill", tooltip: L("popup.speak"), target: self,
                                               action: #selector(speakTapped))
        let copy = PopupController.iconButton("doc.on.doc", tooltip: L("popup.copy"), target: self,
                                              action: #selector(copyTapped))
        let favorite = PopupController.iconButton("star", tooltip: L("popup.fav"), target: self,
                                                  action: #selector(favoriteTapped))
        favoriteButton = favorite
        let wordbook = PopupController.iconButton("book", tooltip: L("popup.wordbook"), target: self,
                                                  action: #selector(wordbookTapped))
        let settings = PopupController.iconButton("gearshape", tooltip: L("popup.settings"), target: self,
                                                  action: #selector(settingsTapped))
        footer = NSStackView(views: [languageButton, speak, copy, favorite, wordbook, settings, NSView()])
        footer.orientation = .horizontal
        footer.alignment = .centerY
        footer.spacing = 6

        grip = ResizeGrip(frame: .zero)

        for region in [ResizeHandle.Region.left, .right, .top, .bottom,
                       .topLeft, .topRight, .bottomLeft, .bottomRight] {
            let handle = ResizeHandle()
            handle.region = region
            handle.onResize = { [weak self] in
                self?.userResized = true
                self?.layoutContents()
            }
            background.addSubview(handle)
            handles.append(handle)
        }

        collapsedButton = NSButton(title: L10n.shared.appName, target: self, action: #selector(restoreTapped))
        collapsedButton.isBordered = false
        collapsedButton.font = Theme.font(13, .medium)
        collapsedButton.image = NSImage(systemSymbolName: "character.book.closed.fill",
                                        accessibilityDescription: L10n.shared.appName)
        collapsedButton.imagePosition = .imageLeading
        collapsedButton.isHidden = true

        collapsedClose = PopupController.iconButton("xmark", tooltip: L("popup.close"), target: self,
                                                    action: #selector(closeTapped))
        collapsedClose.isHidden = true

        background.addSubview(headerLabel)
        background.addSubview(scrollView)
        background.addSubview(footer)
        background.addSubview(collapseButton)
        background.addSubview(closeButton)
        background.addSubview(grip)
        background.addSubview(collapsedButton)
        background.addSubview(collapsedClose)

        documentView.addSubview(originalLabel)
        documentView.addSubview(divider)
        documentView.addSubview(translationLabel)
        documentView.addSubview(extrasDivider)
        documentView.addSubview(contextLabel)
        documentView.addSubview(sensesLabel)

        NotificationCenter.default.addObserver(self, selector: #selector(windowWillResize),
                                               name: NSWindow.willStartLiveResizeNotification, object: panel)
        NotificationCenter.default.addObserver(self, selector: #selector(windowDidResize),
                                               name: NSWindow.didResizeNotification, object: panel)
        NotificationCenter.default.addObserver(self, selector: #selector(windowDidMove),
                                               name: NSWindow.didMoveNotification, object: panel)

        self.background = background
        self.window = panel
    }

    private func showExpandedChrome() {
        headerLabel.isHidden = false
        scrollView.isHidden = false
        footer.isHidden = false
        collapseButton.isHidden = false
        closeButton.isHidden = false
        grip.isHidden = false
        collapsedButton.isHidden = true
        collapsedClose.isHidden = true
    }

    // MARK: layout

    private func autoSize() {
        guard let window, !userResized else { return }
        let width = preferredWidth()
        let textWidth = width - padding * 2 - 14
        let height = desiredHeight(textWidth: textWidth)
        let cap = maxContentHeight()
        let newHeight = min(max(120, height), cap)
        if ProcessInfo.processInfo.environment["WODEYI_DEBUG_SIZE"] != nil {
            print("autosize mode=\(mode) preferred=\(width) doc=\(documentHeight(textWidth: textWidth)) desired=\(height) cap=\(cap) new=\(newHeight)")
        }
        var frame = window.frame
        let top = frame.maxY
        frame.size = NSSize(width: width, height: newHeight)
        frame.origin.y = top - newHeight
        window.setFrame(frame, display: true)
    }

    private func preferredWidth() -> CGFloat {
        guard mode == .bubble else { return defaultWidth }
        let translated = translationLabel.attributedStringValue.size().width
        let original = showsOriginal ? originalLabel.attributedStringValue.size().width : 0
        let natural = max(translated, original) + padding * 2 + 30
        let minimum: CGFloat = (contextText != nil || sensesText != nil) ? 340 : 250
        return min(defaultWidth, max(minimum, natural))
    }

    private func translationFontSize(for text: String) -> CGFloat {
        guard mode == .bubble else { return 21 }
        if let height = selectionTextHeight, height > 6, height < 90 {
            return min(max(height * 0.78 + 3, 15), 22)
        }
        return text.count <= 14 ? 18 : 21
    }


    private func maxContentHeight() -> CGFloat {
        let screen = NSScreen.screens.first { $0.frame.contains(anchor) } ?? NSScreen.main
        let visible = screen?.visibleFrame.height ?? 900
        return min(620, visible * 0.72)
    }

    private func desiredHeight(textWidth: CGFloat) -> CGFloat {
        let tail: CGFloat = mode == .bubble ? tailLength : 0
        let doc = documentHeight(textWidth: textWidth)
        return padding * 2 + headerHeight + 10 + doc + 12 + footerHeight + tail
    }

    private func documentHeight(textWidth: CGFloat) -> CGFloat {
        var height: CGFloat = 0
        if showsOriginal {
            height += textHeight(originalLabel, width: textWidth)
            height += 10 + 1 + 10
        }
        height += textHeight(translationLabel, width: textWidth)
        if let contextText {
            height += 10 + 1 + 10
            height += textHeight(contextText, width: textWidth) + 8
        }
        if let sensesText {
            if contextText == nil { height += 10 + 1 + 10 }
            height += textHeight(sensesText, width: textWidth)
        }
        return ceil(height) + 2
    }

    private func textHeight(_ text: NSAttributedString, width: CGFloat) -> CGFloat {
        guard text.length > 0 else { return 0 }
        let probe = DragTextView()
        probe.attributedStringValue = text
        if let cell = probe.cell as? NSTextFieldCell {
            let size = cell.cellSize(forBounds: NSRect(x: 0, y: 0, width: width,
                                                       height: CGFloat.greatestFiniteMagnitude))
            return ceil(size.height) + 3
        }
        let rect = text.boundingRect(with: NSSize(width: width, height: 100000),
                                     options: [.usesLineFragmentOrigin, .usesFontLeading])
        return ceil(rect.height) + 3
    }

    private func textHeight(_ label: NSTextField, width: CGFloat) -> CGFloat {
        guard let cell = label.cell as? NSTextFieldCell else { return 0 }
        let size = cell.cellSize(forBounds: NSRect(x: 0, y: 0,
                                                   width: width,
                                                   height: CGFloat.greatestFiniteMagnitude))
        return ceil(size.height) + 2
    }

    private func layoutContents() {
        guard let window, let background else { return }
        let size = background.bounds.size
        let tailTop = tailEdge == .top ? tailLength : 0
        let tailBottom = tailEdge == .bottom ? tailLength : 0
        let contentTop = padding + tailTop
        let contentBottom = size.height - padding - tailBottom
        let textWidth = size.width - padding * 2 - 14

        headerLabel.frame = NSRect(x: padding, y: contentTop,
                                   width: size.width - padding * 2 - 56, height: headerHeight)
        collapseButton.frame = NSRect(x: size.width - padding - 46, y: contentTop - 2, width: 20, height: 20)
        closeButton.frame = NSRect(x: size.width - padding - 20, y: contentTop - 2, width: 20, height: 20)

        footer.frame = NSRect(x: padding, y: contentBottom - footerHeight,
                              width: size.width - padding * 2, height: footerHeight)

        let scrollTop = contentTop + headerHeight + 10
        let scrollBottom = contentBottom - footerHeight - 12
        let scrollHeight = max(40, scrollBottom - scrollTop)
        scrollView.frame = NSRect(x: padding, y: scrollTop,
                                  width: size.width - padding * 2, height: scrollHeight)

        layoutDocument(textWidth: textWidth, clipHeight: scrollHeight)

        grip.frame = NSRect(x: size.width - 18, y: size.height - tailBottom - 18, width: 14, height: 14)
        layoutHandles(size: size)
        collapsedButton.frame = NSRect(x: 12, y: 10, width: size.width - 56, height: 24)
        collapsedClose.frame = NSRect(x: size.width - 30, y: 11, width: 20, height: 20)
    }

    private func layoutHandles(size: NSSize) {
        let thickness: CGFloat = 11
        let corner: CGFloat = 18
        for handle in handles {
            switch handle.region {
            case .left:
                handle.frame = NSRect(x: 0, y: corner, width: thickness, height: max(0, size.height - 2 * corner))
            case .right:
                handle.frame = NSRect(x: size.width - thickness, y: corner, width: thickness, height: max(0, size.height - 2 * corner))
            case .top:
                handle.frame = NSRect(x: corner, y: 0, width: max(0, size.width - 2 * corner), height: thickness)
            case .bottom:
                handle.frame = NSRect(x: corner, y: size.height - thickness, width: max(0, size.width - 2 * corner), height: thickness)
            case .topLeft:
                handle.frame = NSRect(x: 0, y: 0, width: corner, height: corner)
            case .topRight:
                handle.frame = NSRect(x: size.width - corner, y: 0, width: corner, height: corner)
            case .bottomLeft:
                handle.frame = NSRect(x: 0, y: size.height - corner, width: corner, height: corner)
            case .bottomRight:
                handle.frame = NSRect(x: size.width - corner, y: size.height - corner, width: corner, height: corner)
            }
        }
    }

    private func layoutDocument(textWidth: CGFloat, clipHeight: CGFloat) {
        var y: CGFloat = 0
        if showsOriginal {
            let height = textHeight(originalLabel, width: textWidth)
            originalLabel.frame = NSRect(x: 0, y: y, width: textWidth, height: height)
            y += height + 10
            divider.isHidden = false
            divider.frame = NSRect(x: 0, y: y, width: textWidth, height: 1)
            y += 1 + 10
        }
        if !showsOriginal { divider.isHidden = true }
        let translationHeight = textHeight(translationLabel, width: textWidth)
        translationLabel.frame = NSRect(x: 0, y: y, width: textWidth, height: translationHeight)
        y += translationHeight + 2

        if contextText != nil || sensesText != nil {
            y += 10
            extrasDivider.isHidden = false
            extrasDivider.frame = NSRect(x: 0, y: y, width: textWidth, height: 1)
            y += 1 + 10
        } else {
            extrasDivider.isHidden = true
        }

        if let contextText {
            let height = textHeight(contextText, width: textWidth)
            contextLabel.isHidden = false
            contextLabel.attributedStringValue = contextText
            contextLabel.frame = NSRect(x: 0, y: y, width: textWidth, height: height)
            y += height + 8
        } else {
            contextLabel.isHidden = true
        }

        if let sensesText {
            let height = textHeight(sensesText, width: textWidth)
            sensesLabel.isHidden = false
            sensesLabel.attributedStringValue = sensesText
            sensesLabel.frame = NSRect(x: 0, y: y, width: textWidth, height: height)
            y += height
        } else {
            sensesLabel.isHidden = true
        }

        let documentHeight = max(clipHeight, ceil(y))
        documentView.frame = NSRect(x: 0, y: 0, width: textWidth, height: documentHeight)
        scrollView.documentView = documentView
        scrollView.contentView.scroll(to: .zero)
    }

    private func placeWindow() {
        guard let window, !userMoved else { return }
        let screen = NSScreen.screens.first { $0.frame.contains(anchor) } ?? NSScreen.main
        guard let visible = screen?.visibleFrame else { return }
        let size = window.frame.size
        let margin: CGFloat = 8

        switch mode {
        case .fixed:
            let corner = PopupCorner(rawValue: Store.shared.config.fixedCorner) ?? .bottomRight
            let x = corner.isLeft ? visible.minX + 24 : visible.maxX - size.width - 24
            let y = corner.isTop ? visible.maxY - size.height - 24 : visible.minY + 24
            window.setFrameOrigin(NSPoint(x: x, y: y))
            tailEdge = .none

        case .bubble:
            let fitsAbove = anchor.y + tailLength + size.height <= visible.maxY - margin
            if fitsAbove {
                tailEdge = .bottom
                window.setFrameOrigin(NSPoint(x: clampedX(anchor.x - size.width / 2, visible, size),
                                              y: anchor.y + tailLength))
            } else {
                tailEdge = .top
                let y = max(visible.minY + margin, anchor.y - tailLength - size.height)
                window.setFrameOrigin(NSPoint(x: clampedX(anchor.x - size.width / 2, visible, size), y: y))
            }
            background.tailX = min(max(anchor.x - window.frame.minX, 30), size.width - 30)

        case .card:
            tailEdge = .none
            var origin = NSPoint(x: anchor.x + 12, y: anchor.y - size.height - 12)
            if origin.x + size.width > visible.maxX - margin { origin.x = visible.maxX - size.width - margin }
            if origin.x < visible.minX + margin { origin.x = visible.minX + margin }
            if origin.y < visible.minY + margin { origin.y = anchor.y + 24 }
            if origin.y + size.height > visible.maxY - margin { origin.y = visible.maxY - size.height - margin }
            window.setFrameOrigin(origin)
        }

        background.tailEdge = tailEdge
        background.needsDisplay = true
    }

    private func clampedX(_ x: CGFloat, _ visible: NSRect, _ size: NSSize) -> CGFloat {
        min(max(x, visible.minX + 8), visible.maxX - size.width - 8)
    }

    @objc private func windowWillResize() {
        userResized = true
    }

    @objc private func windowDidMove() {
        // Only a real drag (mouse held) counts as a manual move; programmatic
        // placements are ignored.
        if NSEvent.pressedMouseButtons != 0 {
            userMoved = true
        }
    }

    @objc private func windowDidResize() {
        guard !collapsed else { return }
        layoutContents()
    }

    func collapseForTesting() {
        collapseTapped()
    }

    // MARK: cursor feedback

    private func startCursorTracking() {
        stopCursorTracking()
        cursorMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.mouseMoved]) { [weak self] _ in
            self?.updateCursor()
        }
        localCursorMonitor = NSEvent.addLocalMonitorForEvents(matching: [.mouseMoved]) { [weak self] event in
            self?.updateCursor()
            return event
        }
    }

    private func stopCursorTracking() {
        if let cursorMonitor { NSEvent.removeMonitor(cursorMonitor) }
        if let localCursorMonitor { NSEvent.removeMonitor(localCursorMonitor) }
        cursorMonitor = nil
        localCursorMonitor = nil
    }

    private func updateCursor() {
        guard let window, window.isVisible, !collapsed else { return }
        let point = NSEvent.mouseLocation
        let frame = window.frame
        guard frame.contains(point) else {
            if showingResizeCursor {
                NSCursor.arrow.set()
                showingResizeCursor = false
            }
            return
        }

        let x = point.x - frame.minX
        let y = point.y - frame.minY
        let edge: CGFloat = 12
        let corner: CGFloat = 20
        let left = x <= edge
        let right = x >= frame.width - edge
        let bottom = y <= edge
        let top = y >= frame.height - edge

        var cursor: NSCursor?
        switch (left, right, top, bottom) {
        case (true, _, true, _), (_, true, true, _),
             (true, _, _, true), (_, true, _, true): cursor = .crosshair
        case (true, _, _, _), (_, true, _, _): cursor = .resizeLeftRight
        case (_, _, true, _), (_, _, _, true): cursor = .resizeUpDown
        default: break
        }

        if let cursor {
            cursor.set()
            showingResizeCursor = true
        } else if showingResizeCursor {
            NSCursor.arrow.set()
            showingResizeCursor = false
        }
    }

    func beginReload() {
        dispatchPrecondition(condition: .onQueue(.main))
        headerLabel.stringValue = L("popup.translating")
        translationLabel.attributedStringValue = Self.translationText(L("popup.translating"),
                                                                     color: .secondaryLabelColor,
                                                                     size: 15)
        contextText = nil
        sensesText = nil
        autoSize()
        layoutContents()
    }

    @objc private func languageTapped(_ sender: NSButton) {
        let menu = NSMenu()
        let auto = NSMenuItem(title: L("lang.system"), action: #selector(pickLanguage(_:)), keyEquivalent: "")
        auto.representedObject = "auto"
        auto.target = self
        menu.addItem(auto)
        menu.addItem(.separator())
        for language in LanguageCatalog.all {
            let item = NSMenuItem(title: language.displayName,
                                  action: #selector(pickLanguage(_:)), keyEquivalent: "")
            item.representedObject = language.code
            item.target = self
            menu.addItem(item)
        }
        menu.popUp(positioning: nil,
                   at: NSPoint(x: 0, y: sender.bounds.height + 4),
                   in: sender)
    }

    @objc private func pickLanguage(_ item: NSMenuItem) {
        guard let code = item.representedObject as? String else { return }
        onSourceLanguageChanged?(code)
    }

    // MARK: minimize / restore

    @objc private func collapseTapped() {
        guard let window, !collapsed else { return }
        collapsed = true
        userResized = false
        NSCursor.arrow.set()
        showingResizeCursor = false
        let top = window.frame.maxY
        let size = NSSize(width: 168, height: 44)
        window.setFrame(NSRect(x: window.frame.minX, y: top - size.height,
                               width: size.width, height: size.height), display: true)
        tailEdge = .none
        background.tailEdge = .none
        background.mode = .card
        headerLabel.isHidden = true
        scrollView.isHidden = true
        footer.isHidden = true
        collapseButton.isHidden = true
        closeButton.isHidden = true
        grip.isHidden = true
        handles.forEach { $0.isHidden = true }
        collapsedButton.isHidden = false
        collapsedClose.isHidden = false
        collapsedButton.frame = NSRect(x: 12, y: 10, width: size.width - 56, height: 24)
        collapsedClose.frame = NSRect(x: size.width - 30, y: 11, width: 20, height: 20)
        background.needsDisplay = true
        Store.shared.log("popup collapsed")
    }

    @objc private func restoreTapped() {
        restore()
    }

    private func restore() {
        guard let window, collapsed else { return }
        collapsed = false
        mode = PopupMode(rawValue: Store.shared.config.displayMode) ?? .card
        background.mode = mode
        let top = window.frame.maxY
        let size = NSSize(width: defaultWidth, height: max(160, window.frame.height))
        window.setFrame(NSRect(x: window.frame.minX, y: top - size.height,
                               width: size.width, height: size.height), display: true)
        collapsedButton.isHidden = true
        collapsedClose.isHidden = true
        headerLabel.isHidden = false
        scrollView.isHidden = false
        footer.isHidden = false
        collapseButton.isHidden = false
        closeButton.isHidden = false
        grip.isHidden = false
        handles.forEach { $0.isHidden = false }
        autoSize()
        placeWindow()
        layoutContents()
        background.needsDisplay = true
    }

    // MARK: text

    private static func originalText(_ result: TranslationResult) -> NSAttributedString {
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = 3
        let display = NSMutableAttributedString(string: result.text,
                                                attributes: [.font: Theme.font(13),
                                                             .foregroundColor: NSColor.secondaryLabelColor,
                                                             .paragraphStyle: paragraph])
        if Store.shared.config.showIPA, let ipa = result.ipa, !ipa.isEmpty {
            display.append(NSAttributedString(string: "\n" + ipa,
                                              attributes: [.font: Theme.font(11.5),
                                                           .foregroundColor: NSColor.secondaryLabelColor,
                                                           .paragraphStyle: paragraph]))
        }
        return display
    }

    private func buildContextText(_ result: TranslationResult) -> NSAttributedString? {
        guard Store.shared.config.showContext,
              let sentence = result.context, !sentence.isEmpty else { return nil }
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = 2
        let text = NSMutableAttributedString(string: L("popup.context") + "\n",
                                             attributes: [.font: Theme.font(10, .semibold),
                                                          .foregroundColor: NSColor.tertiaryLabelColor,
                                                          .paragraphStyle: paragraph])
        text.append(NSAttributedString(string: sentence,
                                       attributes: [.font: Theme.font(12),
                                                    .foregroundColor: NSColor.secondaryLabelColor,
                                                    .paragraphStyle: paragraph]))
        if let translated = result.contextTranslation, !translated.isEmpty {
            text.append(NSAttributedString(string: "\n" + translated,
                                           attributes: [.font: Theme.font(12),
                                                        .foregroundColor: NSColor.tertiaryLabelColor,
                                                        .paragraphStyle: paragraph]))
        }
        return text
    }

    private func localizedPOS(_ raw: String) -> String {
        switch raw.lowercased() {
        case "noun": return L("pos.noun")
        case "verb": return L("pos.verb")
        case "adjective": return L("pos.adj")
        case "adverb": return L("pos.adv")
        case "pronoun": return L("pos.pron")
        case "phrase", "expression": return L("pos.phrase")
        default: return raw
        }
    }

    private func buildSensesText(_ result: TranslationResult) -> NSAttributedString? {
        let config = Store.shared.config
        guard config.showPOS || config.showExamples else { return nil }

        if result.senses.isEmpty, !result.groups.isEmpty {
            let paragraph = NSMutableParagraphStyle()
            paragraph.lineSpacing = 2
            let text = NSMutableAttributedString(string: L("popup.senses") + "\n",
                                                 attributes: [.font: Theme.font(10, .semibold),
                                                              .foregroundColor: NSColor.tertiaryLabelColor,
                                                              .paragraphStyle: paragraph])
            for (index, group) in result.groups.enumerated() {
                var line = ""
                if config.showPOS, !group.partOfSpeech.isEmpty {
                    line += localizedPOS(group.partOfSpeech) + " "
                }
                line += group.terms.joined(separator: "、")
                if index > 0 { line = "\n" + line }
                text.append(NSAttributedString(string: line,
                                               attributes: [.font: Theme.font(12),
                                                            .foregroundColor: NSColor.secondaryLabelColor,
                                                            .paragraphStyle: paragraph]))
            }
            return text
        }

        guard !result.senses.isEmpty else { return nil }
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = 2
        let text = NSMutableAttributedString(string: L("popup.senses") + "\n",
                                             attributes: [.font: Theme.font(10, .semibold),
                                                          .foregroundColor: NSColor.tertiaryLabelColor,
                                                          .paragraphStyle: paragraph])
        for (index, sense) in result.senses.enumerated() {
            var line = ""
            if config.showPOS, !sense.partOfSpeech.isEmpty {
                line += localizedPOS(sense.partOfSpeech) + " "
            }
            line += sense.definition
            if index > 0 { line = "\n" + line }
            text.append(NSAttributedString(string: line,
                                           attributes: [.font: Theme.font(12),
                                                        .foregroundColor: NSColor.secondaryLabelColor,
                                                        .paragraphStyle: paragraph]))
            if config.showExamples, !sense.example.isEmpty {
                text.append(NSAttributedString(string: "\n  " + L("popup.example") + "： " + sense.example,
                                               attributes: [.font: Theme.font(11.5),
                                                            .foregroundColor: NSColor.tertiaryLabelColor,
                                                            .paragraphStyle: paragraph]))
            }
        }
        return text
    }

    func applyExtras(translation: String?,
                     contextTranslation: String?,
                     senses: [Sense],
                     groups: [DictionaryGroup]) {
        dispatchPrecondition(condition: .onQueue(.main))
        guard var result else { return }
        if let translation, !translation.isEmpty, translation != result.translation {
            result.translation = translation
        }
        if let contextTranslation { result.contextTranslation = contextTranslation }

        if !senses.isEmpty { result.senses = senses }
        if !groups.isEmpty { result.groups = groups }
        self.result = result

        let size = translationFontSize(for: result.translation)
        translationLabel.attributedStringValue = Self.translationText(result.translation,
                                                                     color: .labelColor,
                                                                     size: size)
        updateHeader()
        contextText = buildContextText(result)
        sensesText = buildSensesText(result)
        autoSize()
        placeWindow()
        layoutContents()
    }

    private func updateHeader() {
        guard let result else {
            headerLabel.stringValue = L("popup.translating")
            return
        }
        headerLabel.stringValue = "\(L("popup.from")) \(LanguageCatalog.displayName(for: result.detected))"
    }

    private static func translationText(_ string: String, color: NSColor, size: CGFloat) -> NSAttributedString {
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = 3
        return NSAttributedString(string: string,
                                  attributes: [.font: Theme.font(size, .semibold),
                                               .foregroundColor: color,
                                               .paragraphStyle: paragraph])
    }

    // MARK: buttons

    private var favoriteButton: NSButton?

    private func updateFavoriteButton() {
        guard let result, let favoriteButton else { return }
        let faved = Store.shared.favoriteEntry(for: result.text) != nil
        favoriteButton.toolTip = faved ? L("popup.faved") : L("popup.fav")
        favoriteButton.image = NSImage(systemSymbolName: faved ? "star.fill" : "star",
                                       accessibilityDescription: faved ? L("popup.faved") : L("popup.fav"))
    }

    static func iconButton(_ symbol: String, tooltip: String,
                           target: AnyObject?, action: Selector) -> NSButton {
        let button = NSButton(title: "", target: target, action: action)
        button.bezelStyle = .inline
        button.isBordered = false
        button.toolTip = tooltip
        button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: tooltip)
        button.imagePosition = .imageOnly
        button.imageScaling = .scaleProportionallyDown
        button.contentTintColor = .secondaryLabelColor
        return button
    }

    @objc private func closeTapped() { window?.close() }

    @objc private func speakTapped() {
        guard let result else { return }
        Speech.shared.speak(result.text, language: result.detected)
    }

    @objc private func copyTapped() {
        guard let result else { return }
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(result.translation, forType: .string)
        Store.shared.log("copied translation")
    }

    @objc private func favoriteTapped() {
        guard let result else { return }
        let sense = result.senses.first
        _ = Store.shared.toggleFavorite(text: result.text,
                                        ipa: result.ipa ?? "",
                                        translation: result.translation,
                                        lang: result.detected,
                                        pos: sense?.partOfSpeech ?? result.groups.first?.partOfSpeech ?? "",
                                        example: sense?.example ?? "",
                                        context: result.context ?? "")
        updateFavoriteButton()
    }

    @objc private func wordbookTapped() { onOpenWordbook?() }
    @objc private func settingsTapped() { onOpenSettings?() }
}

// MARK: - Helpers

final class FlippedView: NSView {
    override var isFlipped: Bool { true }
}

// MARK: - Draggable label

final class DragTextView: NSTextField {
    init() {
        super.init(frame: .zero)
        isEditable = false
        isSelectable = false
        isBordered = false
        drawsBackground = false
        maximumNumberOfLines = 0
        lineBreakMode = .byWordWrapping
        cell?.wraps = true
        cell?.isScrollable = false
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    override var acceptsFirstResponder: Bool { false }
    override var mouseDownCanMoveWindow: Bool { true }
}

// MARK: - Resize handle

final class ResizeHandle: NSView {
    enum Region {
        case left, right, top, bottom, topLeft, topRight, bottomLeft, bottomRight
    }

    var region: Region = .bottomRight
    var onResize: (() -> Void)?

    private var startFrame: NSRect = .zero
    private var startPoint: NSPoint = .zero

    private var cursor: NSCursor {
        switch region {
        case .left, .right: return .resizeLeftRight
        case .top, .bottom: return .resizeUpDown
        default: return .crosshair
        }
    }

    private var trackingArea: NSTrackingArea?

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds,
                                  options: [.mouseEnteredAndExited, .mouseMoved, .cursorUpdate, .activeAlways],
                                  owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: cursor)
    }

    override func cursorUpdate(with event: NSEvent) {
        cursor.set()
    }

    override func mouseEntered(with event: NSEvent) {
        cursor.set()
    }

    override func draw(_ dirtyRect: NSRect) {
        // Transparent hit area.
    }

    override func mouseDown(with event: NSEvent) {
        startFrame = window?.frame ?? .zero
        startPoint = NSEvent.mouseLocation
    }

    override func mouseDragged(with event: NSEvent) {
        guard let window else { return }
        let point = NSEvent.mouseLocation
        let dx = point.x - startPoint.x
        let dy = point.y - startPoint.y
        let minWidth: CGFloat = 320
        let minHeight: CGFloat = 120
        var frame = startFrame

        switch region {
        case .left, .topLeft, .bottomLeft:
            frame.size.width = max(minWidth, startFrame.width - dx)
            frame.origin.x = startFrame.maxX - frame.size.width
        case .right, .topRight, .bottomRight:
            frame.size.width = max(minWidth, startFrame.width + dx)
        default:
            break
        }

        switch region {
        case .top, .topLeft, .topRight:
            frame.size.height = max(minHeight, startFrame.height + dy)
        case .bottom, .bottomLeft, .bottomRight:
            frame.size.height = max(minHeight, startFrame.height - dy)
            frame.origin.y = startFrame.maxY - frame.size.height
        default:
            break
        }

        window.setFrame(frame, display: true)
        onResize?()
    }
}
