using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WordEasy;

public static class Store
{
	private static readonly object Sync = new object();

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static Config Config { get; private set; } = new Config();

	public static List<HistoryEntry> History { get; private set; } = new List<HistoryEntry>();

	public static List<WordEntry> Wordbook { get; private set; } = new List<WordEntry>();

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
				Config.Normalize();
			}
			catch
			{
				Config = new Config();
				Config.Normalize();
			}
			try
			{
				if (File.Exists(Paths.HistoryFile))
				{
					History = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(Paths.HistoryFile)) ?? new List<HistoryEntry>();
				}
				// Validate entries loaded from disk: hand-edited or partially-written files
				// previously produced NullReferenceExceptions inside the history window.
				History = History.Where((HistoryEntry h) => h != null && h.Text != null).ToList();
				foreach (HistoryEntry item in History)
				{
					if (item.Meanings == null)
					{
						item.Meanings = new List<string>();
					}
					if (item.Lang == null)
					{
						item.Lang = "";
					}
					if (item.FirstTime == null)
					{
						item.FirstTime = "";
					}
					if (item.LastTime == null)
					{
						item.LastTime = "";
					}
				}
			}
			catch
			{
				History = new List<HistoryEntry>();
			}
			try
			{
				if (File.Exists(Paths.WordbookFile))
				{
					Wordbook = JsonSerializer.Deserialize<List<WordEntry>>(File.ReadAllText(Paths.WordbookFile)) ?? new List<WordEntry>();
				}
				Wordbook = Wordbook.Where((WordEntry w) => w != null && w.Text != null).ToList();
				foreach (WordEntry item2 in Wordbook)
				{
					if (item2.Phonetic == null)
					{
						item2.Phonetic = "";
					}
					if (item2.Pos == null)
					{
						item2.Pos = "";
					}
					if (item2.Example == null)
					{
						item2.Example = "";
					}
					if (item2.ExampleTranslation == null)
					{
						item2.ExampleTranslation = "";
					}
					if (item2.Context == null)
					{
						item2.Context = "";
					}
					if (item2.Source == null)
					{
						item2.Source = "";
					}
					if (item2.Lang == null)
					{
						item2.Lang = "";
					}
					if (item2.Time == null)
					{
						item2.Time = "";
					}
					if (item2.Mastery == null)
					{
						item2.Mastery = "Learning";
					}
					if (item2.Tags == null)
					{
						item2.Tags = new List<string>();
					}
				}
			}
			catch
			{
				Wordbook = new List<WordEntry>();
			}
			AssignEntryIDs();
		}
	}

	public static void SaveConfig()
	{
		lock (Sync)
		{
			WriteJsonAtomic(Paths.ConfigFile, JsonSerializer.Serialize(Config, JsonOptions));
		}
	}

	// Writes through a temp file + rename so a crash/power loss cannot leave a
	// truncated JSON file behind (which previously reset the whole config).
	private static void WriteJsonAtomic(string path, string content)
	{
		string tmp = path + ".tmp";
		File.WriteAllText(tmp, content);
		File.Move(tmp, path, overwrite: true);
	}

	public static void AddHistory(string text, string translation, string lang, string context)
	{
		lock (Sync)
		{
			string text2 = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
			HistoryEntry historyEntry = History.FirstOrDefault((HistoryEntry h) => h.Text == text && h.Lang == lang);
			if (historyEntry != null)
			{
				historyEntry.Count++;
				historyEntry.LastTime = text2;
				if (!string.IsNullOrWhiteSpace(translation) && !historyEntry.Meanings.Contains(translation))
				{
					historyEntry.Meanings.Add(translation);
				}
				if (!string.IsNullOrWhiteSpace(context))
				{
					historyEntry.Context = context;
				}
			}
			else
			{
				History.Insert(0, new HistoryEntry
				{
					Text = text,
					Lang = lang,
					Meanings = (string.IsNullOrWhiteSpace(translation) ? new List<string>() : new List<string> { translation }),
					Count = 1,
					FirstTime = text2,
					LastTime = text2,
					Context = context
				});
			}
			if (History.Count > 500)
			{
				History = History.Take(500).ToList();
			}
			WriteJsonAtomic(Paths.HistoryFile, JsonSerializer.Serialize(History, JsonOptions));
		}
	}

	public static void ClearHistory()
	{
		lock (Sync)
		{
			History.Clear();
			WriteJsonAtomic(Paths.HistoryFile, "[]");
		}
	}

	public static bool ToggleFavorite(string text, string translation, string lang, string phonetic = "", string pos = "", string example = "", string context = "")
	{
		lock (Sync)
		{
			WordEntry wordEntry = Wordbook.FirstOrDefault((WordEntry w) => w.Text == text);
			if (wordEntry != null)
			{
				Wordbook.Remove(wordEntry);
			}
			else
			{
				Wordbook.Insert(0, new WordEntry
				{
					Id = NextEntryID(),
					Text = text,
					Phonetic = (phonetic ?? ""),
					Pos = (pos ?? ""),
					Translation = translation,
					Example = (example ?? ""),
					Context = (context ?? ""),
					Lang = lang,
					Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
				});
			}
			WriteJsonAtomic(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
			return wordEntry == null;
		}
	}

	private static string NextEntryID()
	{
		int num = 0;
		foreach (WordEntry item in Wordbook)
		{
			if (item.Id != null && item.Id.StartsWith("vocab_") && int.TryParse(item.Id.Substring(6), out var result))
			{
				num = Math.Max(num, result);
			}
		}
		return $"vocab_{num + 1:000000}";
	}

	public static void AssignEntryIDs()
	{
		lock (Sync)
		{
			HashSet<string> hashSet = new HashSet<string>(from w in Wordbook
				where !string.IsNullOrEmpty(w.Id)
				select w.Id);
			int num = 1;
			bool flag = false;
			foreach (WordEntry item in Wordbook)
			{
				if (string.IsNullOrEmpty(item.Id))
				{
					while (hashSet.Contains($"vocab_{num:000000}"))
					{
						num++;
					}
					item.Id = $"vocab_{num:000000}";
					hashSet.Add(item.Id);
					flag = true;
				}
			}
			if (flag)
			{
				WriteJsonAtomic(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
			}
		}
	}

	public static bool IsFavorite(string text)
	{
		lock (Sync)
		{
			return Wordbook.Any((WordEntry w) => w.Text == text);
		}
	}

	public static void RemoveFavorite(WordEntry entry)
	{
		lock (Sync)
		{
			Wordbook.RemoveAll((WordEntry w) => w.Text == entry.Text);
			WriteJsonAtomic(Paths.WordbookFile, JsonSerializer.Serialize(Wordbook, JsonOptions));
		}
	}

	public static void Log(string message)
	{
		try
		{
			string path = Paths.LogFile;
			// Keep the log bounded: a misbehaving trigger could otherwise grow it forever.
			FileInfo fileInfo = new FileInfo(path);
			if (fileInfo.Exists && fileInfo.Length > 2000000)
			{
				string text = path + ".1";
				if (File.Exists(text))
				{
					File.Delete(text);
				}
				File.Move(path, text);
			}
			File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
		}
		catch
		{
		}
	}
}
