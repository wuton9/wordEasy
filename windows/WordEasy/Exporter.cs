using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace WordEasy
{
    public static class Exporter
    {
        // MARK: - CSV

        public static void ExportCsv(string path, List<WordEntry> entries)
        {
            var builder = new StringBuilder();
            builder.Append("entry_id,word,phonetic,part_of_speech,definition,example_sentence,example_translation,original_context,source,date_added,mastery,tags\r\n");
            foreach (var entry in entries)
            {
                var row = new[]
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
                builder.Append(string.Join(",", row.Select(CsvField))).Append("\r\n");
            }
            var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            bytes.AddRange(Encoding.UTF8.GetBytes(builder.ToString()));
            File.WriteAllBytes(path, bytes.ToArray());
        }

        private static string CsvField(string value)
        {
            value ??= "";
            value = value.Replace("\r\n", "\n");
            if (value.Length > 0 && "=+-@".IndexOf(value[0]) >= 0) value = "'" + value;
            if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            {
                value = "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }

        private static string DateOnly(string time)
        {
            if (!string.IsNullOrWhiteSpace(time) && time.Length >= 10) return time.Substring(0, 10);
            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        // MARK: - APKG

        public static void ExportApkg(string path, List<WordEntry> entries)
        {
            string temp = Path.Combine(Path.GetTempPath(), "wodeyi-apkg-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string dbPath = Path.Combine(temp, "collection.anki2");
                using (var connection = new SqliteConnection("Data Source=" + dbPath))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = Schema;
                        command.ExecuteNonQuery();
                    }

                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    long modelId = now * 1000;
                    var model = BuildModel(modelId, now);
                    var decks = BuildDecks(now);
                    var dconf = BuildDconf();

                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "INSERT INTO col VALUES (1,$crt,$mod,$scm,11,0,0,0,'{}',$models,$decks,$dconf,'{}')";
                        command.Parameters.AddWithValue("$crt", now);
                        command.Parameters.AddWithValue("$mod", now);
                        command.Parameters.AddWithValue("$scm", now);
                        command.Parameters.AddWithValue("$models", JsonSerializer.Serialize(model));
                        command.Parameters.AddWithValue("$decks", JsonSerializer.Serialize(decks));
                        command.Parameters.AddWithValue("$dconf", JsonSerializer.Serialize(dconf));
                        command.ExecuteNonQuery();
                    }

                    for (int i = 0; i < entries.Count; i++)
                    {
                        var entry = entries[i];
                        string fields = string.Join("\u001f", new[]
                        {
                            entry.Text ?? "",
                            entry.Phonetic ?? "",
                            entry.Translation ?? "",
                            ExampleText(entry),
                            entry.Context ?? ""
                        });
                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText = "INSERT INTO notes VALUES ($id,$guid,$mid,$mod,0,' ',$flds,$sfld,$csum,0,'')";
                            command.Parameters.AddWithValue("$id", now * 1000 + i);
                            command.Parameters.AddWithValue("$guid", Guid.NewGuid().ToString());
                            command.Parameters.AddWithValue("$mid", modelId);
                            command.Parameters.AddWithValue("$mod", now);
                            command.Parameters.AddWithValue("$flds", fields);
                            command.Parameters.AddWithValue("$sfld", entry.Text ?? "");
                            command.Parameters.AddWithValue("$csum", Checksum(entry.Text ?? ""));
                            command.ExecuteNonQuery();
                        }
                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText = "INSERT INTO cards VALUES ($id,$nid,1,0,$mod,0,0,0,$due,0,0,0,0,0,0,0,0,'')";
                            command.Parameters.AddWithValue("$id", now * 1000 + i);
                            command.Parameters.AddWithValue("$nid", now * 1000 + i);
                            command.Parameters.AddWithValue("$mod", now);
                            command.Parameters.AddWithValue("$due", i + 1);
                            command.ExecuteNonQuery();
                        }
                    }
                }

                string mediaPath = Path.Combine(temp, "media");
                File.WriteAllText(mediaPath, "{}");

                if (File.Exists(path)) File.Delete(path);
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                zip.CreateEntryFromFile(dbPath, "collection.anki2", CompressionLevel.Optimal);
                zip.CreateEntryFromFile(mediaPath, "media", CompressionLevel.Optimal);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static string ExampleText(WordEntry entry)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(entry.Example)) parts.Add(entry.Example);
            if (!string.IsNullOrWhiteSpace(entry.ExampleTranslation)) parts.Add(entry.ExampleTranslation);
            return string.Join(" — ", parts);
        }

        private static int Checksum(string text)
        {
            using var sha1 = SHA1.Create();
            var hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(text));
            uint value = 0;
            for (int i = 0; i < 4; i++) value = (value << 8) | hash[i];
            return (int)(value & 0x7FFFFFFF);
        }

        private static Dictionary<string, object> BuildModel(long modelId, long now)
        {
            var fields = new[] { "Word", "Phonetic", "Definition", "Example", "Context" }
                .Select((name, index) => new Dictionary<string, object>
                {
                    ["name"] = name,
                    ["ord"] = index,
                    ["sticky"] = false,
                    ["rtl"] = false,
                    ["font"] = "Arial",
                    ["size"] = 20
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
                ["flds"] = fields,
                ["css"] = ".card{font-family:Arial;font-size:20px;text-align:left;color:#222}.word{font-size:26px;font-weight:bold}.phonetic{color:#888}.def{margin-top:8px}.example{color:#666;font-size:16px}.context{color:#999;font-size:14px;margin-top:6px}",
                ["latexPre"] = "\\documentclass[12pt]{article}\\special{papersize=3in,5in}\\usepackage[utf8]{inputenc}\\usepackage{amssymb,amsmath}\\pagestyle{empty}\\setlength{\\parindent}{0in}\\begin{document}",
                ["latexPost"] = "\\end{document}",
                ["tags"] = new List<string>(),
                ["vers"] = new List<object>()
            };
        }

        private static Dictionary<string, object> BuildDecks(long now) => new()
        {
            ["1"] = new Dictionary<string, object>
            {
                ["id"] = 1,
                ["name"] = "沃得易",
                ["desc"] = "",
                ["mod"] = now,
                ["usn"] = 0,
                ["collapsed"] = false,
                ["browserCollapsed"] = false,
                ["newToday"] = new[] { 0, 0 },
                ["revToday"] = new[] { 0, 0 },
                ["lrnToday"] = new[] { 0, 0 },
                ["timeToday"] = new[] { 0, 0 },
                ["dyn"] = 0,
                ["conf"] = 1,
                ["extendNew"] = 10,
                ["extendRev"] = 50
            }
        };

        private static Dictionary<string, object> BuildDconf() => new()
        {
            ["1"] = new Dictionary<string, object>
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
                    ["delays"] = new[] { 1, 10 },
                    ["ints"] = new[] { 1, 4, 7 },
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
                    ["delays"] = new[] { 10 },
                    ["mult"] = 0,
                    ["minInt"] = 1,
                    ["leechFails"] = 8,
                    ["leechAction"] = 0
                }
            }
        };

        private const string Schema = @"
