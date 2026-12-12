import Foundation
import AppKit
import AVFoundation

// MARK: - Localization

final class L10n {
    static let shared = L10n()

    static let supported = ["zh-CN", "en", "fr", "ru", "es", "ar"]
    static let appNames: [String: String] = [
        "zh-CN": "沃得易", "en": "Easy Word", "fr": "Mot Facile",
        "ru": "Лёгкое слово", "es": "Palabra Fácil", "ar": "كلمة سهلة",
    ]
    static let languageNames: [String: String] = [
        "zh-CN": "中文", "en": "English", "fr": "Français",
        "ru": "Русский", "es": "Español", "ar": "العربية",
    ]

    private(set) var language = "zh-CN"
    private var tables: [String: [String: String]] = [:]

    static func resolve(_ setting: String) -> String {
        if setting == "system" {
            let preferred = Locale.preferredLanguages.first ?? "en"
            if preferred.hasPrefix("zh") { return "zh-CN" }
            for code in supported where preferred.hasPrefix(code) { return code }
            return "en"
        }
        return supported.contains(setting) ? setting : "en"
    }

    func load(setting: String) {
        language = L10n.resolve(setting)
        tables.removeAll()
        for code in L10n.supported {
            guard let url = Bundle.main.resourceURL?
                .appendingPathComponent("locales/\(code).json") else { continue }
            if let data = try? Data(contentsOf: url),
               let dict = try? JSONSerialization.jsonObject(with: data) as? [String: String] {
                tables[code] = dict
            }
        }
    }

    func t(_ key: String) -> String {
        if let value = tables[language]?[key] { return value }
        if let value = tables["en"]?[key] { return value }
        if let value = tables["zh-CN"]?[key] { return value }
        return key
    }

    var appName: String { L10n.appNames[language] ?? "Easy Word" }
    var isRTL: Bool { language == "ar" }
}

func L(_ key: String) -> String { L10n.shared.t(key) }

// MARK: - Language catalog

struct TargetLanguage {
    let code: String
    let zh: String
    let en: String
    var displayName: String { L10n.shared.language == "zh-CN" ? zh : en }
}

enum LanguageCatalog {
    static var all: [TargetLanguage] = builtin

    static let builtin: [TargetLanguage] = [
        .init(code: "zh-CN", zh: "简体中文", en: "Chinese (Simplified)"),
        .init(code: "en", zh: "英语", en: "English"),
        .init(code: "fr", zh: "法语", en: "French"),
        .init(code: "ja", zh: "日语", en: "Japanese"),
        .init(code: "de", zh: "德语", en: "German"),
        .init(code: "es", zh: "西班牙语", en: "Spanish"),
        .init(code: "ru", zh: "俄语", en: "Russian"),
        .init(code: "ar", zh: "阿拉伯语", en: "Arabic"),
        .init(code: "ko", zh: "韩语", en: "Korean"),
    ]

    static func load() {
        guard let url = Bundle.main.resourceURL?.appendingPathComponent("languages.tsv"),
              let raw = try? String(contentsOf: url, encoding: .utf8) else { return }
        var rows: [TargetLanguage] = []
        for (index, line) in raw.split(separator: "\n").enumerated() {
            if index == 0 { continue }
            let parts = line.split(separator: "\t", omittingEmptySubsequences: false)
            guard parts.count == 3 else { continue }
            rows.append(.init(code: String(parts[0]), zh: String(parts[1]), en: String(parts[2])))
        }
        if !rows.isEmpty { all = rows }
    }

    static func displayName(for code: String) -> String {
        let normalized = normalize(code)
        if let item = all.first(where: { $0.code == normalized }) { return item.displayName }
        return normalized.uppercased()
    }

    static func normalize(_ code: String) -> String {
        let lower = code.lowercased().replacingOccurrences(of: "_", with: "-")
        switch lower {
        case "zh", "zh-cn", "zh-hans", "zh-hans-cn": return "zh-CN"
        case "zh-tw", "zh-hk", "zh-hant": return "zh-TW"
        case "iw": return "he"
        case "in": return "id"
        case "jw": return "jv"
        case "nb": return "no"
        default: return String(lower.prefix(2))
        }
    }
}

