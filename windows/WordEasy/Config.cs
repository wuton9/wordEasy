using System;
using System.IO;
using System.Text.Json;

namespace WordEasy
{
    public class Config
    {
        public string Trigger { get; set; } = "xbutton2";
        public string TargetLang { get; set; } = "zh-CN";
        public string SourceLang { get; set; } = "auto";
        public string DisplayMode { get; set; } = "card";
        public double BubbleOpacity { get; set; } = 0.7;
        public string FixedCorner { get; set; } = "bottomRight";
        public bool AutoTranslateSelection { get; set; } = true;
        public bool ShowIPA { get; set; } = true;
        public bool ShowPOS { get; set; } = true;
        public bool ShowExamples { get; set; } = true;
        public bool ShowContext { get; set; } = true;
        public bool LaunchAtLogin { get; set; } = false;
        public bool FirstRunDone { get; set; } = false;
        public Dictionary<string, double> Latency { get; set; } = new();
    }

    public static class Paths
    {
        private static string _portableRoot;

        public static bool Portable =>
            _portableRoot != null ||
            Environment.GetCommandLineArgs().Contains("--portable") ||
            File.Exists(Path.Combine(System.AppContext.BaseDirectory, "portable.flag"));

        public static string DataDir
        {
            get
            {
                string dir;
                if (Portable)
                {
                    dir = _portableRoot ?? Path.Combine(System.AppContext.BaseDirectory, "WordEasyData");
                }
                else
                {
                    dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WordEasy");
                }
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void SetPortableRoot(string root) => _portableRoot = root;

        public static string ConfigFile => Path.Combine(DataDir, "config.json");
        public static string HistoryFile => Path.Combine(DataDir, "history.json");
        public static string WordbookFile => Path.Combine(DataDir, "wordbook.json");
        public static string LogFile => Path.Combine(DataDir, "app.log");
    }

    public static class Store
    {
        private static readonly object Sync = new();
        public static Config Config { get; private set; } = new();
        public static List<HistoryEntry> History { get; private set; } = new();
        public static List<WordEntry> Wordbook { get; private set; } = new();

        public static void Load()
        {
            lock (Sync)
            {
                try
                {
                    if (File.Exists(Paths.ConfigFile))
                    {
                        Config = JsonSerializer.Deserialize<Config>(File.ReadAllText(Paths.ConfigFile)) ?? new Config();
                    }
                }
                catch { Config = new Config(); }

                try
                {
                    if (File.Exists(Paths.HistoryFile))
                    {
                        History = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(Paths.HistoryFile)) ?? new();
                    }
                }
                catch { History = new(); }

                try
                {
                    if (File.Exists(Paths.WordbookFile))
                    {
                        Wordbook = JsonSerializer.Deserialize<List<WordEntry>>(File.ReadAllText(Paths.WordbookFile)) ?? new();
                    }
                }
                catch { Wordbook = new(); }
                AssignEntryIDs();
            }
        }

        public static void SaveConfig()
        {
            lock (Sync)
            {
                File.WriteAllText(Paths.ConfigFile, JsonSerializer.Serialize(Config, JsonOptions));
            }
        }

        public static void AddHistory(string text, string translation, string lang, string context)
        {
            lock (Sync)
            {
                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                var entry = History.FirstOrDefault(h => h.Text == text && h.Lang == lang);
                if (entry != null)
                {
                    entry.Count++;
                    entry.LastTime = now;
                    if (!string.IsNullOrWhiteSpace(translation) && !entry.Meanings.Contains(translation))
                    {
                        entry.Meanings.Add(translation);
                    }
                    if (!string.IsNullOrWhiteSpace(context)) entry.Context = context;
                }
                else
                {
                    History.Insert(0, new HistoryEntry
                    {
                        Text = text,
                        Lang = lang,
                        Meanings = string.IsNullOrWhiteSpace(translation) ? new List<string>() : new List<string> { translation },
                        Count = 1,
                        FirstTime = now,
                        LastTime = now,
                        Context = context
                    });
                }
                if (History.Count > 500) History = History.Take(500).ToList();
                File.WriteAllText(Paths.HistoryFile, JsonSerializer.Serialize(History, JsonOptions));
            }
        }

        public static void ClearHistory()
        {
            lock (Sync)
            {
                History.Clear();
                File.WriteAllText(Paths.HistoryFile, "[]");
            }
        }

        public static bool ToggleFavorite(string text, string translation, string lang,
            string phonetic = "", string pos = "", string example = "", string context = "")
        {
            lock (Sync)
            {
                var existing = Wordbook.FirstOrDefault(w => w.Text == text);
                if (existing != null)
                {
                    Wordbook.Remove(existing);
                }
                else
                {
                    Wordbook.Insert(0, new WordEntry
                    {
                        Id = NextEntryID(),
                        Text = text,
                        Phonetic = phonetic ?? "",
                        Pos = pos ?? "",
                        Translation = translation,
                        Example = example ?? "",
                        Context = context ?? "",
                        Lang = lang,
                        Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    });
                }
                File.WriteAllText(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
                return existing == null;
            }
        }

        private static string NextEntryID()
        {
            int max = 0;
            foreach (var entry in Wordbook)
            {
                if (entry.Id != null && entry.Id.StartsWith("vocab_") &&
                    int.TryParse(entry.Id.Substring(6), out int value)) max = Math.Max(max, value);
            }
            return $"vocab_{max + 1:000000}";
        }

        public static void AssignEntryIDs()
        {
            lock (Sync)
            {
                var used = new HashSet<string>(Wordbook.Where(w => !string.IsNullOrEmpty(w.Id)).Select(w => w.Id));
                int next = 1;
                bool changed = false;
                foreach (var entry in Wordbook)
                {
                    if (!string.IsNullOrEmpty(entry.Id)) continue;
                    while (used.Contains($"vocab_{next:000000}")) next++;
                    entry.Id = $"vocab_{next:000000}";
                    used.Add(entry.Id);
                    changed = true;
                }
                if (changed) File.WriteAllText(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
            }
        }

        public static bool IsFavorite(string text)
        {
            lock (Sync) return Wordbook.Any(w => w.Text == text);
        }

        public static void RemoveFavorite(WordEntry entry)
        {
            lock (Sync)
            {
                Wordbook.RemoveAll(w => w.Text == entry.Text);
                File.WriteAllText(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
            }
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static void Log(string message)
        {
            try
            {
                File.AppendAllText(Paths.LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
            catch { }
        }
    }

    public class HistoryEntry
    {
        public string Text { get; set; }
        public string Lang { get; set; }
        public List<string> Meanings { get; set; } = new();
        public int Count { get; set; }
        public string FirstTime { get; set; }
        public string LastTime { get; set; }
        public string Context { get; set; }
    }

    public class WordEntry
    {
        public string Id { get; set; } = "";
        public string Text { get; set; }
        public string Phonetic { get; set; } = "";
        public string Pos { get; set; } = "";
        public string Translation { get; set; }
        public string Example { get; set; } = "";
        public string ExampleTranslation { get; set; } = "";
        public string Context { get; set; } = "";
        public string Source { get; set; } = "";
        public string Lang { get; set; }
        public string Time { get; set; }
        public string Mastery { get; set; } = "Learning";
        public List<string> Tags { get; set; } = new();
    }
}
