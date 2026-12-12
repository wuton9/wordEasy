using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace WordEasy;

public static class Exporter
{
	private const string Schema = "\nCREATE TABLE col (id integer primary key, crt integer not null, mod integer not null, scm integer not null, ver integer not null, dty integer not null, usn integer not null, ls integer not null, conf text not null, models text not null, decks text not null, dconf text not null, tags text not null);\nCREATE TABLE notes (id integer primary key, guid text not null, mid integer not null, mod integer not null, usn integer not null, tags text not null, flds text not null, sfld integer not null, csum integer not null, flags integer not null, data text not null);\nCREATE TABLE cards (id integer primary key, nid integer not null, did integer not null, ord integer not null, mod integer not null, usn integer not null, type integer not null, queue integer not null, due integer not null, ivl integer not null, factor integer not null, reps integer not null, lapses integer not null, left integer not null, odue integer not null, odid integer not null, flags integer not null, data text not null);\nCREATE TABLE revlog (id integer primary key, cid integer not null, usn integer not null, ease integer not null, ivl integer not null, lastIvl integer not null, factor integer not null, time integer not null, type integer not null);\nCREATE TABLE graves (usn integer not null, oid integer not null, type integer not null);\nCREATE INDEX ix_notes_usn on notes (usn);\nCREATE INDEX ix_cards_usn on cards (usn);\nCREATE INDEX ix_revlog_usn on revlog (usn);\nCREATE INDEX ix_cards_nid on cards (nid);\nCREATE INDEX ix_cards_sched on cards (did, queue, due);\nCREATE INDEX ix_revlog_cid on revlog (cid);\nCREATE INDEX ix_notes_csum on notes (csum);\n";