// MARK: - Config

struct Config: Codable {
    var mouseTrigger: String = "xbutton2"
    var autoTranslateSelection: Bool = true
    var autoPauseFullscreen: Bool = true
    var sourceLang: String = "auto"
    var targetLang: String = "zh-CN"
    var systemLanguage: String = "system"
    var translationSource: String = "auto"
    var translationLatency: [String: Double] = [:]
    var launchAtLogin: Bool = false
    var firstRunDone: Bool = false
    var maxChars: Int = 1500
    var displayMode: String = "card"
    var bubbleTransparency: Double = 0.30
    var fixedCorner: String = "bottomRight"
    var showIPA: Bool = true
    var showPOS: Bool = true
    var showExamples: Bool = true
    var showContext: Bool = true

    enum CodingKeys: String, CodingKey {
        case mouseTrigger = "mouse_trigger"
        case autoTranslateSelection = "auto_translate_selection"
        case autoPauseFullscreen = "auto_pause_fullscreen"
        case sourceLang = "source_lang"
        case targetLang = "target_lang"
        case systemLanguage = "system_language"
        case translationSource = "translation_source"
        case translationLatency = "translation_latency"
        case launchAtLogin = "launch_at_login"
        case firstRunDone = "first_run_done"
        case maxChars = "max_chars"
        case displayMode = "display_mode"
        case bubbleTransparency = "bubble_transparency"
        case fixedCorner = "fixed_corner"
        case showIPA = "show_ipa"
        case showPOS = "show_pos"
        case showExamples = "show_examples"
        case showContext = "show_context"
    }

    init() {}

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let defaults = Config()
        mouseTrigger = try c.decodeIfPresent(String.self, forKey: .mouseTrigger) ?? defaults.mouseTrigger
        autoTranslateSelection = try c.decodeIfPresent(Bool.self, forKey: .autoTranslateSelection) ?? defaults.autoTranslateSelection
        autoPauseFullscreen = try c.decodeIfPresent(Bool.self, forKey: .autoPauseFullscreen) ?? defaults.autoPauseFullscreen
        sourceLang = try c.decodeIfPresent(String.self, forKey: .sourceLang) ?? defaults.sourceLang
        targetLang = try c.decodeIfPresent(String.self, forKey: .targetLang) ?? defaults.targetLang
        systemLanguage = try c.decodeIfPresent(String.self, forKey: .systemLanguage) ?? defaults.systemLanguage
        translationSource = try c.decodeIfPresent(String.self, forKey: .translationSource) ?? defaults.translationSource
        translationLatency = try c.decodeIfPresent([String: Double].self, forKey: .translationLatency) ?? [:]
        launchAtLogin = try c.decodeIfPresent(Bool.self, forKey: .launchAtLogin) ?? defaults.launchAtLogin
        firstRunDone = try c.decodeIfPresent(Bool.self, forKey: .firstRunDone) ?? defaults.firstRunDone
        maxChars = try c.decodeIfPresent(Int.self, forKey: .maxChars) ?? defaults.maxChars
        displayMode = try c.decodeIfPresent(String.self, forKey: .displayMode) ?? defaults.displayMode
        bubbleTransparency = try c.decodeIfPresent(Double.self, forKey: .bubbleTransparency) ?? defaults.bubbleTransparency
        fixedCorner = try c.decodeIfPresent(String.self, forKey: .fixedCorner) ?? defaults.fixedCorner
        showIPA = try c.decodeIfPresent(Bool.self, forKey: .showIPA) ?? defaults.showIPA
        showPOS = try c.decodeIfPresent(Bool.self, forKey: .showPOS) ?? defaults.showPOS
        showExamples = try c.decodeIfPresent(Bool.self, forKey: .showExamples) ?? defaults.showExamples
        showContext = try c.decodeIfPresent(Bool.self, forKey: .showContext) ?? defaults.showContext
    }
}

// MARK: - Wordbook

