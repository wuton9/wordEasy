import Foundation

// MARK: - Translation model

struct DictionaryGroup {
    let partOfSpeech: String
    let terms: [String]
}

struct TranslationResult {
    var text: String
    var translation: String
    var detected: String
    var provider: String
    var ipa: String?
    var context: String? = nil
    var contextTranslation: String? = nil
    var senses: [Sense] = []
    var groups: [DictionaryGroup] = []
    var contextAdjusted: Bool = false
}

enum TranslationError: LocalizedError {
    case emptyText
    case tooLong
    case rateLimited
    case network(String)

    var errorDescription: String? {
        switch self {
        case .emptyText: return "empty"
        case .tooLong: return "too long"
        case .rateLimited: return "rate limited"
        case .network(let message): return message
        }
    }
}

// MARK: - Service

final class TranslationService {
    static let shared = TranslationService()

    static let orderedProviders = ["google", "google_alt", "mymemory"]
    static let providerNames: [String: String] = [
        "google": "Google",
        "google_alt": "Google (alt)",
        "mymemory": "MyMemory",
    ]

    private let session: URLSession
    private let userAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Safari/605.1.15"

    private init() {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 9
        configuration.timeoutIntervalForResource = 12
        configuration.httpAdditionalHeaders = ["Accept-Language": "en-US,en;q=0.9"]
        session = URLSession(configuration: configuration)
    }

    func orderedProviders(preferred: String) -> [String] {
        let latency = Store.shared.config.translationLatency
        if preferred != "auto", Self.orderedProviders.contains(preferred) {
            return [preferred] + Self.orderedProviders.filter { $0 != preferred }
        }
        return Self.orderedProviders.sorted { lhs, rhs in
            (latency[lhs] ?? 99) < (latency[rhs] ?? 99)
        }
    }

    func translate(text rawText: String,
                   target: String,
                   preferred: String,
                   source: String = "auto",
                   completion: @escaping (Result<TranslationResult, Error>) -> Void) {
        let text = rawText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else {
            completion(.failure(TranslationError.emptyText))
            return
        }
        guard text.count <= Store.shared.config.maxChars else {
            completion(.failure(TranslationError.tooLong))
            return
        }
        let providers = orderedProviders(preferred: preferred)
        attempt(providers: providers, index: 0, text: text, target: target,
                source: source, lastError: nil, completion: completion)
    }

    private func attempt(providers: [String], index: Int, text: String, target: String,
                         source: String,
                         lastError: Error?,
                         completion: @escaping (Result<TranslationResult, Error>) -> Void) {
        guard index < providers.count else {
            completion(.failure(lastError ?? TranslationError.network("all providers failed")))
            return
        }
        let provider = providers[index]
        let handler: (Result<TranslationResult, Error>) -> Void = { [weak self] result in
            switch result {
            case .success:
                completion(result)
            case .failure(let error):
                self?.attempt(providers: providers, index: index + 1, text: text,
                              target: target, source: source, lastError: error, completion: completion)
            }
        }

        switch provider {
        case "google":
            googleTranslate(text: text, target: target, source: source,
                            endpoint: "https://clients5.google.com/translate_a/single",
                            provider: "google", completion: handler)
        case "google_alt":
            googleTranslate(text: text, target: target, source: source,
                            endpoint: "https://translate.googleapis.com/translate_a/single",
                            provider: "google_alt", completion: handler)
        case "mymemory":
            myMemoryTranslate(text: text, target: target, source: source, completion: handler)
        default:
            handler(.failure(TranslationError.network("unknown provider")))
        }
    }

    // MARK: Google

    private func googleTranslate(text: String, target: String, source: String, endpoint: String,
                                 provider: String,
                                 completion: @escaping (Result<TranslationResult, Error>) -> Void) {
        guard var components = URLComponents(string: endpoint) else {
            completion(.failure(TranslationError.network("bad url")))
            return
        }
        components.queryItems = [
            URLQueryItem(name: "client", value: "gtx"),
            URLQueryItem(name: "sl", value: source),
            URLQueryItem(name: "tl", value: target),
            URLQueryItem(name: "dt", value: "t"),
            URLQueryItem(name: "q", value: text),
        ]
        guard let url = components.url else {
            completion(.failure(TranslationError.network("bad url")))
            return
        }

        var request = URLRequest(url: url)
        request.setValue(userAgent, forHTTPHeaderField: "User-Agent")

        session.dataTask(with: request) { data, response, error in
            if let error {
                completion(.failure(TranslationError.network(error.localizedDescription)))
                return
            }
            guard let http = response as? HTTPURLResponse else {
                completion(.failure(TranslationError.network("no response")))
                return
            }
            if http.statusCode == 429 {
                completion(.failure(TranslationError.rateLimited))
                return
            }
            guard http.statusCode == 200, let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [Any] else {
                completion(.failure(TranslationError.network("HTTP \(http.statusCode)")))
                return
            }
            var translated = ""
            if let segments = root.first as? [Any] {
                for segment in segments {
                    if let parts = segment as? [Any], let piece = parts.first as? String {
                        translated += piece
                    }
                }
            }
            let rawDetected = (root.count > 2 ? root[2] as? String : nil) ?? Detector.guess(text)
            let detected = Self.refineDetected(text, remote: rawDetected)
            guard !translated.isEmpty else {
                completion(.failure(TranslationError.network("empty translation")))
                return
            }
            completion(.success(TranslationResult(text: text, translation: translated,
                                                  detected: detected, provider: provider, ipa: nil)))
        }.resume()
    }

