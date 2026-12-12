using System;
using System.Collections.Generic;

namespace WordEasy;

public class Config
{
	public string Trigger { get; set; } = "xbutton2";

	public string TargetLang { get; set; } = "zh-CN";

	public string SourceLang { get; set; } = "auto";

	/// <summary>翻译源偏好：auto = 按测速结果选择最快；也可固定 google/google_alt/google_web/bing/mymemory。</summary>
	public string TranslationSource { get; set; } = "auto";

	/// <summary>上次自动测速时间（ISO 8601），用于决定启动时是否需要重新测速。</summary>
	public string LatencyTestedAt { get; set; } = "";

	public string DisplayMode { get; set; } = "card";

	public double BubbleOpacity { get; set; } = 0.7;

	public string FixedCorner { get; set; } = "bottomRight";

	public bool AutoTranslateSelection { get; set; } = true;

	public bool ShowIPA { get; set; } = true;

	public bool ShowPOS { get; set; } = true;

	public bool ShowExamples { get; set; } = true;

	public bool ShowContext { get; set; } = true;

	public bool LaunchAtLogin { get; set; }

	public bool FirstRunDone { get; set; }

	public Dictionary<string, double> Latency { get; set; } = new Dictionary<string, double>();

	/// <summary>
	/// Repairs null/invalid values that can appear when the JSON file was edited by hand,
	/// written by an older version, or truncated by a crash. Without this, a config such as
	/// {"Trigger":null} crashes startup with a NullReferenceException.
	/// </summary>
	public void Normalize()
	{
		Trigger = string.IsNullOrWhiteSpace(Trigger) ? "xbutton2" : Trigger.Trim();
		if (!(Trigger == "xbutton1" || Trigger == "xbutton2" || Trigger == "middle" || Trigger == "right") && !Trigger.StartsWith("hotkey:", StringComparison.OrdinalIgnoreCase))
		{
			Trigger = "xbutton2";
		}
		else if (Trigger.StartsWith("hotkey:", StringComparison.OrdinalIgnoreCase))
		{
			Trigger = "hotkey:" + Trigger.Substring(7).Trim().ToLowerInvariant();
		}
		TargetLang = string.IsNullOrWhiteSpace(TargetLang) ? "zh-CN" : TargetLang.Trim();
		SourceLang = string.IsNullOrWhiteSpace(SourceLang) ? "auto" : SourceLang.Trim();
		TranslationSource = string.IsNullOrWhiteSpace(TranslationSource) ? "auto" : TranslationSource.Trim().ToLowerInvariant();
		if (!(TranslationSource == "auto" || TranslationSource == "google" || TranslationSource == "google_alt" || TranslationSource == "google_web" || TranslationSource == "bing" || TranslationSource == "mymemory"))
		{
			TranslationSource = "auto";
		}
		if (LatencyTestedAt == null)
		{
			LatencyTestedAt = "";
		}
		DisplayMode = (DisplayMode == "bubble" || DisplayMode == "fixed") ? DisplayMode : "card";
		FixedCorner = (FixedCorner == "bottomLeft" || FixedCorner == "topLeft" || FixedCorner == "topRight") ? FixedCorner : "bottomRight";
		if (BubbleOpacity < 0.3 || BubbleOpacity > 1.0 || double.IsNaN(BubbleOpacity)) BubbleOpacity = 0.7;
		if (Latency == null) Latency = new Dictionary<string, double>();
	}
}
