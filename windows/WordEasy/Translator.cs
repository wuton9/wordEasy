using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace WordEasy;

public sealed class Translator
{
	private static readonly HttpClient Http = CreateClient();

	private static readonly HttpClient BingHttp = CreateBingClient();

	// 多翻译源：两个 Google 接口 + Google 网页域名 + Bing + MyMemory。
	// 与参考实现一致：auto 模式按实测延迟选择最快线路，失败自动切换。
	public static readonly string[] Providers = new string[5] { "google", "google_alt", "google_web", "bing", "mymemory" };

	public static readonly string[] ProviderNames = new string[5] { "Google 翻译", "Google 备用域名", "Google 网页域名", "Bing 翻译", "MyMemory" };

	private static readonly Dictionary<string, DateTime> CooldownUntil = new Dictionary<string, DateTime>();

	private static readonly object CooldownLock = new object();

	// Testability hook: allows redirecting public endpoints to a local mock server
	// during verification. When the variable is absent the production URL is used,
	// so shipped behaviour is unchanged.
	private static string EnvUrl(string name, string fallback)
	{
		string value = Environment.GetEnvironmentVariable(name);
		return string.IsNullOrWhiteSpace(value) ? fallback : value;
	}

	private static string GooglePrimaryEndpoint => EnvUrl("WORDEASY_GOOGLE_PRIMARY", "https://clients5.google.com/translate_a/single");

	private static string GoogleAltEndpoint => EnvUrl("WORDEASY_GOOGLE_ALT", "https://translate.googleapis.com/translate_a/single");

	private static string GoogleWebEndpoint => EnvUrl("WORDEASY_GOOGLE_WEB", "https://translate.google.com/translate_a/single");

	private static string BingPageUrl => EnvUrl("WORDEASY_BING_PAGE", "https://www.bing.com/translator");

	private static string BingTranslateUrl => EnvUrl("WORDEASY_BING_TRANSLATE", "https://www.bing.com/ttranslatev3");

	private static string MyMemoryEndpoint => EnvUrl("WORDEASY_MYMEMORY", "https://api.mymemory.translated.net/get");

	// Long selections used to be sent verbatim in the query string (URL length limits,
	// huge latency). Cap the text sent to the online translators.
	private const int MaxQueryChars = 1000;

	private static string ClampQuery(string text, int maxChars = MaxQueryChars)
	{
		if (text == null)
		{
			return "";
		}
		return (text.Length <= maxChars) ? text : text.Substring(0, maxChars);
	}