    // MARK: MyMemory

    private func myMemoryTranslate(text: String, target: String, source: String,
                                   completion: @escaping (Result<TranslationResult, Error>) -> Void) {
        let sourceLang = source != "auto" ? source : Detector.guess(text)
        let pair = "\(sourceLang)|\(target)"
        guard var components = URLComponents(string: "https://api.mymemory.translated.net/get") else {
            completion(.failure(TranslationError.network("bad url")))
            return
        }
        components.queryItems = [
            URLQueryItem(name: "q", value: String(text.prefix(480))),
            URLQueryItem(name: "langpair", value: pair),
        ]
        guard let url = components.url else {
            completion(.failure(TranslationError.network("bad url")))
            return
        }
        var request = URLRequest(url: url)
        request.setValue(userAgent, forHTTPHeaderField: "User-Agent")

        session.dataTask(with: request) { data, response, error in
            if let error {
                completion(.failure(TranslationError.network(error.localizedDescription)))
                return
            }
            guard let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let responseData = root["responseData"] as? [String: Any],
                  let raw = responseData["translatedText"] as? String else {
                completion(.failure(TranslationError.network("bad response")))
                return
            }
            let status = root["responseStatus"] as? Int ?? 0
            let translated = Self.unescapeHTML(raw)
            let lowered = translated.lowercased()
            let invalid = ["please select two distinct languages",
                           "invalid language pair",
                           "query length limit",
                           "mymemory warning",
                           "no translation found"]
            guard status == 200,
                  !translated.isEmpty,
                  !invalid.contains(where: { lowered.contains($0) }) else {
                completion(.failure(TranslationError.network("invalid mymemory response")))
                return
            }
            completion(.success(TranslationResult(text: text, translation: translated,
                                                  detected: sourceLang, provider: "mymemory", ipa: nil)))
        }.resume()
    }

    /// Google occasionally mis-detects short Latin words (e.g. "bonjour" -> en).
    /// Cross-check short phrases with the local heuristic when it has evidence.
    private static func refineDetected(_ text: String, remote: String) -> String {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        let wordCount = trimmed.split(whereSeparator: { $0.isWhitespace }).count
        guard wordCount <= 4 else { return remote }
        let (guess, strength) = Detector.score(trimmed)
        guard strength >= 1 else { return remote }
        let normalizedRemote = LanguageCatalog.normalize(remote)
        let normalizedGuess = LanguageCatalog.normalize(guess)
        if normalizedGuess != normalizedRemote { return guess }
        return remote
    }

    private static func unescapeHTML(_ value: String) -> String {
        var text = value
        let entities = ["&quot;": "\"", "&#39;": "'", "&apos;": "'", "&amp;": "&",
                        "&lt;": "<", "&gt;": ">", "&nbsp;": " "]
        for (entity, replacement) in entities {
            text = text.replacingOccurrences(of: entity, with: replacement)
        }
        return text
    }

    // MARK: Dictionary candidates (Google)

    /// Returns dictionary groups (part of speech + candidate translations) for a
    /// word, used both for the dictionary section and for context disambiguation.
    func dictionaryGroups(text: String, target: String,
                          completion: @escaping ([DictionaryGroup]) -> Void) {
        let word = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard word.count > 0, word.count <= 40, !word.contains("\n") else {
            completion([])
            return
        }
        guard var components = URLComponents(string: "https://translate.googleapis.com/translate_a/single") else {
            completion([])
            return
        }
        components.queryItems = [
            URLQueryItem(name: "client", value: "gtx"),
            URLQueryItem(name: "sl", value: "auto"),
            URLQueryItem(name: "tl", value: target),
            URLQueryItem(name: "dt", value: "t"),
            URLQueryItem(name: "dt", value: "bd"),
            URLQueryItem(name: "q", value: word),
        ]
        guard let url = components.url else {
            completion([])
            return
        }
        var request = URLRequest(url: url)
        request.setValue(userAgent, forHTTPHeaderField: "User-Agent")

        session.dataTask(with: request) { data, _, _ in
            guard let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [Any],
                  root.count > 1,
                  let dictionary = root[1] as? [Any] else {
                completion([])
                return
            }
            var groups: [DictionaryGroup] = []
            for item in dictionary {
                guard let group = item as? [Any], group.count >= 2,
                      let part = group[0] as? String,
                      let rawTerms = group[1] as? [String] else { continue }
                let terms = rawTerms.filter { !$0.isEmpty && $0.count <= 24 }
                if !terms.isEmpty {
                    groups.append(DictionaryGroup(partOfSpeech: part,
                                                  terms: Array(terms.prefix(6))))
                }
                if groups.count >= 4 { break }
            }
            completion(groups)
        }.resume()
    }

