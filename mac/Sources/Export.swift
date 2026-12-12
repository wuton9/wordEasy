import AppKit
import PDFKit
import CryptoKit
import SQLite3

enum ExportFormat {
    case csv, apkg, pdf
}

enum ExportError: LocalizedError {
    case failed(String)
    var errorDescription: String? {
        switch self {
        case .failed(let message): return message
        }
    }
}

enum Exporter {
    // MARK: - CSV

    static func csvData(_ entries: [WordEntry]) -> Data {
        let header = ["entry_id", "word", "phonetic", "part_of_speech", "definition",
                      "example_sentence", "example_translation", "original_context",
                      "source", "date_added", "mastery", "tags"]
        var lines: [String] = []
        lines.append(header.joined(separator: ","))
        for entry in entries {
            let row = [
                entry.id,
                entry.text,
                entry.ipa,
                entry.pos,
                entry.translation,
                entry.example,
                entry.exampleTranslation,
                entry.context,
                entry.source,
                dateOnly(entry.time),
                entry.mastery.isEmpty ? "Learning" : entry.mastery,
                entry.tags.joined(separator: ";")
            ]
            lines.append(row.map(csvField).joined(separator: ","))
        }
        let body = lines.joined(separator: "\r\n") + "\r\n"
        var data = Data([0xEF, 0xBB, 0xBF])
        data.append(body.data(using: .utf8) ?? Data())
        return data
    }

    private static func csvField(_ raw: String) -> String {
        var value = raw.replacingOccurrences(of: "\r\n", with: "\n")
        if let first = value.first, "=+-@".contains(first) {
            value = "'" + value
        }
        if value.contains(",") || value.contains("\"") || value.contains("\n") {
            value = "\"" + value.replacingOccurrences(of: "\"", with: "\"\"") + "\""
        }
        return value
    }

    private static func dateOnly(_ time: String) -> String {
        let trimmed = time.trimmingCharacters(in: .whitespaces)
        if trimmed.count >= 10 {
            return String(trimmed.prefix(10))
        }
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd"
        return formatter.string(from: Date())
    }

    // MARK: - APKG

