namespace Duyin;

/// <summary>辞書ファイルの場所を探す・記憶する。</summary>
internal static class DictionaryLocator
{
    private static readonly string SettingsDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duyin");

    private static readonly string SettingsFile = Path.Combine(SettingsDir, "dictionary-path.txt");

    /// <summary>
    /// 1. 以前選択したファイル
    /// 2. 実行ファイルと同じフォルダ、またはその下の dict フォルダにある dict_concised*.xlsx / *.zip
    ///    （ファイル名に日付が入っているので名前の降順で新しいものを優先）
    /// </summary>
    public static string? Find()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                string saved = File.ReadAllText(SettingsFile).Trim();
                if (saved.Length > 0 && File.Exists(saved)) return saved;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        string baseDir = AppContext.BaseDirectory;
        foreach (string dir in new[] { baseDir, Path.Combine(baseDir, "dict") })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (string pattern in new[] { "dict_concised*.xlsx", "dict_concised*.zip" })
            {
                string? found = Directory.EnumerateFiles(dir, pattern)
                    .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (found != null) return found;
            }
        }
        return null;
    }

    public static void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            File.WriteAllText(SettingsFile, path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