CREATE TABLE col (id integer primary key, crt integer not null, mod integer not null, scm integer not null, ver integer not null, dty integer not null, usn integer not null, ls integer not null, conf text not null, models text not null, decks text not null, dconf text not null, tags text not null);
CREATE TABLE notes (id integer primary key, guid text not null, mid integer not null, mod integer not null, usn integer not null, tags text not null, flds text not null, sfld integer not null, csum integer not null, flags integer not null, data text not null);
CREATE TABLE cards (id integer primary key, nid integer not null, did integer not null, ord integer not null, mod integer not null, usn integer not null, type integer not null, queue integer not null, due integer not null, ivl integer not null, factor integer not null, reps integer not null, lapses integer not null, left integer not null, odue integer not null, odid integer not null, flags integer not null, data text not null);
CREATE TABLE revlog (id integer primary key, cid integer not null, usn integer not null, ease integer not null, ivl integer not null, lastIvl integer not null, factor integer not null, time integer not null, type integer not null);
CREATE TABLE graves (usn integer not null, oid integer not null, type integer not null);
CREATE INDEX ix_notes_usn on notes (usn);
CREATE INDEX ix_cards_usn on cards (usn);
CREATE INDEX ix_revlog_usn on revlog (usn);
CREATE INDEX ix_cards_nid on cards (nid);
CREATE INDEX ix_cards_sched on cards (did, queue, due);
CREATE INDEX ix_revlog_cid on revlog (cid);
CREATE INDEX ix_notes_csum on notes (csum);
";

        // MARK: - PDF

        public static void ExportPdf(string path, List<WordEntry> entries)
        {
            const int pageWidth = 1240;
            const int pageHeight = 1754;
            const int perPage = 9;
            var pages = new List<byte[]>();
            int total = entries.Count;
            int index = 0;
            int pageNumber = 1;
            int end = 0;
            do
            {
                using var bitmap = new Bitmap(pageWidth, pageHeight);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    using var titleFont = new Font("Microsoft YaHei UI", 34, FontStyle.Bold);
                    using var subtitleFont = new Font("Microsoft YaHei UI", 16);
                    using var wordFont = new Font("Microsoft YaHei UI", 26, FontStyle.Bold);
                    using var phoneticFont = new Font("Microsoft YaHei UI", 16);
                    using var defFont = new Font("Microsoft YaHei UI", 20);
                    using var exampleFont = new Font("Microsoft YaHei UI", 16);
                    using var gray = new SolidBrush(Color.Gray);
                    using var dark = new SolidBrush(Color.Black);
                    using var line = new Pen(Color.FromArgb(220, 220, 220), 1.5f);

                    graphics.DrawString("沃得易 单词本", titleFont, dark, 80, 70);
                    graphics.DrawString($"共 {total} 个词条 · 第 {pageNumber} 页", subtitleFont, gray, 80, 120);

                    float y = 190;
                    end = Math.Min(total, index + perPage);
                    for (int i = index; i < end; i++)
                    {
                        var entry = entries[i];
                        graphics.DrawString(entry.Text ?? "", wordFont, dark, 80, y);
                        if (!string.IsNullOrWhiteSpace(entry.Phonetic))
                        {
                            var size = graphics.MeasureString(entry.Text ?? "", wordFont);
                            graphics.DrawString(entry.Phonetic, phoneticFont, gray, 80 + size.Width + 12, y + 10);
                        }
                        y += 40;
                        string definition = string.IsNullOrWhiteSpace(entry.Pos)
                            ? entry.Translation ?? ""
                            : entry.Pos + "  " + entry.Translation;
                        graphics.DrawString(definition, defFont, dark, new RectangleF(80, y, 1080, 70));
                        y += 56;
                        if (!string.IsNullOrWhiteSpace(entry.Example))
                        {
                            graphics.DrawString("例：" + entry.Example, exampleFont, gray, new RectangleF(80, y, 1080, 50));
                            y += 40;
                        }
                        graphics.DrawLine(line, 80, y, 1160, y);
                        y += 34;
                    }
                }
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Jpeg);
                pages.Add(stream.ToArray());
                index = end;
                pageNumber++;
            } while (index < total);

            WriteImagePdf(path, pages, pageWidth, pageHeight);
        }

        private static void WriteImagePdf(string path, List<byte[]> jpegs, int width, int height)
        {
            using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
            var objectBytes = new List<byte[]>();

            objectBytes.Add(Encoding.ASCII.GetBytes("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"));
            int pageCount = jpegs.Count;
            var kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{4 + i * 3} 0 R"));
            objectBytes.Add(Encoding.ASCII.GetBytes($"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pageCount} >>\nendobj\n"));
            objectBytes.Add(Encoding.ASCII.GetBytes("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n"));

            for (int i = 0; i < pageCount; i++)
            {
                int pageObj = 4 + i * 3;
                int contentObj = pageObj + 1;
                int imageObj = pageObj + 2;
                objectBytes.Add(Encoding.ASCII.GetBytes(
                    $"{pageObj} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /XObject << /Im0 {imageObj} 0 R >> /Font << /F1 3 0 R >> >> /Contents {contentObj} 0 R >>\nendobj\n"));
                string content = $"q {width} 0 0 {height} 0 0 cm /Im0 Do Q";
                objectBytes.Add(Encoding.ASCII.GetBytes(
                    $"{contentObj} 0 obj\n<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n"));

                var image = jpegs[i];
                var header = Encoding.ASCII.GetBytes(
                    $"{imageObj} 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {image.Length} >>\nstream\n");
                var tail = Encoding.ASCII.GetBytes("\nendstream\nendobj\n");
                var buffer = new byte[header.Length + image.Length + tail.Length];
                Buffer.BlockCopy(header, 0, buffer, 0, header.Length);
                Buffer.BlockCopy(image, 0, buffer, header.Length, image.Length);
                Buffer.BlockCopy(tail, 0, buffer, header.Length + image.Length, tail.Length);
                objectBytes.Add(buffer);
            }

            output.Write(Encoding.ASCII.GetBytes("%PDF-1.4\n"));
            var offsets = new long[objectBytes.Count + 1];
            for (int i = 0; i < objectBytes.Count; i++)
            {
                offsets[i + 1] = output.Position;
                output.Write(objectBytes[i], 0, objectBytes[i].Length);
            }
            long xref = output.Position;
            output.Write(Encoding.ASCII.GetBytes($"xref\n0 {objectBytes.Count + 1}\n"));
            output.Write(Encoding.ASCII.GetBytes("0000000000 65535 f \n"));
            for (int i = 1; i <= objectBytes.Count; i++)
            {
                output.Write(Encoding.ASCII.GetBytes($"{offsets[i]:D10} 00000 n \n"));
            }
            output.Write(Encoding.ASCII.GetBytes(
                $"trailer\n<< /Size {objectBytes.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        }
    }
}
