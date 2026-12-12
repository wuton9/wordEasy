namespace WordEasy;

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
				"err_network" => "Network request failed. Please check your connection.", 
				"err_rate" => "The translation service is rate limited or the daily quota is used up. Please try again later.", 
				"err_timeout" => "Translation request timed out. Please try again.", 
				"err_service" => "The translation service is temporarily unavailable. Please try again later.", 
				"err_generic" => "Error: ", 
				_ => key, 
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
			"err_network" => "网络请求失败，请检查网络连接后重试。", 
			"err_rate" => "翻译服务请求过于频繁或今日额度已用尽，请稍后再试。", 
			"err_timeout" => "翻译请求超时，请稍后重试。", 
			"err_service" => "翻译服务暂时不可用，请稍后重试。", 
			"err_generic" => "出错：", 
			_ => key, 
		};
	}
}