    static func writeAPKG(_ entries: [WordEntry], to url: URL) throws {
        let temp = FileManager.default.temporaryDirectory
            .appendingPathComponent("wodeyi-apkg-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: temp, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: temp) }

        let dbURL = temp.appendingPathComponent("collection.anki2")
        var db: OpaquePointer?
        guard sqlite3_open(dbURL.path, &db) == SQLITE_OK, let db else {
            throw ExportError.failed("无法创建 Anki 数据库")
        }
        defer { sqlite3_close(db) }

        exec(db, schema)
        let now = Int(Date().timeIntervalSince1970)
        let modelId = now * 1000
        let model: [String: Any] = [
            "id": modelId, "name": "WordEasy", "type": 0, "mod": now, "usn": 0,
            "sortf": 0, "did": 1,
            "tmpls": [[
                "name": "Card 1", "ord": 0,
                "qfmt": "<div class=word>{{Word}}</div><div class=phonetic>{{Phonetic}}</div>",
                "afmt": "{{FrontSide}}<hr id=answer><div class=def>{{Definition}}</div><div class=example>{{Example}}</div><div class=context>{{Context}}</div>",
                "bqfmt": "", "bafmt": "", "did": NSNull()
            ]],
            "flds": [
                ["name": "Word", "ord": 0, "sticky": false, "rtl": false, "font": "Arial", "size": 20],
                ["name": "Phonetic", "ord": 1, "sticky": false, "rtl": false, "font": "Arial", "size": 20],
                ["name": "Definition", "ord": 2, "sticky": false, "rtl": false, "font": "Arial", "size": 20],
                ["name": "Example", "ord": 3, "sticky": false, "rtl": false, "font": "Arial", "size": 20],
                ["name": "Context", "ord": 4, "sticky": false, "rtl": false, "font": "Arial", "size": 20]
            ],
            "css": ".card{font-family:Arial;font-size:20px;text-align:left;color:#222}.word{font-size:26px;font-weight:bold}.phonetic{color:#888}.def{margin-top:8px}.example{color:#666;font-size:16px}.context{color:#999;font-size:14px;margin-top:6px}",
            "latexPre": "\\documentclass[12pt]{article}\\special{papersize=3in,5in}\\usepackage[utf8]{inputenc}\\usepackage{amssymb,amsmath}\\pagestyle{empty}\\setlength{\\parindent}{0in}\\begin{document}",
            "latexPost": "\\end{document}",
            "tags": [], "vers": []
        ]
        let decks: [String: Any] = [
            "1": ["id": 1, "name": "沃得易", "desc": "", "mod": now, "usn": 0,
                  "collapsed": false, "browserCollapsed": false,
                  "newToday": [0, 0], "revToday": [0, 0], "lrnToday": [0, 0], "timeToday": [0, 0],
                  "dyn": 0, "conf": 1, "extendNew": 10, "extendRev": 50]
        ]
        let dconf: [String: Any] = [
            "1": ["id": 1, "name": "Default", "mod": 0, "usn": 0, "maxTaken": 60,
                  "autoplay": true, "timer": 0, "replayq": true, "dyn": false,
                  "new": ["delays": [1, 10], "ints": [1, 4, 7], "initialFactor": 2500,
                          "order": 1, "perDay": 20, "bury": true],
                  "rev": ["perDay": 200, "ease4": 1.3, "fuzz": 0.05, "minSpace": 1,
                          "ivlFct": 1, "maxIvl": 36500, "bury": true, "hardFactor": 1.2],
                  "lapse": ["delays": [10], "mult": 0, "minInt": 1, "leechFails": 8, "leechAction": 0]]
        ]

        let conf = "{}"
        let modelsJSON = json([String: Any](dictionaryLiteral: (String(modelId), model)))
        let decksJSON = json(decks)
        let dconfJSON = json(dconf)

        let insertCol = "INSERT INTO col VALUES (1,?,?,?,11,0,0,0,?,?,?,?,?)"
        var statement: OpaquePointer?
        sqlite3_prepare_v2(db, insertCol, -1, &statement, nil)
        sqlite3_bind_int64(statement, 1, Int64(now))
        sqlite3_bind_int64(statement, 2, Int64(now))
        sqlite3_bind_int64(statement, 3, Int64(now))
        bindText(statement, 4, conf)
        bindText(statement, 5, modelsJSON)
        bindText(statement, 6, decksJSON)
        bindText(statement, 7, dconfJSON)
        bindText(statement, 8, "{}")
        sqlite3_step(statement)
        sqlite3_finalize(statement)

        let insertNote = "INSERT INTO notes VALUES (?,?,?,?,0,?,?,?,0,0,'')"
        let insertCard = "INSERT INTO cards VALUES (?,?,1,0,?,0,0,0,?,0,0,0,0,0,0,0,0,'')"
        for (index, entry) in entries.enumerated() {
            let noteId = Int64(now * 1000 + index)
            let fields = [entry.text, entry.ipa, entry.translation,
                          exampleText(entry), entry.context].joined(separator: "\u{1f}")
            var noteStatement: OpaquePointer?
            sqlite3_prepare_v2(db, insertNote, -1, &noteStatement, nil)
            sqlite3_bind_int64(noteStatement, 1, noteId)
            bindText(noteStatement, 2, UUID().uuidString)
            sqlite3_bind_int64(noteStatement, 3, Int64(modelId))
            sqlite3_bind_int64(noteStatement, 4, Int64(now))
            bindText(noteStatement, 5, " ")
            bindText(noteStatement, 6, fields)
            bindText(noteStatement, 7, entry.text)
            sqlite3_bind_int(noteStatement, 8, Int32(checksum(entry.text)))
            sqlite3_step(noteStatement)
            sqlite3_finalize(noteStatement)

            var cardStatement: OpaquePointer?
            sqlite3_prepare_v2(db, insertCard, -1, &cardStatement, nil)
            sqlite3_bind_int64(cardStatement, 1, noteId)
            sqlite3_bind_int64(cardStatement, 2, noteId)
            sqlite3_bind_int64(cardStatement, 3, Int64(now))
            sqlite3_bind_int(cardStatement, 4, Int32(index + 1))
            sqlite3_step(cardStatement)
            sqlite3_finalize(cardStatement)
        }

        let mediaURL = temp.appendingPathComponent("media")
        try "{}".data(using: .utf8)?.write(to: mediaURL)

        try? FileManager.default.removeItem(at: url)
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        process.arguments = ["-j", "-q", url.path, dbURL.path, mediaURL.path]
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else {
            throw ExportError.failed("打包 APKG 失败")
        }
    }

    private static func exampleText(_ entry: WordEntry) -> String {
        var parts: [String] = []
        if !entry.example.isEmpty { parts.append(entry.example) }
        if !entry.exampleTranslation.isEmpty { parts.append(entry.exampleTranslation) }
        return parts.joined(separator: " — ")
    }

    private static func checksum(_ text: String) -> Int {
        let digest = Insecure.SHA1.hash(data: Data(text.utf8))
        var value: UInt32 = 0
        for byte in digest.prefix(4) {
            value = (value << 8) | UInt32(byte)
        }
        return Int(value & 0x7FFF_FFFF)
    }

    private static func bindText(_ statement: OpaquePointer?, _ index: Int32, _ value: String) {
        sqlite3_bind_text(statement, index, (value as NSString).utf8String, -1,
                          unsafeBitCast(-1, to: sqlite3_destructor_type.self))
    }

    private static func json(_ value: Any) -> String {
        guard let data = try? JSONSerialization.data(withJSONObject: value, options: [.sortedKeys]),
              let text = String(data: data, encoding: .utf8) else { return "{}" }
        return text
    }

    private static func exec(_ db: OpaquePointer?, _ sql: String) {
        var error: UnsafeMutablePointer<CChar>?
        sqlite3_exec(db, sql, nil, nil, &error)
        if let error { sqlite3_free(error) }
    }

    private static let schema = """
    CREATE TABLE col (id integer primary key, crt integer not null, mod integer not null, scm integer not null, ver integer not null, dty integer not null, usn integer not null, ls integer not null, conf text not null, models text not null, decks text not null, dconf text not null, tags text not null);
    CREATE TABLE notes (id integer primary key, guid text not null, mid integer not null, mod integer not null, usn integer not null, tags text not null, flds text not null, sfld integer not null, csum integer not null, flags integer not null, data text not null);
    CREATE TABLE cards (id integer primary key, nid integer not null, did integer not null, ord integer not null, mod integer not null, usn integer not null, type integer not null, queue integer not null, due integer not null, ivl integer not null, factor integer not null, reps integer not null, lapses integer not null, left integer not null, odue integer not null, odid integer not null, flags integer not null, data text not null);
    CREATE TABLE revlog (id integer primary key, cid integer not null, usn integer not null, ease integer not null, ivl integer not null, lastIvl integer not null, factor integer not null, time integer not null, type integer not null);
    CREATE TABLE graves (usn integer not null, oid integer not null, type integer not null);
    CREATE INDEX ix_notes_usn on notes (usn);
    CREATE INDEX ix_cards_usn on cards (usn);
    CREATE INDEX ix_revlog_usn on revlog (usn);
    CREATE INDEX ix_cards_nid on cards (nid);
    CREATE INDEX ix_cards_sched on cards (did, queue, due);
    CREATE INDEX ix_revlog_cid on revlog (cid);
    CREATE INDEX ix_notes_csum on notes (csum);
    """

    // MARK: - PDF

    static func writePDF(_ entries: [WordEntry], to url: URL) throws {
        let pageSize = CGSize(width: 595, height: 842)
        let document = PDFDocument()
        var index = 0
        var pageNumber = 1
        let perPage = 9
        repeat {
            let slice = Array(entries[index..<min(entries.count, index + perPage)])
            let view = WordListPageView(frame: CGRect(origin: .zero, size: pageSize),
                                        entries: slice, pageNumber: pageNumber,
                                        total: entries.count)
            let data = view.dataWithPDF(inside: view.bounds)
            if let pageDocument = PDFDocument(data: data),
               let page = pageDocument.page(at: 0) {
                document.insert(page, at: document.pageCount)
            }
            index += max(1, slice.count)
            pageNumber += 1
        } while index < entries.count
        guard document.write(to: url) else {
            throw ExportError.failed("写入 PDF 失败")
        }
    }
}

final class WordListPageView: NSView {
    private let entries: [WordEntry]
    private let pageNumber: Int
    private let total: Int

