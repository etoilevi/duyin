namespace Duyin;

/// <summary>辞書ファイルの場所を探す。</summary>
internal static class DictionaryLocator
{
    /// <summary>
    /// 1. 設定ファイルの dictionaryPath（存在する場合）
    /// 2. 実行ファイルと同じフォルダ、またはその下の dict フォルダにある dict_concised*.xlsx / *.zip
    ///    （ファイル名に日付が入っているので名前の降順で新しいものを優先）
    /// </summary>
    public static string? Find(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            string path = Environment.ExpandEnvironmentVariables(configuredPath.Trim());
            if (!Path.IsPathRooted(path)) path = Path.Combine(AppContext.BaseDirectory, path);
            if (File.Exists(path)) return path;
        }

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
}