	public static void ExportCsv(string path, List<WordEntry> entries)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("entry_id,word,phonetic,part_of_speech,definition,example_sentence,example_translation,original_context,source,date_added,mastery,tags\r\n");
		foreach (WordEntry entry in entries)
		{
			string[] source = new string[12]
			{
				entry.Id,
				entry.Text,
				entry.Phonetic,
				entry.Pos,
				entry.Translation,
				entry.Example,
				entry.ExampleTranslation,
				entry.Context,
				entry.Source,
				DateOnly(entry.Time),
				string.IsNullOrWhiteSpace(entry.Mastery) ? "Learning" : entry.Mastery,
				string.Join(";", entry.Tags ?? new List<string>())
			};
			stringBuilder.Append(string.Join(",", source.Select(CsvField))).Append("\r\n");
		}
		List<byte> list = new List<byte> { 239, 187, 191 };
		list.AddRange(Encoding.UTF8.GetBytes(stringBuilder.ToString()));
		File.WriteAllBytes(path, list.ToArray());
	}

	private static string CsvField(string value)
	{
		if (value == null)
		{
			value = "";
		}
		value = value.Replace("\r\n", "\n");
		if (value.Length > 0 && "=+-@".IndexOf(value[0]) >= 0)
		{
			value = "'" + value;
		}
		if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
		{
			value = "\"" + value.Replace("\"", "\"\"") + "\"";
		}
		return value;
	}

	private static string DateOnly(string time)
	{
		if (!string.IsNullOrWhiteSpace(time) && time.Length >= 10)
		{
			return time.Substring(0, 10);
		}
		return DateTime.Now.ToString("yyyy-MM-dd");
	}

	public static void ExportApkg(string path, List<WordEntry> entries)
	{
		string text = Path.Combine(Path.GetTempPath(), "wodeyi-apkg-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "collection.anki2");
			// FIX: Microsoft.Data.Sqlite pools connections by default, so closing the
			// connection left the file locked and CreateEntryFromFile failed with
			// "file is being used by another process". Disable pooling for this file.
			using (SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + text2 + ";Pooling=False"))
			{
				sqliteConnection.Open();
				using (SqliteCommand sqliteCommand = sqliteConnection.CreateCommand())
				{
					sqliteCommand.CommandText = "\nCREATE TABLE col (id integer primary key, crt integer not null, mod integer not null, scm integer not null, ver integer not null, dty integer not null, usn integer not null, ls integer not null, conf text not null, models text not null, decks text not null, dconf text not null, tags text not null);\nCREATE TABLE notes (id integer primary key, guid text not null, mid integer not null, mod integer not null, usn integer not null, tags text not null, flds text not null, sfld integer not null, csum integer not null, flags integer not null, data text not null);\nCREATE TABLE cards (id integer primary key, nid integer not null, did integer not null, ord integer not null, mod integer not null, usn integer not null, type integer not null, queue integer not null, due integer not null, ivl integer not null, factor integer not null, reps integer not null, lapses integer not null, left integer not null, odue integer not null, odid integer not null, flags integer not null, data text not null);\nCREATE TABLE revlog (id integer primary key, cid integer not null, usn integer not null, ease integer not null, ivl integer not null, lastIvl integer not null, factor integer not null, time integer not null, type integer not null);\nCREATE TABLE graves (usn integer not null, oid integer not null, type integer not null);\nCREATE INDEX ix_notes_usn on notes (usn);\nCREATE INDEX ix_cards_usn on cards (usn);\nCREATE INDEX ix_revlog_usn on revlog (usn);\nCREATE INDEX ix_cards_nid on cards (nid);\nCREATE INDEX ix_cards_sched on cards (did, queue, due);\nCREATE INDEX ix_revlog_cid on revlog (cid);\nCREATE INDEX ix_notes_csum on notes (csum);\n";
					sqliteCommand.ExecuteNonQuery();
				}
				long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				long num2 = num * 1000;
				// FIX: col.models must be a map keyed by model id ("{ \"<id>\": {model} }").
				// The previous code stored the bare model object, so Anki could not find the
				// model referenced by notes.mid and refused to import the package.
				Dictionary<string, object> value = new Dictionary<string, object>
				{
					[num2.ToString()] = BuildModel(num2, num)
				};
				Dictionary<string, object> value2 = BuildDecks(num);
				Dictionary<string, object> value3 = BuildDconf();
				using (SqliteCommand sqliteCommand2 = sqliteConnection.CreateCommand())
				{
					sqliteCommand2.CommandText = "INSERT INTO col VALUES (1,$crt,$mod,$scm,11,0,0,0,'{}',$models,$decks,$dconf,'{}')";
					sqliteCommand2.Parameters.AddWithValue("$crt", num);
					sqliteCommand2.Parameters.AddWithValue("$mod", num);
					sqliteCommand2.Parameters.AddWithValue("$scm", num);
					sqliteCommand2.Parameters.AddWithValue("$models", JsonSerializer.Serialize(value));
					sqliteCommand2.Parameters.AddWithValue("$decks", JsonSerializer.Serialize(value2));
					sqliteCommand2.Parameters.AddWithValue("$dconf", JsonSerializer.Serialize(value3));
					sqliteCommand2.ExecuteNonQuery();
				}
				for (int i = 0; i < entries.Count; i++)
				{
					WordEntry wordEntry = entries[i];
					string value4 = string.Join("\u001f", wordEntry.Text ?? "", wordEntry.Phonetic ?? "", wordEntry.Translation ?? "", ExampleText(wordEntry), wordEntry.Context ?? "");
					using (SqliteCommand sqliteCommand3 = sqliteConnection.CreateCommand())
					{
						sqliteCommand3.CommandText = "INSERT INTO notes VALUES ($id,$guid,$mid,$mod,0,' ',$flds,$sfld,$csum,0,'')";
						sqliteCommand3.Parameters.AddWithValue("$id", num * 1000 + i);
						sqliteCommand3.Parameters.AddWithValue("$guid", Guid.NewGuid().ToString());
						sqliteCommand3.Parameters.AddWithValue("$mid", num2);
						sqliteCommand3.Parameters.AddWithValue("$mod", num);
						sqliteCommand3.Parameters.AddWithValue("$flds", value4);
						sqliteCommand3.Parameters.AddWithValue("$sfld", wordEntry.Text ?? "");
						sqliteCommand3.Parameters.AddWithValue("$csum", Checksum(wordEntry.Text ?? ""));
						sqliteCommand3.ExecuteNonQuery();
					}
					using SqliteCommand sqliteCommand4 = sqliteConnection.CreateCommand();
					sqliteCommand4.CommandText = "INSERT INTO cards VALUES ($id,$nid,1,0,$mod,0,0,0,$due,0,0,0,0,0,0,0,0,'')";
					sqliteCommand4.Parameters.AddWithValue("$id", num * 1000 + i);
					sqliteCommand4.Parameters.AddWithValue("$nid", num * 1000 + i);
					sqliteCommand4.Parameters.AddWithValue("$mod", num);
					sqliteCommand4.Parameters.AddWithValue("$due", i + 1);
					sqliteCommand4.ExecuteNonQuery();
				}
			}
			string text3 = Path.Combine(text, "media");
			File.WriteAllText(text3, "{}");
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			using ZipArchive destination = ZipFile.Open(path, ZipArchiveMode.Create);
			destination.CreateEntryFromFile(text2, "collection.anki2", CompressionLevel.Optimal);
			destination.CreateEntryFromFile(text3, "media", CompressionLevel.Optimal);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static string ExampleText(WordEntry entry)
	{
		List<string> list = new List<string>();
		if (!string.IsNullOrWhiteSpace(entry.Example))
		{
			list.Add(entry.Example);
		}
		if (!string.IsNullOrWhiteSpace(entry.ExampleTranslation))
		{
			list.Add(entry.ExampleTranslation);
		}
		return string.Join(" — ", list);
	}

	private static int Checksum(string text)
	{
		using SHA1 sHA = SHA1.Create();
		byte[] array = sHA.ComputeHash(Encoding.UTF8.GetBytes(text));
		uint num = 0u;
		for (int i = 0; i < 4; i++)
		{
			num = (num << 8) | array[i];
		}
		return (int)(num & 0x7FFFFFFF);
	}

	private static Dictionary<string, object> BuildModel(long modelId, long now)
	{
		List<Dictionary<string, object>> value = new string[5] { "Word", "Phonetic", "Definition", "Example", "Context" }.Select((string name, int index) => new Dictionary<string, object>
		{
			["name"] = name,
			["ord"] = index,
			["sticky"] = false,
			["rtl"] = false,
			["font"] = "Arial",
			["size"] = 20,
			["media"] = new List<object>()
		}).ToList();
		return new Dictionary<string, object>
		{
			["id"] = modelId,
			["name"] = "WordEasy",
			["type"] = 0,
			["mod"] = now,
			["usn"] = 0,
			["sortf"] = 0,
			["did"] = 1,
			["tmpls"] = new List<object>
			{
				new Dictionary<string, object>
				{
					["name"] = "Card 1",
					["ord"] = 0,
					["qfmt"] = "<div class=word>{{Word}}</div><div class=phonetic>{{Phonetic}}</div>",
					["afmt"] = "{{FrontSide}}<hr id=answer><div class=def>{{Definition}}</div><div class=example>{{Example}}</div><div class=context>{{Context}}</div>",
					["bqfmt"] = "",
					["bafmt"] = "",
					["did"] = null
				}
			},
			["flds"] = value,
			["req"] = new List<object>
			{
				new object[3] { 0, "any", new List<object> { 0 } }
			},
			["css"] = ".card{font-family:Arial;font-size:20px;text-align:left;color:#222}.word{font-size:26px;font-weight:bold}.phonetic{color:#888}.def{margin-top:8px}.example{color:#666;font-size:16px}.context{color:#999;font-size:14px;margin-top:6px}",
			["latexPre"] = "\\documentclass[12pt]{article}\\special{papersize=3in,5in}\\usepackage[utf8]{inputenc}\\usepackage{amssymb,amsmath}\\pagestyle{empty}\\setlength{\\parindent}{0in}\\begin{document}",
			["latexPost"] = "\\end{document}",
			["tags"] = new List<string>(),
			["vers"] = new List<object>()
		};
	}

	private static Dictionary<string, object> BuildDecks(long now)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary["1"] = new Dictionary<string, object>
		{
			["id"] = 1,
			["name"] = "沃得易",
			["desc"] = "",
			["mod"] = now,
			["usn"] = 0,
			["collapsed"] = false,
			["browserCollapsed"] = false,
			["newToday"] = new int[2],
			["revToday"] = new int[2],
			["lrnToday"] = new int[2],
			["timeToday"] = new int[2],
			["dyn"] = 0,
			["conf"] = 1,
			["extendNew"] = 10,
			["extendRev"] = 50
		};
		return dictionary;
	}

	private static Dictionary<string, object> BuildDconf()
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary["1"] = new Dictionary<string, object>
		{
			["id"] = 1,
			["name"] = "Default",
			["mod"] = 0,
			["usn"] = 0,
			["maxTaken"] = 60,
			["autoplay"] = true,
			["timer"] = 0,
			["replayq"] = true,
			["dyn"] = false,
			["new"] = new Dictionary<string, object>
			{
				["delays"] = new int[2] { 1, 10 },
				["ints"] = new int[3] { 1, 4, 7 },
				["initialFactor"] = 2500,
				["order"] = 1,
				["perDay"] = 20,
				["bury"] = true
			},
			["rev"] = new Dictionary<string, object>
			{
				["perDay"] = 200,
				["ease4"] = 1.3,
				["fuzz"] = 0.05,
				["minSpace"] = 1,
				["ivlFct"] = 1,
				["maxIvl"] = 36500,
				["bury"] = true,
				["hardFactor"] = 1.2
			},
			["lapse"] = new Dictionary<string, object>
			{
				["delays"] = new int[1] { 10 },
				["mult"] = 0,
				["minInt"] = 1,
				["leechFails"] = 8,
				["leechAction"] = 0
			}
		};
		return dictionary;
	}

	public static void ExportPdf(string path, List<WordEntry> entries)
	{
		List<List<WordEntry>> pages = Paginate(entries);
		List<byte[]> list = new List<byte[]>();
		int count = entries.Count;
		int num2 = 1;
		foreach (List<WordEntry> page in pages)
		{
			using Bitmap bitmap = new Bitmap(1240, 1754);
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(Color.White);
				graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
				using Font font = new Font("Microsoft YaHei UI", 34f, FontStyle.Bold);
				using Font font2 = new Font("Microsoft YaHei UI", 16f);
				using Font font3 = new Font("Microsoft YaHei UI", 26f, FontStyle.Bold);
				using Font font4 = new Font("Microsoft YaHei UI", 16f);
				using Font font5 = new Font("Microsoft YaHei UI", 20f);
				using Font font6 = new Font("Microsoft YaHei UI", 16f);
				using SolidBrush brush = new SolidBrush(Color.Gray);
				using SolidBrush brush2 = new SolidBrush(Color.Black);
				using Pen pen = new Pen(Color.FromArgb(220, 220, 220), 1.5f);
				graphics.DrawString("沃得易 单词本", font, brush2, 80f, 70f);
				graphics.DrawString($"共 {count} 个词条 · 第 {num2} 页", font2, brush, 80f, 120f);
				float num4 = 190f;
				foreach (WordEntry wordEntry in page)
				{
					graphics.DrawString(wordEntry.Text ?? "", font3, brush2, 80f, num4);
					if (!string.IsNullOrWhiteSpace(wordEntry.Phonetic))
					{
						SizeF sizeF = graphics.MeasureString(wordEntry.Text ?? "", font3);
						graphics.DrawString(wordEntry.Phonetic, font4, brush, 80f + sizeF.Width + 12f, num4 + 10f);
					}
					num4 += 40f;
					// FIX: measure the wrapped text and grow the box instead of clipping it
					// into a fixed 70px rectangle.
					string s = DefinitionText(wordEntry);
					float defHeight = Math.Max(56f, graphics.MeasureString(s, font5, new SizeF(1080f, 10000f)).Height + 6f);
					graphics.DrawString(s, font5, brush2, new RectangleF(80f, num4, 1080f, defHeight));
					num4 += defHeight;
					if (!string.IsNullOrWhiteSpace(wordEntry.Example))
					{
						float exHeight = Math.Max(40f, graphics.MeasureString("例：" + wordEntry.Example, font6, new SizeF(1080f, 10000f)).Height + 6f);
						graphics.DrawString("例：" + wordEntry.Example, font6, brush, new RectangleF(80f, num4, 1080f, exHeight));
						num4 += exHeight;
					}
					graphics.DrawLine(pen, 80f, num4, 1160f, num4);
					num4 += 34f;
				}
			}
			using MemoryStream memoryStream = new MemoryStream();
			bitmap.Save(memoryStream, ImageFormat.Jpeg);
			list.Add(memoryStream.ToArray());
			num2++;
		}
		WriteImagePdf(path, list, 1240, 1754);
	}

	private static string DefinitionText(WordEntry entry)
	{
		return string.IsNullOrWhiteSpace(entry.Pos) ? (entry.Translation ?? "") : (entry.Pos + "  " + entry.Translation);
	}

	private static List<List<WordEntry>> Paginate(List<WordEntry> entries)
	{
		List<List<WordEntry>> pages = new List<List<WordEntry>>();
		List<WordEntry> current = new List<WordEntry>();
		using Bitmap probe = new Bitmap(2, 2);
		using Graphics graphics = Graphics.FromImage(probe);
		using Font font5 = new Font("Microsoft YaHei UI", 20f);
		using Font font6 = new Font("Microsoft YaHei UI", 16f);
		float num = 190f;
		const float bottom = 1704f;
		foreach (WordEntry entry in entries)
		{
			float num2 = 40f + Math.Max(56f, graphics.MeasureString(DefinitionText(entry), font5, new SizeF(1080f, 10000f)).Height + 6f);
			if (!string.IsNullOrWhiteSpace(entry.Example))
			{
				num2 += Math.Max(40f, graphics.MeasureString("例：" + entry.Example, font6, new SizeF(1080f, 10000f)).Height + 6f);
			}
			num2 += 34f;
			if (current.Count > 0 && num + num2 > bottom)
			{
				pages.Add(current);
				current = new List<WordEntry>();
				num = 190f;
			}
			current.Add(entry);
			num += num2;
		}
		if (current.Count > 0 || pages.Count == 0)
		{
			pages.Add(current);
		}
		return pages;
	}

	private static void WriteImagePdf(string path, List<byte[]> jpegs, int width, int height)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Create, FileAccess.Write);
		List<byte[]> list = new List<byte[]>();
		list.Add(Encoding.ASCII.GetBytes("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"));
		int count = jpegs.Count;
		string value = string.Join(" ", from i in Enumerable.Range(0, count)
			select $"{4 + i * 3} 0 R");
		list.Add(Encoding.ASCII.GetBytes($"2 0 obj\n<< /Type /Pages /Kids [{value}] /Count {count} >>\nendobj\n"));
		list.Add(Encoding.ASCII.GetBytes("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n"));
		for (int num = 0; num < count; num++)
		{
			int num2 = 4 + num * 3;
			int value2 = num2 + 1;
			int value3 = num2 + 2;
			list.Add(Encoding.ASCII.GetBytes($"{num2} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /XObject << /Im0 {value3} 0 R >> /Font << /F1 3 0 R >> >> /Contents {value2} 0 R >>\nendobj\n"));
			string text = $"q {width} 0 0 {height} 0 0 cm /Im0 Do Q";
			list.Add(Encoding.ASCII.GetBytes($"{value2} 0 obj\n<< /Length {text.Length} >>\nstream\n{text}\nendstream\nendobj\n"));
			byte[] array = jpegs[num];
			byte[] bytes = Encoding.ASCII.GetBytes($"{value3} 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {array.Length} >>\nstream\n");
			byte[] bytes2 = Encoding.ASCII.GetBytes("\nendstream\nendobj\n");
			byte[] array2 = new byte[bytes.Length + array.Length + bytes2.Length];
			Buffer.BlockCopy(bytes, 0, array2, 0, bytes.Length);
			Buffer.BlockCopy(array, 0, array2, bytes.Length, array.Length);
			Buffer.BlockCopy(bytes2, 0, array2, bytes.Length + array.Length, bytes2.Length);
			list.Add(array2);
		}
		fileStream.Write(Encoding.ASCII.GetBytes("%PDF-1.4\n"));
		long[] array3 = new long[list.Count + 1];
		for (int num3 = 0; num3 < list.Count; num3++)
		{
			array3[num3 + 1] = fileStream.Position;
			fileStream.Write(list[num3], 0, list[num3].Length);
		}
		long position = fileStream.Position;
		fileStream.Write(Encoding.ASCII.GetBytes($"xref\n0 {list.Count + 1}\n"));
		fileStream.Write(Encoding.ASCII.GetBytes("0000000000 65535 f \n"));
		for (int num4 = 1; num4 <= list.Count; num4++)
		{
			fileStream.Write(Encoding.ASCII.GetBytes($"{array3[num4]:D10} 00000 n \n"));
		}
		fileStream.Write(Encoding.ASCII.GetBytes($"trailer\n<< /Size {list.Count + 1} /Root 1 0 R >>\nstartxref\n{position}\n%%EOF\n"));
	}
}