struct WordEntry: Codable {
    var time: String
    var text: String
    var ipa: String
    var translation: String
    var lang: String
    var id: String = ""
    var pos: String = ""
    var example: String = ""
    var exampleTranslation: String = ""
    var context: String = ""
    var source: String = ""
    var mastery: String = "Learning"
    var tags: [String] = []

    enum CodingKeys: String, CodingKey {
        case time, text, ipa, translation, lang
        case id, pos, example, exampleTranslation, context, source, mastery, tags
    }

    init(time: String, text: String, ipa: String, translation: String, lang: String,
         id: String = "", pos: String = "", example: String = "",
         exampleTranslation: String = "", context: String = "", source: String = "",
         mastery: String = "Learning", tags: [String] = []) {
        self.time = time
        self.text = text
        self.ipa = ipa
        self.translation = translation
        self.lang = lang
        self.id = id
        self.pos = pos
        self.example = example
        self.exampleTranslation = exampleTranslation
        self.context = context
        self.source = source
        self.mastery = mastery
        self.tags = tags
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        time = try c.decodeIfPresent(String.self, forKey: .time) ?? ""
        text = try c.decode(String.self, forKey: .text)
        ipa = try c.decodeIfPresent(String.self, forKey: .ipa) ?? ""
        translation = try c.decodeIfPresent(String.self, forKey: .translation) ?? ""
        lang = try c.decodeIfPresent(String.self, forKey: .lang) ?? ""
        id = try c.decodeIfPresent(String.self, forKey: .id) ?? ""
        pos = try c.decodeIfPresent(String.self, forKey: .pos) ?? ""
        example = try c.decodeIfPresent(String.self, forKey: .example) ?? ""
        exampleTranslation = try c.decodeIfPresent(String.self, forKey: .exampleTranslation) ?? ""
        context = try c.decodeIfPresent(String.self, forKey: .context) ?? ""
        source = try c.decodeIfPresent(String.self, forKey: .source) ?? ""
        mastery = try c.decodeIfPresent(String.self, forKey: .mastery) ?? "Learning"
        tags = try c.decodeIfPresent([String].self, forKey: .tags) ?? []
    }
}

struct HistoryEntry: Codable {
    var text: String
    var lang: String
    var meanings: [String]
    var count: Int
    var firstTime: String
    var lastTime: String
    var context: String?

    enum CodingKeys: String, CodingKey {
        case text, lang, meanings, count, firstTime, lastTime, context
        case translation, time  // legacy
    }

    init(text: String, lang: String, meanings: [String], count: Int,
         firstTime: String, lastTime: String, context: String?) {
        self.text = text
        self.lang = lang
        self.meanings = meanings
        self.count = count
        self.firstTime = firstTime
        self.lastTime = lastTime
        self.context = context
    }

    func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(text, forKey: .text)
        try container.encode(lang, forKey: .lang)
        try container.encode(meanings, forKey: .meanings)
        try container.encode(count, forKey: .count)
        try container.encode(firstTime, forKey: .firstTime)
        try container.encode(lastTime, forKey: .lastTime)
        try container.encodeIfPresent(context, forKey: .context)
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        text = try container.decode(String.self, forKey: .text)
        lang = try container.decodeIfPresent(String.self, forKey: .lang) ?? ""
        context = try container.decodeIfPresent(String.self, forKey: .context)
        if let meanings = try container.decodeIfPresent([String].self, forKey: .meanings) {
            self.meanings = meanings
            count = try container.decodeIfPresent(Int.self, forKey: .count) ?? 1
            firstTime = try container.decodeIfPresent(String.self, forKey: .firstTime) ?? ""
            lastTime = try container.decodeIfPresent(String.self, forKey: .lastTime) ?? firstTime
        } else {
            let translation = try container.decodeIfPresent(String.self, forKey: .translation) ?? ""
            let time = try container.decodeIfPresent(String.self, forKey: .time) ?? ""
            meanings = translation.isEmpty ? [] : [translation]
            count = 1
            firstTime = time
            lastTime = time
        }
    }
}

// MARK: - Store

final class Store {
    static let shared = Store()

    let dataDir: URL
    private(set) var config = Config()
    private(set) var wordbook: [WordEntry] = []
    private(set) var history: [HistoryEntry] = []

