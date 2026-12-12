import Foundation
import AppKit

/// Headless checks used by build verification: localization, detection,
/// translation pipeline, IPA lookup and CSV round-trip.
enum SelfTest {
    static func run() {
        print("== 沃得易 macOS selftest ==")
        L10n.shared.load(setting: "zh-CN")
        print("l10n zh:", L("popup.speak"), "| en:", {
            L10n.shared.load(setting: "en")
            let value = L("popup.speak")
            L10n.shared.load(setting: "zh-CN")
            return value
        }())

        LanguageCatalog.load()
        print("languages:", LanguageCatalog.all.count)
        print("detect fr:", Detector.guess("bonjour tout le monde"))
        print("detect en:", Detector.guess("hello world"))
        print("detect zh:", Detector.guess("你好世界"))
        print("display fr:", LanguageCatalog.displayName(for: "fr"))

        let optionCombo = Trigger.combo(from: NSEvent.ModifierFlags([.option]), key: "f8")
        print("option+f8 combo:", optionCombo ?? "nil", "->", Trigger.prettyKey(optionCombo ?? ""))
        print("keycode 46 is:", KeyNames.name(for: 46) ?? "nil",
              "| 45:", KeyNames.name(for: 45) ?? "nil")
        print("ctrl+alt+space:", Trigger.combo(ctrl: true, alt: true, shift: false, cmd: false, key: "space") ?? "nil")

        let semaphore = DispatchSemaphore(value: 0)
        var translated = false
        TranslationService.shared.translate(text: "bonjour",
                                            target: "zh-CN",
                                            preferred: "auto") { result in
            switch result {
            case .success(let value):
                translated = true
                print("translate: \(value.text) -> \(value.translation) [\(value.detected), \(value.provider)]")
            case .failure(let error):
                print("translate failed:", error.localizedDescription)
            }
            semaphore.signal()
        }
        _ = semaphore.wait(timeout: .now() + 25)

        let ipaSemaphore = DispatchSemaphore(value: 0)
        TranslationService.shared.frenchIPA(for: "bonjour") { ipa in
            print("ipa:", ipa ?? "nil")
            ipaSemaphore.signal()
        }
        _ = ipaSemaphore.wait(timeout: .now() + 15)

        let sample = [WordEntry(time: "2026-01-01 10:00:00", text: "bonjour",
                                ipa: "/bɔ̃.ʒuʁ/", translation: "你好", lang: "fr")]
        let csv = "时间,原文,音标,译文,语言\r\n" + sample.map {
            CSV.line([$0.time, $0.text, $0.ipa, $0.translation, $0.lang])
        }.joined() + "\r\n"
        let parsed = CSV.rows(csv)
        print("csv roundtrip:", parsed.count == 2, parsed.last ?? [])

        let dictSemaphore = DispatchSemaphore(value: 0)
        TranslationService.shared.dictionaryGroups(text: "bank", target: "zh-CN") { groups in
            print("dict groups:", groups.map { "\($0.partOfSpeech): \($0.terms.prefix(4))" })
            dictSemaphore.signal()
        }
        _ = dictSemaphore.wait(timeout: .now() + 15)

        let frSemaphore = DispatchSemaphore(value: 0)
        TranslationService.shared.dictionaryGroups(text: "banque", target: "zh-CN") { groups in
            print("fr groups:", groups.map { "\($0.partOfSpeech): \($0.terms.prefix(3))" })
            frSemaphore.signal()
        }
        _ = frSemaphore.wait(timeout: .now() + 15)

        let pivotSemaphore = DispatchSemaphore(value: 0)
        TranslationService.shared.translate(text: "banque", target: "en", preferred: "google") { result in
            guard case .success(let value) = result else { pivotSemaphore.signal(); return }
            print("pivot banque ->", value.translation)
            TranslationService.shared.dictionaryGroups(text: value.translation, target: "zh-CN") { groups in
                print("pivot groups:", groups.map { "\($0.partOfSpeech): \($0.terms.prefix(3))" })
                pivotSemaphore.signal()
            }
        }
        _ = pivotSemaphore.wait(timeout: .now() + 20)

        let zhPivotSemaphore = DispatchSemaphore(value: 0)
        TranslationService.shared.translate(text: "banque", target: "zh-CN", preferred: "google") { zh in
            guard case .success(let zhValue) = zh else { zhPivotSemaphore.signal(); return }
            TranslationService.shared.translate(text: zhValue.translation, target: "en", preferred: "google") { en in
                guard case .success(let enValue) = en else { zhPivotSemaphore.signal(); return }
                TranslationService.shared.dictionaryGroups(text: enValue.translation, target: "zh-CN") { groups in
                    print("zh pivot:", zhValue.translation, "->", enValue.translation,
                          "groups:", groups.map { "\($0.partOfSpeech): \($0.terms.prefix(3))" })
                    zhPivotSemaphore.signal()
                }
            }
        }
        _ = zhPivotSemaphore.wait(timeout: .now() + 25)

        let contextSemaphore = DispatchSemaphore(value: 0)
        let sentence = "I sat on the river bank and watched the water."
        TranslationService.shared.translate(text: sentence, target: "zh-CN", preferred: "auto") { result in
            guard case .success(let value) = result else { contextSemaphore.signal(); return }
            print("context sentence:", value.translation)
            TranslationService.shared.dictionaryGroups(text: "bank", target: "zh-CN") { groups in
                let candidates = groups.flatMap { $0.terms }.sorted { $0.count > $1.count }
                let picked = candidates.first { !$0.isEmpty && value.translation.contains($0) }
                print("context pick for bank:", picked ?? "none")
                contextSemaphore.signal()
            }
        }
        _ = contextSemaphore.wait(timeout: .now() + 20)

        print("data dir:", Store.shared.dataDir.path)
        print("translate ok:", translated)
        exit(translated ? 0 : 1)
    }
}