    // MARK: Latency test

    func testLatency(target: String,
                     completion: @escaping ([String: Double]) -> Void) {
        let group = DispatchGroup()
        let lock = NSLock()
        var results: [String: Double] = [:]

        for provider in Self.orderedProviders {
            group.enter()
            let started = Date()
            let finish: (Bool) -> Void = { ok in
                lock.lock()
                results[provider] = ok ? Date().timeIntervalSince(started) : 99
                lock.unlock()
                group.leave()
            }
            switch provider {
            case "google":
                googleTranslate(text: "hello", target: target, source: "auto",
                                endpoint: "https://clients5.google.com/translate_a/single",
                                provider: "google") { result in
                    if case .success = result { finish(true) } else { finish(false) }
                }
            case "google_alt":
                googleTranslate(text: "hello", target: target, source: "auto",
                                endpoint: "https://translate.googleapis.com/translate_a/single",
                                provider: "google_alt") { result in
                    if case .success = result { finish(true) } else { finish(false) }
                }
            default:
                myMemoryTranslate(text: "hello", target: target, source: "auto") { result in
                    if case .success = result { finish(true) } else { finish(false) }
                }
            }
        }

        group.notify(queue: .main) { completion(results) }
    }

    // MARK: IPA (English dictionary)

    func englishIPA(for text: String, completion: @escaping (String?) -> Void) {
        let word = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !word.isEmpty, word.count <= 40, !word.contains(" ") else {
            completion(nil)
            return
        }
        guard let encoded = word.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed),
              let url = URL(string: "https://api.dictionaryapi.dev/api/v2/entries/en/\(encoded)") else {
            completion(nil)
            return
        }
        var request = URLRequest(url: url)
        request.setValue(userAgent, forHTTPHeaderField: "User-Agent")
        session.dataTask(with: request) { data, _, _ in
            guard let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]],
                  let first = root.first else {
                completion(nil)
                return
            }
            if let phonetic = first["phonetic"] as? String, !phonetic.isEmpty {
                completion(phonetic.hasPrefix("/") ? phonetic : "/\(phonetic)/")
                return
            }
            if let phonetics = first["phonetics"] as? [[String: Any]] {
                for item in phonetics {
                    if let value = item["text"] as? String, !value.isEmpty {
                        completion(value.hasPrefix("/") ? value : "/\(value)/")
                        return
                    }
                }
            }
            completion(nil)
        }.resume()
    }

    // MARK: IPA (French Wiktionary)

    func frenchIPA(for text: String, completion: @escaping (String?) -> Void) {
        let word = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !word.isEmpty, word.count <= 48, !word.contains(" ") else {
            completion(nil)
            return
        }
        var allowed = CharacterSet.letters
        allowed.insert(charactersIn: "àâäéèêëîïôöùûüÿçœæ'-")
        guard word.unicodeScalars.allSatisfy({ allowed.contains($0) }) else {
            completion(nil)
            return
        }
        var components = URLComponents(string: "https://fr.wiktionary.org/w/api.php")!
        components.queryItems = [
            URLQueryItem(name: "action", value: "parse"),
            URLQueryItem(name: "page", value: word),
            URLQueryItem(name: "prop", value: "wikitext"),
            URLQueryItem(name: "format", value: "json"),
            URLQueryItem(name: "formatversion", value: "2"),
            URLQueryItem(name: "redirects", value: "1"),
        ]
        guard let url = components.url else {
            completion(nil)
            return
        }
        var request = URLRequest(url: url)
        request.setValue(userAgent, forHTTPHeaderField: "User-Agent")

        session.dataTask(with: request) { data, _, _ in
            guard let data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let parse = root["parse"] as? [String: Any],
                  let wikitext = parse["wikitext"] as? String else {
                completion(nil)
                return
            }
            let patterns = [
                "\\{\\{\\s*(?:pron|API|prononciation)\\s*\\|([^}|]+)",
                "\\{\\{\\s*phon\\s*\\|([^}|]+)",
            ]
            for pattern in patterns {
                guard let regex = try? NSRegularExpression(pattern: pattern) else { continue }
                let ns = wikitext as NSString
                if let match = regex.firstMatch(in: wikitext, range: NSRange(location: 0, length: ns.length)),
                   match.numberOfRanges > 1 {
                    var value = ns.substring(with: match.range(at: 1))
                    value = value.replacingOccurrences(of: "[[", with: "")
                        .replacingOccurrences(of: "]]", with: "")
                        .replacingOccurrences(of: "{{", with: "")
                        .replacingOccurrences(of: "}}", with: "")
                        .trimmingCharacters(in: .whitespacesAndNewlines)
                    if value.contains("=") {
                        value = value.components(separatedBy: "=").last?
                            .trimmingCharacters(in: .whitespacesAndNewlines) ?? value
                    }
                    if !value.isEmpty {
                        completion("/" + value + "/")
                        return
                    }
                }
            }
            completion(nil)
        }.resume()
    }
}
