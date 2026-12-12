import Cocoa
import ApplicationServices

/// Reads the screen rectangle of the current text selection through the
/// Accessibility API, so the bubble can point at the selected text and scale
/// itself to the text size.
enum SelectionGeometry {
    static func current() -> CGRect? {
        guard AXIsProcessTrusted() else { return nil }
        guard let front = NSWorkspace.shared.frontmostApplication,
              front.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return nil }

        let app = AXUIElementCreateApplication(front.processIdentifier)
        guard let element = copyElement(app, kAXFocusedUIElementAttribute),
              let rangeValue = copyValue(element, kAXSelectedTextRangeAttribute) else { return nil }

        var range = CFRange()
        guard CFGetTypeID(rangeValue) == AXValueGetTypeID(),
              AXValueGetValue(rangeValue as! AXValue, .cfRange, &range),
              range.length > 0 else { return nil }

        var boundsValue: CFTypeRef?
        let status = AXUIElementCopyParameterizedAttributeValue(
            element,
            kAXBoundsForRangeParameterizedAttribute as CFString,
            rangeValue,
            &boundsValue)
        guard status == .success,
              let boundsValue,
              CFGetTypeID(boundsValue) == AXValueGetTypeID() else { return nil }

        var rect = CGRect.zero
        guard AXValueGetValue(boundsValue as! AXValue, .cgRect, &rect),
              rect.width > 0, rect.height > 0 else { return nil }

        // AX returns a top-left-origin rect; NSScreen uses bottom-left.
        let screenHeight = NSScreen.screens.first?.frame.height ?? 0
        return CGRect(x: rect.minX,
                      y: screenHeight - rect.maxY,
                      width: rect.width,
                      height: rect.height)
    }

    private static func copyElement(_ parent: AXUIElement, _ attribute: String) -> AXUIElement? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(parent, attribute as CFString, &value) == .success,
              let value,
              CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
        return (value as! AXUIElement)
    }

    private static func copyValue(_ element: AXUIElement, _ attribute: String) -> CFTypeRef? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, attribute as CFString, &value) == .success else {
            return nil
        }
        return value
    }
}
