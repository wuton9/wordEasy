import Cocoa
import ApplicationServices

// MARK: - Accessibility selection

struct AXSelection {
    let rect: CGRect?
    let sentence: String?
}

enum AXSelectionReader {
    /// Reads the selection rectangle and the surrounding sentence from the
    /// focused UI element. Must be called off the main thread: AX calls can
    /// block for a moment when the target app is busy.
    static func inspect() -> AXSelection {
        guard AXIsProcessTrusted(),
              let front = NSWorkspace.shared.frontmostApplication,
              front.processIdentifier != ProcessInfo.processInfo.processIdentifier else {
            return AXSelection(rect: nil, sentence: nil)
        }
        let app = AXUIElementCreateApplication(front.processIdentifier)
        AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, kCFBooleanTrue)
        AXUIElementSetAttributeValue(app, "AXEnhancedUserInterface" as CFString, kCFBooleanTrue)

        for element in candidates(app) {
            guard let rangeValue = copyValue(element, kAXSelectedTextRangeAttribute) else { continue }
            var range = CFRange()
            guard CFGetTypeID(rangeValue) == AXValueGetTypeID(),
                  AXValueGetValue(rangeValue as! AXValue, .cfRange, &range),
                  range.length > 0 else { continue }

            let rect = selectionRect(element: element, rangeValue: rangeValue)
            let sentence = surroundingSentence(element: element, range: range)
            Store.shared.log("ax inspect: hit role=\(role(of: element) ?? "-") rect=\(rect != nil) sentence=\(sentence?.prefix(30) ?? "nil")")
            return AXSelection(rect: rect, sentence: sentence)
        }
        Store.shared.log("ax inspect: no selected element")
        return AXSelection(rect: nil, sentence: nil)
    }

    private static func candidates(_ app: AXUIElement) -> [AXUIElement] {
        var result: [AXUIElement] = []
        if let focused = copyElement(app, kAXFocusedUIElementAttribute) {
            result.append(focused)
        }
        let system = AXUIElementCreateSystemWide()
        if let focused = copyElement(system, kAXFocusedUIElementAttribute),
           !result.contains(where: { CFEqual($0, focused) }) {
            result.append(focused)
        }
        // Some clients (PDF viewers, web views) put the selection on a child
        // element instead of the focused one; walk a bounded part of the tree.
        if let window = copyElement(app, kAXFocusedWindowAttribute) {
            var queue: [(AXUIElement, Int)] = [(window, 0)]
            var visited = 0
            while !queue.isEmpty, visited < 240, result.count < 6 {
                let (element, depth) = queue.removeFirst()
                visited += 1
                if let children = copyValue(element, kAXChildrenAttribute) as? [AXUIElement] {
                    for child in children {
                        if let range = copyValue(child, kAXSelectedTextRangeAttribute) {
                            var value = CFRange()
                            if CFGetTypeID(range) == AXValueGetTypeID(),
                               AXValueGetValue(range as! AXValue, .cfRange, &value),
                               value.length > 0 {
                                result.append(child)
                                if result.count >= 6 { break }
                            }
                        }
                        if depth < 4 { queue.append((child, depth + 1)) }
                    }
                }
            }
        }
        return result
    }

    private static func role(of element: AXUIElement) -> String? {
        copyValue(element, kAXRoleAttribute) as? String
    }

    private static func selectionRect(element: AXUIElement, rangeValue: CFTypeRef) -> CGRect? {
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

        let screenHeight = NSScreen.screens.first?.frame.height ?? 0
        return CGRect(x: rect.minX,
                      y: screenHeight - rect.maxY,
                      width: rect.width,
                      height: rect.height)
    }

    private static func surroundingSentence(element: AXUIElement, range: CFRange) -> String? {
        if let text = copyValue(element, kAXValueAttribute) as? String, !text.isEmpty {
            if let sentence = extractSentence(text: text, range: range) {
                return sentence
            }
        }

        // Many text clients do not expose AXValue but do support AXStringForRange.
        let start = max(0, range.location - 160)
        let window = CFRange(location: start, length: range.length + 320)
        guard let chunk = stringForRange(element, window), !chunk.isEmpty else {
            return nil
        }
        let offset = max(0, range.location - start)
        return extractSentence(text: chunk, range: CFRange(location: offset, length: range.length))
    }

    private static func stringForRange(_ element: AXUIElement, _ range: CFRange) -> String? {
        var value: CFTypeRef?
        var mutable = range
        guard let rangeValue = AXValueCreate(.cfRange, &mutable) else { return nil }
        let status = AXUIElementCopyParameterizedAttributeValue(
            element,
            kAXStringForRangeParameterizedAttribute as CFString,
            rangeValue,
            &value)
        guard status == .success, let value, CFGetTypeID(value) == CFStringGetTypeID() else {
            return nil
        }
        return (value as! String)
    }

    private static func extractSentence(text: String, range: CFRange) -> String? {
        let ns = text as NSString
        guard range.location >= 0, range.length > 0,
              range.location + range.length <= ns.length else { return nil }

        let start = range.location
        let end = range.location + range.length
        let terminators = CharacterSet(charactersIn: "。！？!?.;；：:\n")
        let maxSide = 160

        var lower = start
        let lowerLimit = max(0, start - maxSide)
        while lower > lowerLimit {
            if let scalar = UnicodeScalar(ns.character(at: lower - 1)),
               terminators.contains(scalar) { break }
            lower -= 1
        }

        var upper = end
        let upperLimit = min(ns.length, end + maxSide)
        while upper < upperLimit {
            if let scalar = UnicodeScalar(ns.character(at: upper)),
               terminators.contains(scalar) {
                upper += 1
                break
            }
            upper += 1
        }

        var sentence = ns.substring(with: NSRange(location: lower, length: upper - lower))
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if sentence.count > 240 {
            let begin = sentence.index(sentence.startIndex, offsetBy: max(0, sentence.count / 2 - 120))
            let finish = sentence.index(begin, offsetBy: min(240, sentence.count - (sentence.count / 2 - 120)))
            sentence = String(sentence[begin..<finish])
        }
        return sentence.isEmpty ? nil : sentence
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

// MARK: - Dictionary

struct Sense {
    let partOfSpeech: String
    let definition: String
    let example: String
}

final class DictionaryService {
    static let shared = DictionaryService()
    private let session: URLSession

    private init() {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 6
        session = URLSession(configuration: configuration)
    }

    /// Fetches English dictionary senses and orders them by how well their
    /// examples match the surrounding sentence.
    func senses(for word: String, context: String?, completion: @escaping ([Sense]) -> Void) {
        let trimmed = word.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.count > 1, trimmed.count <= 40,
              trimmed.rangeOfCharacter(from: CharacterSet.letters) != nil,
              !trimmed.contains(" ") else {
            completion([])
            return
        }
        guard let encoded = trimmed.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed),
              let url = URL(string: "https://api.dictionaryapi.dev/api/v2/entries/en/\(encoded)") else {
            completion([])
            return
        }

        var request = URLRequest(url: url)
        request.setValue("WordEasy/1.1 (macOS)", forHTTPHeaderField: "User-Agent")

        session.dataTask(with: request) { data, _, _ in
            guard let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else {
                completion([])
                return
            }
            var senses: [Sense] = []
            for entry in root {
                guard let meanings = entry["meanings"] as? [[String: Any]] else { continue }
                for meaning in meanings {
                    let partOfSpeech = meaning["partOfSpeech"] as? String ?? ""
                    guard let definitions = meaning["definitions"] as? [[String: Any]] else { continue }
                    for definition in definitions.prefix(2) {
                        guard let text = definition["definition"] as? String else { continue }
                        let example = definition["example"] as? String ?? ""
                        senses.append(Sense(partOfSpeech: partOfSpeech,
                                            definition: text,
                                            example: example))
                        if senses.count >= 6 { break }
                    }
                    if senses.count >= 6 { break }
                }
                if senses.count >= 6 { break }
            }

            let contextWords = Set((context ?? "").lowercased()
                .split { !$0.isLetter }
                .map(String.init)
                .filter { $0.count > 3 })
            let scored = senses.enumerated().map { index, sense -> (Sense, Int) in
                let haystack = (sense.definition + " " + sense.example).lowercased()
                let hits = contextWords.reduce(0) { $0 + (haystack.contains($1) ? 1 : 0) }
                return (sense, hits * 10 - index)
            }.sorted { $0.1 > $1.1 }.map { $0.0 }

            completion(Array(scored.prefix(3)))
        }.resume()
    }
}
