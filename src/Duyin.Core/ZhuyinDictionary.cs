namespace Duyin.Core;

/// <summary>字詞 → 注音（候補を複数持てる）の辞書。</summary>
public sealed class ZhuyinDictionary
{
    /// <summary>注音の音節区切り（辞書と同じ全角スペース）。</summary>
    public const char SyllableSeparator = '　';

    private readonly Dictionary<string, List<string>> _entries = new(StringComparer.Ordinal);

    /// <summary>登録されている最長の見出し語の長さ（UTF-16 単位）。</summary>
    public int MaxWordLength { get; private set; }

    public int Count => _entries.Count;

    /// <summary>読みを追加する。同じ読みが既にある場合は無視する（先に追加したものが優先順位が高い）。</summary>
    public void Add(string word, string reading)
    {
        if (string.IsNullOrEmpty(word) || string.IsNullOrWhiteSpace(reading)) return;
        if (!_entries.TryGetValue(word, out var list))
        {
            list = new List<string>(1);
            _entries.Add(word, list);
            if (word.Length > MaxWordLength) MaxWordLength = word.Length;
        }
        if (!list.Contains(reading, StringComparer.Ordinal)) list.Add(reading);
    }

    public bool TryGetReadings(string word, out IReadOnlyList<string> readings)
    {
        if (_entries.TryGetValue(word, out var list))
        {
            readings = list;
            return true;
        }
        readings = [];
        return false;
    }

    internal bool TryGetReadings(ReadOnlySpan<char> word, out IReadOnlyList<string> readings)
    {
        var lookup = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        if (lookup.TryGetValue(word, out var list))
        {
            readings = list;
            return true;
        }
        readings = [];
        return false;
    }
}
