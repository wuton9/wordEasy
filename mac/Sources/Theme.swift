import Cocoa

enum Theme {
    static var isDark: Bool {
        NSApp.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
    }

    static let accent = NSColor.controlAccentColor

    static func font(_ size: CGFloat, _ weight: NSFont.Weight = .regular) -> NSFont {
        NSFont.systemFont(ofSize: size, weight: weight)
    }

    static func pill(_ title: String,
                     color: NSColor = .secondaryLabelColor,
                     size: CGFloat = 11) -> NSTextField {
        let label = NSTextField(labelWithString: title)
        label.font = font(size, .medium)
        label.textColor = color
        return label
    }

    static func button(_ title: String,
                       symbol: String? = nil,
                       target: AnyObject?,
                       action: Selector) -> NSButton {
        let button = NSButton(title: title, target: target, action: action)
        button.bezelStyle = .rounded
        button.controlSize = .small
        button.font = font(12)
        if let symbol, let image = NSImage(systemSymbolName: symbol, accessibilityDescription: nil) {
            button.image = image
            button.imagePosition = .imageLeading
            button.imageScaling = .scaleProportionallyDown
        }
        return button
    }

    static func iconButton(_ symbol: String, tooltip: String,
                           target: AnyObject?, action: Selector) -> NSButton {
        let button = NSButton(title: "", target: target, action: action)
        button.bezelStyle = .rounded
        button.controlSize = .small
        button.toolTip = tooltip
        button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: tooltip)
        button.imagePosition = .imageOnly
        button.imageScaling = .scaleProportionallyDown
        button.translatesAutoresizingMaskIntoConstraints = false
        button.widthAnchor.constraint(equalToConstant: 30).isActive = true
        return button
    }

    static func separator() -> NSBox {
        let box = NSBox()
        box.boxType = .separator
        return box
    }
}
