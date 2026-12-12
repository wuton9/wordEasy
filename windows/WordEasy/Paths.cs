using System;
using System.IO;
using System.Linq;

namespace WordEasy;

public static class Paths
{
	private static string _portableRoot;

	public static bool Portable
	{
		get
		{
			if (_portableRoot == null && !Environment.GetCommandLineArgs().Contains("--portable"))
			{
				return File.Exists(Path.Combine(System.AppContext.BaseDirectory, "portable.flag"));
			}
			return true;
		}
	}

	public static string DataDir
	{
		get
		{
			string text = ((!Portable) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WordEasy") : (_portableRoot ?? Path.Combine(System.AppContext.BaseDirectory, "WordEasyData")));
			Directory.CreateDirectory(text);
			return text;
		}
	}

	public static string ConfigFile => Path.Combine(DataDir, "config.json");

	public static string HistoryFile => Path.Combine(DataDir, "history.json");

	public static string WordbookFile => Path.Combine(DataDir, "wordbook.json");

	public static string LogFile => Path.Combine(DataDir, "app.log");

	public static void SetPortableRoot(string root)
	{
		_portableRoot = root;
	}
}
