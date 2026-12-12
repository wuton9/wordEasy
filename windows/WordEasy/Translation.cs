using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace WordEasy
{
    public class Sense
    {
        public string Pos { get; set; }
        public string Definition { get; set; }
        public string Example { get; set; }
    }

    public class DictGroup
    {
        public string Pos { get; set; }
        public List<string> Terms { get; set; } = new();
    }

    public class TranslationResult
    {
        public string Text { get; set; }
        public string Translation { get; set; }
        public string Detected { get; set; }
        public string Provider { get; set; }
        public string Ipa { get; set; }
        public string Context { get; set; }
        public string ContextTranslation { get; set; }
        public List<Sense> Senses { get; set; } = new();
        public List<DictGroup> Groups { get; set; } = new();
    }

    public sealed class Translator
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(9) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122 Safari/537.36");
            return client;
        }

        private static readonly string[] Providers = { "google", "google_alt", "mymemory" };

        public async Task<TranslationResult> TranslateAsync(string text, string target,
            string preferred = "auto", string source = "auto")
        {
            var providers = Ordered(preferred);
            Exception last = null;
            foreach (var provider in providers)
            {
                try
                {
                    if (provider == "mymemory")
                    {
                        return await MyMemoryAsync(text, target, source);
                    }
                    string endpoint = provider == "google"
                        ? "https://clients5.google.com/translate_a/single"
                        : "https://translate.googleapis.com/translate_a/single";
                    return await GoogleAsync(text, target, source, endpoint, provider);
                }
                catch (Exception ex)
                {
                    last = ex;
                }
            }
            throw last ?? new Exception("all providers failed");
        }

        private static IEnumerable<string> Ordered(string preferred)
        {
            var latency = Store.Config.Latency ?? new Dictionary<string, double>();
            double Score(string provider) => latency.TryGetValue(provider, out var value) ? value : 99;

            var ordered = Providers.OrderBy(Score).ToList();
            if (preferred != "auto" && Array.IndexOf(Providers, preferred) >= 0)
            {
                ordered.Remove(preferred);
                ordered.Insert(0, preferred);
            }
            return ordered;
        }

        public async Task<Dictionary<string, double>> TestLatencyAsync(string target)
        {
            var results = new Dictionary<string, double>();
            foreach (var provider in Providers)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (provider == "mymemory")
                    {
                        await MyMemoryAsync("hello", target, "en");
                    }
                    else
                    {
                        string endpoint = provider == "google"
                            ? "https://clients5.google.com/translate_a/single"
                            : "https://translate.googleapis.com/translate_a/single";
                        await GoogleAsync("hello", target, "auto", endpoint, provider);
                    }
                    results[provider] = watch.Elapsed.TotalSeconds;
                }
                catch
                {
                    results[provider] = 99;
                }
            }
            return results;
        }

        public async Task<string> IpaAsync(string word, string language)
        {
            if (string.IsNullOrWhiteSpace(word) || word.Contains(" ") || word.Length > 40) return null;
            try
            {
                if (language == "en")
                {
                    string url = "https://api.dictionaryapi.dev/api/v2/entries/en/" + Uri.EscapeDataString(word);
                    using var response = await Http.GetAsync(url);
                    if (!response.IsSuccessStatusCode) return null;
                    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return null;
                    var first = root[0];
                    if (first.TryGetProperty("phonetic", out var phonetic) && phonetic.ValueKind == JsonValueKind.String)
                    {
                        var value = phonetic.GetString();
                        if (!string.IsNullOrWhiteSpace(value)) return value.StartsWith("/") ? value : "/" + value + "/";
                    }
                    if (first.TryGetProperty("phonetics", out var phonetics) && phonetics.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in phonetics.EnumerateArray())
                        {
                            if (item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                            {
                                var value = text.GetString();
                                if (!string.IsNullOrWhiteSpace(value)) return value.StartsWith("/") ? value : "/" + value + "/";
                            }
                        }
                    }
                    return null;
                }
                if (language == "fr")
                {
                    string url = "https://fr.wiktionary.org/w/api.php?action=parse&page=" +
                                 Uri.EscapeDataString(word) + "&prop=wikitext&format=json&formatversion=2&redirects=1";
                    using var response = await Http.GetAsync(url);
                    if (!response.IsSuccessStatusCode) return null;
                    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    if (!doc.RootElement.TryGetProperty("parse", out var parse)) return null;
                    if (!parse.TryGetProperty("wikitext", out var wikitext) || wikitext.ValueKind != JsonValueKind.String) return null;
                    string text = wikitext.GetString();
                    var match = System.Text.RegularExpressions.Regex.Match(text, @"\{\{\s*(?:pron|API|prononciation)\s*\|([^}|]+)");
                    if (!match.Success) return null;
                    var value = match.Groups[1].Value.Trim();
                    if (value.Contains("=")) value = value.Split('=').Last().Trim();
                    return string.IsNullOrWhiteSpace(value) ? null : "/" + value + "/";
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<TranslationResult> GoogleAsync(string text, string target,
            string source, string endpoint, string provider)
        {
            string url = endpoint + "?client=gtx&sl=" + Uri.EscapeDataString(source) +
                         "&tl=" + Uri.EscapeDataString(target) + "&dt=t&q=" + Uri.EscapeDataString(text);
            using var response = await Http.GetAsync(url);
            if ((int)response.StatusCode == 429) throw new Exception("rate limited");
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var builder = new StringBuilder();
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                var first = root[0];
                if (first.ValueKind == JsonValueKind.Array)
                {
                    foreach (var segment in first.EnumerateArray())
                    {
                        if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0)
                        {
                            builder.Append(segment[0].GetString());
                        }
                    }
                }
            }
            string detected = root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String
                ? root[2].GetString() : source;
            if (builder.Length == 0) throw new Exception("empty translation");
            return new TranslationResult
            {
                Text = text,
                Translation = builder.ToString(),
                Detected = detected,
                Provider = provider
            };
        }

        private static async Task<TranslationResult> MyMemoryAsync(string text, string target, string source)
        {
            string sourceLang = source != "auto" ? source : "en";
            string url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) +
                         "&langpair=" + Uri.EscapeDataString(sourceLang) + "%7C" + Uri.EscapeDataString(target);
            using var response = await Http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            if (!root.TryGetProperty("responseData", out var data)) throw new Exception("bad response");
            string translated = data.GetProperty("translatedText").GetString() ?? "";
            string lower = translated.ToLowerInvariant();
            if (translated.Length == 0 ||
                lower.Contains("please select two distinct languages") ||
                lower.Contains("invalid language pair") ||
                lower.Contains("query length limit"))
            {
                throw new Exception("invalid mymemory response");
            }
            return new TranslationResult
            {
                Text = text,
                Translation = translated,
                Detected = sourceLang,
                Provider = "mymemory"
            };
        }

        public async Task<List<DictGroup>> GroupsAsync(string word, string target)
        {
            try
            {
                string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=" +
                             Uri.EscapeDataString(target) + "&dt=t&dt=bd&q=" + Uri.EscapeDataString(word);
                using var response = await Http.GetAsync(url);
                response.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var root = doc.RootElement;
                var groups = new List<DictGroup>();
                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 1)
                {
                    var dictionary = root[1];
                    if (dictionary.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in dictionary.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2) continue;
                            var pos = item[0].GetString() ?? "";
                            var terms = new List<string>();
                            foreach (var term in item[1].EnumerateArray())
                            {
                                var value = term.GetString();
                                if (!string.IsNullOrWhiteSpace(value) && value.Length <= 24) terms.Add(value);
                            }
                            if (terms.Count > 0) groups.Add(new DictGroup { Pos = pos, Terms = terms });
                            if (groups.Count >= 4) break;
                        }
                    }
                }
                return groups;
            }
            catch { return new List<DictGroup>(); }
        }

        public async Task<List<Sense>> SensesAsync(string word, string context)
        {
            try
            {
                string url = "https://api.dictionaryapi.dev/api/v2/entries/en/" + Uri.EscapeDataString(word);
                using var response = await Http.GetAsync(url);
                if (!response.IsSuccessStatusCode) return new List<Sense>();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var senses = new List<Sense>();
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return senses;
                var entry = root[0];
                if (!entry.TryGetProperty("meanings", out var meanings)) return senses;
                foreach (var meaning in meanings.EnumerateArray())
                {
                    string pos = meaning.TryGetProperty("partOfSpeech", out var p) ? p.GetString() : "";
                    if (!meaning.TryGetProperty("definitions", out var definitions)) continue;
                    int taken = 0;
                    foreach (var definition in definitions.EnumerateArray())
                    {
                        string text = definition.TryGetProperty("definition", out var d) ? d.GetString() : null;
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        string example = definition.TryGetProperty("example", out var e) ? e.GetString() : "";
                        senses.Add(new Sense { Pos = pos, Definition = text, Example = example ?? "" });
                        if (++taken >= 2) break;
                    }
                    if (senses.Count >= 6) break;
                }
                return senses;
            }
            catch { return new List<Sense>(); }
        }

        public async Task<string> PhraseAsync(string phrase, string target)
        {
            try
            {
                var result = await TranslateAsync(phrase, target);
                return result.Translation?.Trim();
            }
            catch { return null; }
        }
    }

    public enum Lang
    {
        ChineseSimplified,
        English,
        French,
        Spanish,
        German,
        Russian,
        Japanese,
        Korean,
        Arabic,
        Italian,
        Portuguese
    }
}
