using System;
using System.Collections.Generic;

namespace WordEasy;

public static class Languages
{
	public static readonly List<TargetLanguage> All = new List<TargetLanguage>
	{
		new TargetLanguage
		{
			Code = "zh-CN",
			Chinese = "简体中文",
			English = "Chinese (Simplified)"
		},
		new TargetLanguage
		{
			Code = "zh-TW",
			Chinese = "繁体中文",
			English = "Chinese (Traditional)"
		},
		new TargetLanguage
		{
			Code = "en",
			Chinese = "英语",
			English = "English"
		},
		new TargetLanguage
		{
			Code = "fr",
			Chinese = "法语",
			English = "French"
		},
		new TargetLanguage
		{
			Code = "de",
			Chinese = "德语",
			English = "German"
		},
		new TargetLanguage
		{
			Code = "es",
			Chinese = "西班牙语",
			English = "Spanish"
		},
		new TargetLanguage
		{
			Code = "ru",
			Chinese = "俄语",
			English = "Russian"
		},
		new TargetLanguage
		{
			Code = "ja",
			Chinese = "日语",
			English = "Japanese"
		},
		new TargetLanguage
		{
			Code = "ko",
			Chinese = "韩语",
			English = "Korean"
		},
		new TargetLanguage
		{
			Code = "ar",
			Chinese = "阿拉伯语",
			English = "Arabic"
		},
		new TargetLanguage
		{
			Code = "it",
			Chinese = "意大利语",
			English = "Italian"
		},
		new TargetLanguage
		{
			Code = "pt",
			Chinese = "葡萄牙语",
			English = "Portuguese"
		},
		new TargetLanguage
		{
			Code = "nl",
			Chinese = "荷兰语",
			English = "Dutch"
		},
		new TargetLanguage
		{
			Code = "pl",
			Chinese = "波兰语",
			English = "Polish"
		},
		new TargetLanguage
		{
			Code = "tr",
			Chinese = "土耳其语",
			English = "Turkish"
		},
		new TargetLanguage
		{
			Code = "uk",
			Chinese = "乌克兰语",
			English = "Ukrainian"
		},
		new TargetLanguage
		{
			Code = "vi",
			Chinese = "越南语",
			English = "Vietnamese"
		},
		new TargetLanguage
		{
			Code = "th",
			Chinese = "泰语",
			English = "Thai"
		},
		new TargetLanguage
		{
			Code = "id",
			Chinese = "印尼语",
			English = "Indonesian"
		},
		new TargetLanguage
		{
			Code = "ms",
			Chinese = "马来语",
			English = "Malay"
		},
		new TargetLanguage
		{
			Code = "hi",
			Chinese = "印地语",
			English = "Hindi"
		},
		new TargetLanguage
		{
			Code = "he",
			Chinese = "希伯来语",
			English = "Hebrew"
		},
		new TargetLanguage
		{
			Code = "el",
			Chinese = "希腊语",
			English = "Greek"
		},
		new TargetLanguage
		{
			Code = "cs",
			Chinese = "捷克语",
			English = "Czech"
		},
		new TargetLanguage
		{
			Code = "sv",
			Chinese = "瑞典语",
			English = "Swedish"
		},
		new TargetLanguage
		{
			Code = "da",
			Chinese = "丹麦语",
			English = "Danish"
		},
		new TargetLanguage
		{
			Code = "fi",
			Chinese = "芬兰语",
			English = "Finnish"
		},
		new TargetLanguage
		{
			Code = "no",
			Chinese = "挪威语",
			English = "Norwegian"
		},
		new TargetLanguage
		{
			Code = "hu",
			Chinese = "匈牙利语",
			English = "Hungarian"
		},
		new TargetLanguage
		{
			Code = "ro",
			Chinese = "罗马尼亚语",
			English = "Romanian"
		},
		new TargetLanguage
		{
			Code = "fa",
			Chinese = "波斯语",
			English = "Persian"
		}
	};

	public static string Name(string code)
	{
		return All.Find((TargetLanguage l) => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase))?.ToString() ?? code;
	}

	public static string Normalize(string code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return "en";
		}
		string text = code.ToLowerInvariant().Replace('_', '-');
		if (text.StartsWith("auto"))
		{
			return "auto";
		}
		if (text.StartsWith("zh"))
		{
			if (!text.Contains("tw") && !text.Contains("hk"))
			{
				return "zh-CN";
			}
			return "zh-TW";
		}
		if (text.Length < 2)
		{
			return text;
		}
		return text.Substring(0, 2);
	}
}