    private var configURL: URL { dataDir.appendingPathComponent("config.json") }
    private var wordbookURL: URL { dataDir.appendingPathComponent("wordbook.json") }
    private var legacyWordbookURL: URL { dataDir.appendingPathComponent("wordbook.csv") }
    private var historyURL: URL { dataDir.appendingPathComponent("history.json") }
    private(set) var logURL: URL!

    private let timeFormatter: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        return f
    }()

    private init() {
        let fm = FileManager.default
        let portable = CommandLine.arguments.contains("--portable")
            || fm.fileExists(atPath: Bundle.main.bundleURL
                .deletingLastPathComponent()
                .appendingPathComponent("portable.flag").path)
        if portable {
            dataDir = Bundle.main.bundleURL
                .deletingLastPathComponent()
                .appendingPathComponent("WordEasyData", isDirectory: true)
        } else {
            let support = fm.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
            dataDir = support.appendingPathComponent("WordEasy", isDirectory: true)
        }
        try? FileManager.default.createDirectory(at: dataDir, withIntermediateDirectories: true)
        logURL = dataDir.appendingPathComponent("app.log")
        load()
    }

    func load() {
        if let data = try? Data(contentsOf: configURL),
           let decoded = try? JSONDecoder().decode(Config.self, from: data) {
            config = decoded
        }
        wordbook = readWordbook()
        assignMissingIDs()
        if let data = try? Data(contentsOf: historyURL),
           let decoded = try? JSONDecoder().decode([HistoryEntry].self, from: data) {
            history = decoded
        }
    }

    func saveConfig() {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(config) {
            try? data.write(to: configURL)
        }
    }

    func updateConfig(_ mutate: (inout Config) -> Void) {
        mutate(&config)
        saveConfig()
    }

    // MARK: wordbook CSV

    private func readWordbook() -> [WordEntry] {
        if let data = try? Data(contentsOf: wordbookURL),
           let decoded = try? JSONDecoder().decode([WordEntry].self, from: data) {
            return decoded
        }
        return readLegacyWordbook()
    }

    private func readLegacyWordbook() -> [WordEntry] {
        guard let raw = try? String(contentsOf: legacyWordbookURL, encoding: .utf8) else { return [] }
        let text = raw.replacingOccurrences(of: "\u{feff}", with: "")
        var rows: [WordEntry] = []
        for line in CSV.rows(text) {
            guard line.count >= 4 else { continue }
            let entry: WordEntry
            if line.count >= 5 {
                entry = WordEntry(time: line[0], text: line[1], ipa: line[2], translation: line[3], lang: line[4])
            } else {
                entry = WordEntry(time: line[0], text: line[1], ipa: line[2], translation: line[3], lang: "")
            }
            rows.append(entry)
        }
        return rows
    }

    func saveWordbook() {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(wordbook) {
            try? data.write(to: wordbookURL)
        }
    }

    private func assignMissingIDs() {
        var used = Set(wordbook.map { $0.id }.filter { !$0.isEmpty })
        var next = 1
        for index in wordbook.indices where wordbook[index].id.isEmpty {
            while used.contains(String(format: "vocab_%06d", next)) { next += 1 }
            let id = String(format: "vocab_%06d", next)
            wordbook[index].id = id
            used.insert(id)
        }
        if used.count > 0 { saveWordbook() }
    }

    func nextEntryID() -> String {
        let maxValue = wordbook.compactMap { entry -> Int? in
            guard entry.id.hasPrefix("vocab_") else { return nil }
            return Int(entry.id.dropFirst(6))
        }.max() ?? 0
        return String(format: "vocab_%06d", maxValue + 1)
    }

    func favoriteEntry(for text: String) -> WordEntry? {
        wordbook.first { $0.text == text }
    }

    func toggleFavorite(text: String, ipa: String, translation: String, lang: String,
                        pos: String = "", example: String = "", context: String = "") -> Bool {
        if let index = wordbook.firstIndex(where: { $0.text == text }) {
            wordbook.remove(at: index)
            saveWordbook()
            return false
        }
        if wordbook.contains(where: { $0.text == text }) { return true }
        wordbook.insert(WordEntry(time: timeFormatter.string(from: Date()),
                                  text: text, ipa: ipa,
                                  translation: translation, lang: lang,
                                  id: nextEntryID(), pos: pos, example: example,
                                  context: context), at: 0)
        saveWordbook()
        return true
    }

    func remove(_ entry: WordEntry) {
        wordbook.removeAll { $0.text == entry.text }
        saveWordbook()
    }

    func update(_ original: WordEntry, with edited: WordEntry) {
        guard let index = wordbook.firstIndex(where: { $0.text == original.text }) else { return }
        var copy = edited
        copy.time = original.time
        wordbook[index] = copy
        saveWordbook()
    }

    // MARK: history

    func addHistory(text: String, translation: String, lang: String, context: String?) {
        let now = timeFormatter.string(from: Date())
        if let index = history.firstIndex(where: { $0.text == text && $0.lang == lang }) {
            var entry = history[index]
            entry.count += 1
            entry.lastTime = now
            if !translation.isEmpty, !entry.meanings.contains(translation) {
                entry.meanings.append(translation)
            }
            if let context, !context.isEmpty {
                entry.context = context
            }
            history[index] = entry
        } else {
            history.insert(HistoryEntry(text: text,
                                        lang: lang,
                                        meanings: translation.isEmpty ? [] : [translation],
                                        count: 1,
                                        firstTime: now,
                                        lastTime: now,
                                        context: context),
                           at: 0)
        }
        if history.count > 500 {
            history = Array(history.prefix(500))
        }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(history) {
            try? data.write(to: historyURL)
        }
    }

    func clearHistory() {
        history.removeAll()
        try? Data("[]".utf8).write(to: historyURL)
    }

    // MARK: log

    func log(_ message: String) {
        let stamp = ISO8601DateFormatter().string(from: Date())
        let line = "[\(stamp)] \(message)\n"
        guard let data = line.data(using: .utf8) else { return }
        if let handle = try? FileHandle(forWritingTo: logURL) {
            handle.seekToEndOfFile()
            handle.write(data)
            try? handle.close()
        } else {
            try? data.write(to: logURL)
        }
    }
}