	private static HttpClient CreateClient()
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = TimeSpan.FromSeconds(9.0);
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122 Safari/537.36");
		return httpClient;
	}

	// Bing 网页翻译需要 cookie（IG/key/token 来自 /translator 页面），单独用带 CookieContainer 的客户端。
	private static HttpClient CreateBingClient()
	{
		HttpClientHandler handler = new HttpClientHandler
		{
			CookieContainer = new CookieContainer(),
			UseCookies = true,
			AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
		};
		HttpClient httpClient = new HttpClient(handler);
		httpClient.Timeout = TimeSpan.FromSeconds(12.0);
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122 Safari/537.36");
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
		return httpClient;
	}

	private static bool InCooldown(string provider)
	{
		lock (CooldownLock)
		{
			return CooldownUntil.TryGetValue(provider, out var value) && value > DateTime.UtcNow;
		}
	}

	private static void MarkSuccess(string provider)
	{
		lock (CooldownLock)
		{
			CooldownUntil.Remove(provider);
		}
	}

	private static void MarkFailure(string provider)
	{
		lock (CooldownLock)
		{
			CooldownUntil[provider] = DateTime.UtcNow.AddSeconds(45.0);
		}
	}

	public static void ClearCooldowns()
	{
		lock (CooldownLock)
		{
			CooldownUntil.Clear();
		}
	}

	public async Task<TranslationResult> TranslateAsync(string text, string target, string preferred = "auto", string source = "auto")
	{
		IEnumerable<string> enumerable = Ordered(preferred);
		Exception ex = null;
		Stopwatch overall = Stopwatch.StartNew();
		foreach (string item in enumerable)
		{
			// Overall budget: a dead network must not keep the popup in "translating"
			// state for many provider timeouts.
			if (overall.Elapsed > TimeSpan.FromSeconds(16.0))
			{
				break;
			}
			try
			{
				TranslationResult result = await TranslateWithProviderAsync(item, text, target, source);
				MarkSuccess(item);
				return result;
			}
			catch (Exception ex2)
			{
				ex = ex2;
				MarkFailure(item);
			}
		}
		throw ex ?? new Exception("all providers failed");
	}

	private Task<TranslationResult> TranslateWithProviderAsync(string provider, string text, string target, string source)
	{
		switch (provider)
		{
		case "mymemory":
			return MyMemoryAsync(text, target, source);
		case "bing":
			return BingAsync(text, target, source);
		case "google":
			return GoogleAsync(text, target, source, GooglePrimaryEndpoint, provider);
		case "google_alt":
			return GoogleAsync(text, target, source, GoogleAltEndpoint, provider);
		case "google_web":
			return GoogleAsync(text, target, source, GoogleWebEndpoint, provider);
		default:
			throw new Exception("unknown provider: " + provider);
		}
	}

	private static IEnumerable<string> Ordered(string preferred)
	{
		Dictionary<string, double> latency = Store.Config.Latency ?? new Dictionary<string, double>();
		string configured = Store.Config.TranslationSource;
		if (string.IsNullOrWhiteSpace(preferred) || preferred == "auto")
		{
			preferred = (string.IsNullOrWhiteSpace(configured) ? "auto" : configured);
		}
		List<string> list = Providers.OrderBy(Score).ThenBy((string p) => Array.IndexOf(Providers, p)).ToList();
		bool pinned = (preferred != "auto" && Array.IndexOf(Providers, preferred) >= 0);
		if (pinned)
		{
			list.Remove(preferred);
			list.Insert(0, preferred);
		}
		// Providers that recently failed (429/timeout) go last so the next lookup is
		// not slowed down by retrying them; if every provider failed recently, keep
		// the latency order and try all of them anyway.
		List<string> ready = list.Where((string p) => !InCooldown(p)).ToList();
		List<string> cooling = list.Where(InCooldown).ToList();
		if (ready.Count == 0)
		{
			return list;
		}
		if (pinned && !ready.Contains(preferred))
		{
			ready.Insert(0, preferred);
		}
		ready.AddRange(cooling.Where((string p) => !ready.Contains(p)));
		return ready;
		double Score(string provider)
		{
			if (!latency.TryGetValue(provider, out var value))
			{
				return 99.0;
			}
			return value;
		}
	}

	public async Task<Dictionary<string, double>> TestLatencyAsync(string target)
	{
		Dictionary<string, double> results = new Dictionary<string, double>();
		string[] providers = Providers;
		foreach (string provider in providers)
		{
			Stopwatch watch = Stopwatch.StartNew();
			try
			{
				await TranslateWithProviderAsync(provider, "hello", target, "auto");
				results[provider] = watch.Elapsed.TotalSeconds;
				MarkSuccess(provider);
			}
			catch
			{
				results[provider] = 99.0;
			}
		}
		ClearCooldowns();
		return results;
	}

	/// <summary>首次启动/定期自动测速：把可用翻译源的实测延迟写入配置，auto 模式按最快优先。</summary>
	public static async Task<bool> AutoSpeedTestAsync()
	{
		try
		{
			Translator translator = new Translator();
			Dictionary<string, double> measured = await translator.TestLatencyAsync(Store.Config.TargetLang);
			Dictionary<string, double> ok = measured.Where((KeyValuePair<string, double> kv) => kv.Value < 90.0).ToDictionary((KeyValuePair<string, double> kv) => kv.Key, (KeyValuePair<string, double> kv) => kv.Value);
			if (ok.Count == 0)
			{
				return false;
			}
			Store.Config.Latency = ok;
			Store.Config.LatencyTestedAt = DateTime.Now.ToString("o");
			Store.SaveConfig();
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static bool NeedsSpeedTest()
	{
		if (Store.Config.Latency == null || Store.Config.Latency.Count == 0)
		{
			return true;
		}
		if (string.IsNullOrWhiteSpace(Store.Config.LatencyTestedAt))
		{
			return true;
		}
		if (!DateTime.TryParse(Store.Config.LatencyTestedAt, out var result))
		{
			return true;
		}
		return (DateTime.Now - result).TotalDays > 7.0;
	}

	public async Task<string> IpaAsync(string word, string language)
	{
		if (string.IsNullOrWhiteSpace(word) || word.Contains(" ") || word.Length > 40)
		{
			return null;
		}
		try
		{
			if (language == "en")
			{
				string requestUri = EnvUrl("WORDEASY_DICT", "https://api.dictionaryapi.dev/api/v2/entries/en") + "/" + Uri.EscapeDataString(word);
				using HttpResponseMessage response = await Http.GetAsync(requestUri);
				if (!response.IsSuccessStatusCode)
				{
					return null;
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
				JsonElement rootElement = jsonDocument.RootElement;
				if (rootElement.ValueKind != JsonValueKind.Array || rootElement.GetArrayLength() == 0)
				{
					return null;
				}
				JsonElement jsonElement = rootElement[0];
				if (jsonElement.TryGetProperty("phonetic", out var value) && value.ValueKind == JsonValueKind.String)
				{
					string text = value.GetString();
					if (!string.IsNullOrWhiteSpace(text))
					{
						return text.StartsWith("/") ? text : ("/" + text + "/");
					}
				}
				if (jsonElement.TryGetProperty("phonetics", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value2.EnumerateArray())
					{
						if (item.TryGetProperty("text", out var value3) && value3.ValueKind == JsonValueKind.String)
						{
							string text2 = value3.GetString();
							if (!string.IsNullOrWhiteSpace(text2))
							{
								return text2.StartsWith("/") ? text2 : ("/" + text2 + "/");
							}
						}
					}
				}
				return null;
			}
			if (language == "fr")
			{
				string requestUri2 = EnvUrl("WORDEASY_WIKTIONARY", "https://fr.wiktionary.org/w/api.php") + "?action=parse&page=" + Uri.EscapeDataString(word) + "&prop=wikitext&format=json&formatversion=2&redirects=1";
				// FIX: Wiktionary rejects the browser User-Agent used for Google/MyMemory
				// ("We suspect this request is automated", HTTP 429), which silently killed
				// French IPA. Use a descriptive agent for this API.
				using HttpRequestMessage request2 = new HttpRequestMessage(HttpMethod.Get, requestUri2);
				request2.Headers.TryAddWithoutValidation("User-Agent", "WordEasy/1.1.2 (language learning tool)");
				using HttpResponseMessage response = await Http.SendAsync(request2);
				if (!response.IsSuccessStatusCode)
				{
					return null;
				}
				using JsonDocument jsonDocument2 = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
				if (!jsonDocument2.RootElement.TryGetProperty("parse", out var value4))
				{
					return null;
				}
				if (!value4.TryGetProperty("wikitext", out var value5) || value5.ValueKind != JsonValueKind.String)
				{
					return null;
				}
				Match match = Regex.Match(value5.GetString(), "\\{\\{\\s*(?:pron|API|prononciation)\\s*\\|([^}|]+)");
				if (!match.Success)
				{
					return null;
				}
				string text3 = match.Groups[1].Value.Trim();
				if (text3.Contains("="))
				{
					text3 = text3.Split('=').Last().Trim();
				}
				return string.IsNullOrWhiteSpace(text3) ? null : ("/" + text3 + "/");
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	private static async Task<TranslationResult> GoogleAsync(string text, string target, string source, string endpoint, string provider)
	{
		string requestUri = endpoint + "?client=gtx&sl=" + Uri.EscapeDataString(source) + "&tl=" + Uri.EscapeDataString(target) + "&dt=t&q=" + Uri.EscapeDataString(ClampQuery(text));
		using HttpResponseMessage response = await Http.GetAsync(requestUri);
		if (response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			throw new Exception("rate limited");
		}
		response.EnsureSuccessStatusCode();
		using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		JsonElement rootElement = jsonDocument.RootElement;
		StringBuilder stringBuilder = new StringBuilder();
		if (rootElement.ValueKind == JsonValueKind.Array && rootElement.GetArrayLength() > 0)
		{
			JsonElement jsonElement = rootElement[0];
			if (jsonElement.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in jsonElement.EnumerateArray())
				{
					if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() > 0)
					{
						stringBuilder.Append(item[0].GetString());
					}
				}
			}
		}
		string detected = ((rootElement.GetArrayLength() > 2 && rootElement[2].ValueKind == JsonValueKind.String) ? rootElement[2].GetString() : source);
		if (stringBuilder.Length == 0)
		{
			throw new Exception("empty translation");
		}
		return new TranslationResult
		{
			Text = text,
			Translation = stringBuilder.ToString(),
			Detected = detected,
			Provider = provider
		};
	}

	private static async Task<TranslationResult> MyMemoryAsync(string text, string target, string source)
	{
		// FIX: MyMemory supports "autodetect" as the source language. Using a hard-coded
		// "en" made every non-English selection silently mistranslated when Google was
		// unreachable (the fallback returned the input text unchanged).
		string sourceLang = ((source != "auto") ? source : "autodetect");
		string requestUri = MyMemoryEndpoint + "?q=" + Uri.EscapeDataString(ClampQuery(text, 500)) + "&langpair=" + Uri.EscapeDataString(sourceLang) + "%7C" + Uri.EscapeDataString(target);
		using HttpResponseMessage response = await Http.GetAsync(requestUri);
		response.EnsureSuccessStatusCode();
		using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		if (!jsonDocument.RootElement.TryGetProperty("responseData", out var value))
		{
			throw new Exception("bad response");
		}
		string text2 = value.GetProperty("translatedText").GetString() ?? "";
		string text3 = text2.ToLowerInvariant();
		if (text2.Length == 0 || text3.Contains("mymemory warning") || text3.Contains("you used all available free translations") || text3.Contains("please select two distinct languages") || text3.Contains("invalid language pair") || text3.Contains("query length limit"))
		{
			throw new Exception("quota exhausted or invalid mymemory response");
		}
		string detected = sourceLang;
		if (value.TryGetProperty("detectedLanguage", out var detectedElement) && detectedElement.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(detectedElement.GetString()))
		{
			detected = detectedElement.GetString();
		}
		return new TranslationResult
		{
			Text = text,
			Translation = text2,
			Detected = detected,
			Provider = "mymemory"
		};
	}

	// ---------------- Bing（网页翻译接口，无需 Key；国内可直连） ----------------
	private static readonly object BingSessionLock = new object();

	private static string _bingIg;

	private static string _bingKey;

	private static string _bingToken;

	private static DateTime _bingSessionAt = DateTime.MinValue;

	private static async Task<TranslationResult> BingAsync(string text, string target, string source)
	{
		string targetLang = BingLanguage(target);
		string sourceLang = ((source == "auto") ? "auto-detect" : BingLanguage(source));
		Exception last = null;
		for (int attempt = 0; attempt < 2; attempt++)
		{
			try
			{
				await EnsureBingSessionAsync(attempt > 0);
				string url = BingTranslateUrl + "?isVertical=1&IG=" + Uri.EscapeDataString(_bingIg) + "&IID=translator.5028.1";
				using FormUrlEncodedContent form = new FormUrlEncodedContent(new Dictionary<string, string>
				{
					["fromLang"] = sourceLang,
					["to"] = targetLang,
					["text"] = ClampQuery(text, 1000),
					["token"] = _bingToken,
					["key"] = _bingKey
				});
				using HttpResponseMessage response = await BingHttp.PostAsync(url, form);
				if (!response.IsSuccessStatusCode)
				{
					InvalidateBingSession();
					throw new Exception("bing http " + (int)response.StatusCode);
				}
				string body = await response.Content.ReadAsStringAsync();
				if (string.IsNullOrWhiteSpace(body))
				{
					InvalidateBingSession();
					throw new Exception("bing empty response");
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(body);
				JsonElement rootElement = jsonDocument.RootElement;
				if (rootElement.ValueKind != JsonValueKind.Array || rootElement.GetArrayLength() == 0)
				{
					throw new Exception("bing bad response");
				}
				JsonElement jsonElement = rootElement[0];
				if (!jsonElement.TryGetProperty("translations", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
				{
					throw new Exception("bing no translation");
				}
				string translation = value[0].GetProperty("text").GetString() ?? "";
				if (string.IsNullOrWhiteSpace(translation))
				{
					throw new Exception("bing empty translation");
				}
				string detected = source;
				if (jsonElement.TryGetProperty("detectedLanguage", out var value2) && value2.TryGetProperty("language", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					detected = value3.GetString();
				}
				return new TranslationResult
				{
					Text = text,
					Translation = translation,
					Detected = detected,
					Provider = "bing"
				};
			}
			catch (Exception ex)
			{
				last = ex;
			}
		}
		throw last ?? new Exception("bing failed");
	}

	private static async Task EnsureBingSessionAsync(bool forceRefresh)
	{
		lock (BingSessionLock)
		{
			if (!forceRefresh && _bingIg != null && DateTime.UtcNow - _bingSessionAt < TimeSpan.FromMinutes(20.0))
			{
				return;
			}
		}
		string page = await BingHttp.GetStringAsync(BingPageUrl);
		Match match = Regex.Match(page, "IG:\"([0-9A-Fa-f]+)\"");
		Match match2 = Regex.Match(page, "params_AbusePreventionHelper\\s*=\\s*\\[\\s*\"?(\\d+)\"?\\s*,\\s*\"([^\"]+)\"");
		if (!match.Success || !match2.Success)
		{
			throw new Exception("bing session parse failed");
		}
		lock (BingSessionLock)
		{
			_bingIg = match.Groups[1].Value;
			_bingKey = match2.Groups[1].Value;
			_bingToken = match2.Groups[2].Value;
			_bingSessionAt = DateTime.UtcNow;
		}
	}

	private static void InvalidateBingSession()
	{
		lock (BingSessionLock)
		{
			_bingIg = null;
			_bingSessionAt = DateTime.MinValue;
		}
	}

	private static string BingLanguage(string code)
	{
		if (string.IsNullOrWhiteSpace(code) || code == "auto")
		{
			return "auto-detect";
		}
		if (code == "zh-CN" || code == "zh")
		{
			return "zh-Hans";
		}
		if (code == "zh-TW")
		{
			return "zh-Hant";
		}
		return code;
	}

	public async Task<List<DictGroup>> GroupsAsync(string word, string target)
	{
		_ = 1;
		try
		{
			string requestUri = GoogleAltEndpoint + "?client=gtx&sl=auto&tl=" + Uri.EscapeDataString(target) + "&dt=t&dt=bd&q=" + Uri.EscapeDataString(ClampQuery(word));
			using HttpResponseMessage response = await Http.GetAsync(requestUri);
			response.EnsureSuccessStatusCode();
			using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
			JsonElement rootElement = jsonDocument.RootElement;
			List<DictGroup> list = new List<DictGroup>();
			if (rootElement.ValueKind == JsonValueKind.Array && rootElement.GetArrayLength() > 1)
			{
				JsonElement jsonElement = rootElement[1];
				if (jsonElement.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in jsonElement.EnumerateArray())
					{
						if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2)
						{
							continue;
						}
						string pos = item[0].GetString() ?? "";
						List<string> list2 = new List<string>();
						foreach (JsonElement item2 in item[1].EnumerateArray())
						{
							string text = item2.GetString();
							if (!string.IsNullOrWhiteSpace(text) && text.Length <= 24)
							{
								list2.Add(text);
							}
						}
						if (list2.Count > 0)
						{
							list.Add(new DictGroup
							{
								Pos = pos,
								Terms = list2
							});
						}
						if (list.Count >= 4)
						{
							break;
						}
					}
				}
			}
			return list;
		}
		catch
		{
			return new List<DictGroup>();
		}
	}

	public async Task<List<Sense>> SensesAsync(string word, string context)
	{
		_ = 1;
		try
		{
			string requestUri = EnvUrl("WORDEASY_DICT", "https://api.dictionaryapi.dev/api/v2/entries/en") + "/" + Uri.EscapeDataString(ClampQuery(word));
			using HttpResponseMessage response = await Http.GetAsync(requestUri);
			if (!response.IsSuccessStatusCode)
			{
				return new List<Sense>();
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
			List<Sense> list = new List<Sense>();
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Array || rootElement.GetArrayLength() == 0)
			{
				return list;
			}
			if (!rootElement[0].TryGetProperty("meanings", out var value))
			{
				return list;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				JsonElement value2;
				string pos = (item.TryGetProperty("partOfSpeech", out value2) ? value2.GetString() : "");
				if (!item.TryGetProperty("definitions", out var value3))
				{
					continue;
				}
				int num = 0;
				foreach (JsonElement item2 in value3.EnumerateArray())
				{
					JsonElement value4;
					string text = (item2.TryGetProperty("definition", out value4) ? value4.GetString() : null);
					if (!string.IsNullOrWhiteSpace(text))
					{
						JsonElement value5;
						string text2 = (item2.TryGetProperty("example", out value5) ? value5.GetString() : "");
						list.Add(new Sense
						{
							Pos = pos,
							Definition = text,
							Example = (text2 ?? "")
						});
						if (++num >= 2)
						{
							break;
						}
					}
				}
				if (list.Count >= 6)
				{
					break;
				}
			}
			return list;
		}
		catch
		{
			return new List<Sense>();
		}
	}

	public async Task<string> PhraseAsync(string phrase, string target)
	{
		try
		{
			return (await TranslateAsync(phrase, target)).Translation?.Trim();
		}
		catch
		{
			return null;
		}
	}
}