    init(frame: NSRect, entries: [WordEntry], pageNumber: Int, total: Int) {
        self.entries = entries
        self.pageNumber = pageNumber
        self.total = total
        super.init(frame: frame)
    }

    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.setFill()
        bounds.fill()

        let title = "沃得易 单词本"
        title.draw(at: NSPoint(x: 40, y: 36), withAttributes: [
            .font: NSFont.systemFont(ofSize: 20, weight: .bold),
            .foregroundColor: NSColor.black
        ])
        let subtitle = "共 \(total) 个词条 · 第 \(pageNumber) 页"
        subtitle.draw(at: NSPoint(x: 40, y: 64), withAttributes: [
            .font: NSFont.systemFont(ofSize: 9),
            .foregroundColor: NSColor.gray
        ])

        var y: CGFloat = 92
        for entry in entries {
            let word = entry.text
            let phonetic = entry.ipa
            let combined = NSMutableAttributedString()
            combined.append(NSAttributedString(string: word, attributes: [
                .font: NSFont.systemFont(ofSize: 15, weight: .semibold),
                .foregroundColor: NSColor.black
            ]))
            if !phonetic.isEmpty {
                combined.append(NSAttributedString(string: "  " + phonetic, attributes: [
                    .font: NSFont.systemFont(ofSize: 10),
                    .foregroundColor: NSColor.gray
                ]))
            }
            combined.draw(in: NSRect(x: 40, y: y, width: 515, height: 20))
            y += 20

            let definition = entry.pos.isEmpty ? entry.translation : "\(entry.pos)  \(entry.translation)"
            definition.draw(in: NSRect(x: 40, y: y, width: 515, height: 34), withAttributes: [
                .font: NSFont.systemFont(ofSize: 11.5),
                .foregroundColor: NSColor.darkGray
            ])
            y += 30

            if !entry.example.isEmpty {
                ("例：" + entry.example).draw(in: NSRect(x: 40, y: y, width: 515, height: 16), withAttributes: [
                    .font: NSFont.systemFont(ofSize: 9.5),
                    .foregroundColor: NSColor.gray
                ])
                y += 16
            }
            y += 14
            NSColor(white: 0.9, alpha: 1).setFill()
            NSRect(x: 40, y: y - 6, width: 515, height: 0.5).fill()
            y += 6
        }
    }
}