// MARK: - CSV helpers

enum CSV {
    static func rows(_ text: String) -> [[String]] {
        var result: [[String]] = []
        var field = ""
        var fields: [String] = []
        var quoted = false
        var index = text.startIndex

        func endField() {
            fields.append(field)
            field = ""
        }
        func endRow() {
            endField()
            if fields.contains(where: { !$0.isEmpty }) { result.append(fields) }
            fields = []
        }

        while index < text.endIndex {
            let ch = text[index]
            if quoted {
                if ch == "\"" {
                    let next = text.index(after: index)
                    if next < text.endIndex, text[next] == "\"" {
                        field.append("\"")
                        index = next
                    } else {
                        quoted = false
                    }
                } else {
                    field.append(ch)
                }
            } else if ch.isNewline {
                endRow()
            } else {
                switch ch {
                case "\"": quoted = true
                case ",": endField()
                default: field.append(ch)
                }
            }
            index = text.index(after: index)
        }
        if !field.isEmpty || !fields.isEmpty { endRow() }
        return result
    }

    static func line(_ values: [String]) -> String {
        values.map { value -> String in
            if value.contains(",") || value.contains("\"") || value.contains("\n") {
                return "\"" + value.replacingOccurrences(of: "\"", with: "\"\"") + "\""
            }
            return value
        }.joined(separator: ",")
    }
}

// MARK: - Language detection (heuristic, used when the source cannot detect)

enum Detector {
    private static let frenchWords: Set<String> = ["le", "la", "les", "des", "une", "est", "dans", "pour", "avec", "pas", "que", "qui", "vous", "nous", "être", "c'est", "bonjour", "merci", "très", "plus"]
    private static let englishWords: Set<String> = ["the", "and", "is", "are", "you", "this", "that", "with", "for", "have", "not", "what", "hello", "thanks", "please", "from"]
    private static let spanishWords: Set<String> = ["el", "los", "las", "es", "que", "para", "con", "una", "por", "como", "hola", "gracias", "muy", "pero"]
    private static let germanWords: Set<String> = ["der", "die", "das", "und", "ist", "nicht", "mit", "für", "ein", "eine", "hallo", "danke", "sehr"]

