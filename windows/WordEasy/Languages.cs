using System;
using System.Collections.Generic;

namespace WordEasy
{
    public sealed class TargetLanguage
    {
        public string Code { get; init; }
        public string Chinese { get; init; }
        public string English { get; init; }
        public override string ToString() => L10n.IsChinese ? Chinese : English;
    }

    public static class Languages
    {
        public static readonly List<TargetLanguage> All = new()
        {
            new() { Code = "zh-CN", Chinese = "简体中文", English = "Chinese (Simplified)" },
            new() { Code = "zh-TW", Chinese = "繁体中文", English = "Chinese (Traditional)" },
            new() { Code = "en", Chinese = "英语", English = "English" },
            new() { Code = "fr", Chinese = "法语", English = "French" },
            new() { Code = "de", Chinese = "德语", English = "German" },
            new() { Code = "es", Chinese = "西班牙语", English = "Spanish" },
            new() { Code = "ru", Chinese = "俄语", English = "Russian" },
            new() { Code = "ja", Chinese = "日语", English = "Japanese" },
            new() { Code = "ko", Chinese = "韩语", English = "Korean" },
            new() { Code = "ar", Chinese = "阿拉伯语", English = "Arabic" },
            new() { Code = "it", Chinese = "意大利语", English = "Italian" },
            new() { Code = "pt", Chinese = "葡萄牙语", English = "Portuguese" },
            new() { Code = "nl", Chinese = "荷兰语", English = "Dutch" },
            new() { Code = "pl", Chinese = "波兰语", English = "Polish" },
            new() { Code = "tr", Chinese = "土耳其语", English = "Turkish" },
            new() { Code = "uk", Chinese = "乌克兰语", English = "Ukrainian" },
            new() { Code = "vi", Chinese = "越南语", English = "Vietnamese" },
            new() { Code = "th", Chinese = "泰语", English = "Thai" },
            new() { Code = "id", Chinese = "印尼语", English = "Indonesian" },
            new() { Code = "ms", Chinese = "马来语", English = "Malay" },
            new() { Code = "hi", Chinese = "印地语", English = "Hindi" },
            new() { Code = "he", Chinese = "希伯来语", English = "Hebrew" },
            new() { Code = "el", Chinese = "希腊语", English = "Greek" },
            new() { Code = "cs", Chinese = "捷克语", English = "Czech" },
            new() { Code = "sv", Chinese = "瑞典语", English = "Swedish" },
            new() { Code = "da", Chinese = "丹麦语", English = "Danish" },
            new() { Code = "fi", Chinese = "芬兰语", English = "Finnish" },
            new() { Code = "no", Chinese = "挪威语", English = "Norwegian" },
            new() { Code = "hu", Chinese = "匈牙利语", English = "Hungarian" },
            new() { Code = "ro", Chinese = "罗马尼亚语", English = "Romanian" },
            new() { Code = "fa", Chinese = "波斯语", English = "Persian" },
        };

        public static string Name(string code)
        {
            var item = All.Find(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            return item?.ToString() ?? code;
        }

        public static string Normalize(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "en";
            var lower = code.ToLowerInvariant().Replace('_', '-');
            if (lower.StartsWith("zh")) return lower.Contains("tw") || lower.Contains("hk") ? "zh-TW" : "zh-CN";
            return lower.Length >= 2 ? lower.Substring(0, 2) : lower;
        }
    }

    public static class L10n
    {
        public static bool IsChinese { get; set; } = true;

        public static string T(string key)
        {
            if (!IsChinese)
            {
                return key switch
                {
                    "settings" => "Settings",
                    "wordbook" => "Wordbook",
                    "history" => "History",
                    "pause" => "Pause capture",
                    "quit" => "Quit",
                    "trigger" => "Trigger",
                    "target" => "Target language",
                    "mode" => "Display mode",
                    "opacity" => "Bubble opacity",
                    "corner" => "Fixed corner",
                    "display" => "Display",
                    "ipa" => "Phonetics",
                    "pos" => "Part of speech",
                    "examples" => "Examples",
                    "context" => "Context sentence",
                    "autostart" => "Launch at login",
                    "autotranslate" => "Auto translate selection",
                    "speak" => "Speak",
                    "copy" => "Copy",
                    "favorite" => "Favorite",
                    "close" => "Close",
                    "translating" => "Translating…",
                    "empty" => "No selected text",
                    "error" => "Translation failed",
                    "capture" => "Press a key combination… (Esc cancels)",
                    "change" => "Change",
                    "bubble" => "Bubble",
                    "card" => "Card",
                    "fixed" => "Fixed corner",
                    "auto" => "Auto",
                    "detected" => "Detected",
                    "translate from" => "From",
                    _ => key
                };
            }

            return key switch
            {
                "settings" => "设置",
                "wordbook" => "单词本",
                "history" => "历史记录",
                "pause" => "暂停取词",
                "quit" => "退出",
                "trigger" => "触发按键",
                "target" => "翻译目标语言",
                "mode" => "显示模式",
                "opacity" => "气泡不透明度",
                "corner" => "固定位置",
                "display" => "显示内容",
                "ipa" => "音标",
                "pos" => "词性",
                "examples" => "例句",
                "context" => "上下文句子",
                "autostart" => "开机自启",
                "autotranslate" => "鼠标选中文字后自动翻译",
                "speak" => "朗读",
                "copy" => "复制译文",
                "favorite" => "收藏",
                "close" => "关闭",
                "translating" => "翻译中…",
                "empty" => "没有取到选中的文字",
                "error" => "翻译失败",
                "capture" => "请按下组合键…（Esc 取消）",
                "change" => "修改",
                "bubble" => "气泡",
                "card" => "卡片",
                "fixed" => "固定位置",
                "auto" => "自动",
                "detected" => "检测到",
                "translate from" => "来自",
                _ => key
            };
        }
    }
}