    static func guess(_ text: String) -> String {
        score(text).0
    }

    /// Returns a best-guess language and the strength of the evidence.
    static func score(_ text: String) -> (String, Int) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return ("en", 0) }
        if hasScript(trimmed, in: 0x3040...0x30FF) { return ("ja", 9) }
        if hasScript(trimmed, in: 0xAC00...0xD7AF) { return ("ko", 9) }
        if hasScript(trimmed, in: 0x4E00...0x9FFF) { return ("zh-CN", 9) }
        if hasScript(trimmed, in: 0x0400...0x04FF) { return ("ru", 9) }
        if hasScript(trimmed, in: 0x0600...0x06FF) { return ("ar", 9) }
        if hasScript(trimmed, in: 0x0E00...0x0E7F) { return ("th", 9) }
        if hasScript(trimmed, in: 0x0590...0x05FF) { return ("he", 9) }
        if hasScript(trimmed, in: 0x0900...0x097F) { return ("hi", 9) }
        if hasScript(trimmed, in: 0x0370...0x03FF) { return ("el", 9) }

        let lower = trimmed.lowercased()
        if lower.range(of: "[ñ¿¡]", options: .regularExpression) != nil { return ("es", 6) }
        if lower.range(of: "[äöüß]", options: .regularExpression) != nil { return ("de", 6) }
        if lower.range(of: "[ãõ]", options: .regularExpression) != nil { return ("pt", 6) }
        if lower.range(of: "[éèêàçùœ]", options: .regularExpression) != nil { return ("fr", 6) }

        let words = lower.split { !$0.isLetter }.map(String.init)
        guard !words.isEmpty else { return ("en", 0) }
        let scores: [(String, Int)] = [
            ("fr", words.filter { frenchWords.contains($0) }.count),
            ("en", words.filter { englishWords.contains($0) }.count),
            ("es", words.filter { spanishWords.contains($0) }.count),
            ("de", words.filter { germanWords.contains($0) }.count),
        ]
        let best = scores.max { $0.1 < $1.1 }
        if let best, best.1 > 0 { return (best.0, best.1) }
        return ("en", 0)
    }

    private static func hasScript(_ text: String, in range: ClosedRange<UInt32>) -> Bool {
        for scalar in text.unicodeScalars where range.contains(scalar.value) { return true }
        return false
    }
}

// MARK: - Speech

final class Speech {
    static let shared = Speech()
    private let synthesizer = AVSpeechSynthesizer()

    private static let voices: [String: String] = [
        "zh-CN": "zh-CN", "zh-TW": "zh-TW", "en": "en-US", "fr": "fr-FR",
        "es": "es-ES", "de": "de-DE", "ru": "ru-RU", "ar": "ar-SA",
        "ja": "ja-JP", "ko": "ko-KR", "it": "it-IT", "pt": "pt-PT",
        "nl": "nl-NL", "pl": "pl-PL", "tr": "tr-TR", "uk": "uk-UA",
        "vi": "vi-VN", "th": "th-TH", "id": "id-ID", "hi": "hi-IN",
        "el": "el-GR", "he": "he-IL", "fa": "fa-IR", "cs": "cs-CZ",
        "sv": "sv-SE", "da": "da-DK", "fi": "fi-FI", "no": "nb-NO",
        "hu": "hu-HU", "ro": "ro-RO", "sk": "sk-SK", "bg": "bg-BG",
    ]

    func speak(_ text: String, language: String) {
        guard !text.isEmpty else { return }
        synthesizer.stopSpeaking(at: .immediate)
        let utterance = AVSpeechUtterance(string: text)
        let code = Self.voices[LanguageCatalog.normalize(language)] ?? "en-US"
        utterance.voice = AVSpeechSynthesisVoice(language: code)
        utterance.rate = 0.48
        synthesizer.speak(utterance)
    }
}
