using System.Text;

namespace Duyin.Core;

/// <summary>分割結果の 1 区間。Readings が空なら辞書にない文字列（そのまま出力する）。</summary>
public sealed record Segment(string Text, IReadOnlyList<string> Readings)
{
    public bool IsKnown => Readings.Count > 0;
}

/// <summary>最長一致で文字列を分割し、注音に変換する。</summary>
public sealed class ZhuyinConverter(ZhuyinDictionary dictionary)
{
    /// <summary>候補が複数あるときの区切り。</summary>
    public const string CandidateSeparator = "／";
    public const string CandidateOpen = "（";
    public const string CandidateClose = "）";

    /// <summary>前方最長一致で分割する。辞書にない連続部分は 1 つの区間にまとめる。</summary>
    public IReadOnlyList<Segment> Segment(string text)
    {
        var result = new List<Segment>();
        var unknown = new StringBuilder();
        int maxLen = dictionary.MaxWordLength;
        int i = 0;

        while (i < text.Length)
        {
            int limit = Math.Min(maxLen, text.Length - i);
            bool matched = false;
            for (int len = limit; len >= 1; len--)
            {
                // サロゲートペアの途中で切らない
                if (char.IsHighSurrogate(text[i + len - 1]) && i + len < text.Length && char.IsLowSurrogate(text[i + len]))
                    continue;

                if (dictionary.TryGetReadings(text.AsSpan(i, len), out var readings))
                {
                    FlushUnknown();
                    result.Add(new Segment(text.Substring(i, len), readings));
                    i += len;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                int step = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                unknown.Append(text, i, step);
                i += step;
            }
        }
        FlushUnknown();
        return result;

        void FlushUnknown()
        {
            if (unknown.Length == 0) return;
            result.Add(new Segment(unknown.ToString(), []));
            unknown.Clear();
        }
    }

    /// <summary>
    /// 注音文字列に変換する。
    /// 辞書にある語同士の間は全角スペースで区切り、候補が複数ある語は「（Ａ／Ｂ）」と併記する。
    /// 辞書にない部分（句読点、かな、英数字など）はそのまま出力する。
    /// </summary>
    public string Convert(string text) => Format(Segment(text));

    public static string Format(IReadOnlyList<Segment> segments) =>
        string.Concat(ToRuns(segments).Select(r => r.Text));

    /// <summary>声調で色分けするための断片列に変換する。連結すると <see cref="Format"/> と同じ文字列になる。</summary>
    public IReadOnlyList<TextRun> ConvertToRuns(string text) => ToRuns(Segment(text));

    public static IReadOnlyList<TextRun> ToRuns(IReadOnlyList<Segment> segments)
    {
        var runs = new List<TextRun>();
        Segment? prev = null;
        foreach (var seg in segments)
        {
            if (seg.IsKnown)
            {
                if (prev is { IsKnown: true }) runs.Add(new TextRun(ZhuyinDictionary.SyllableSeparator.ToString(), null));
                if (seg.Readings.Count == 1)
                {
                    runs.AddRange(ZhuyinToneHelper.SplitReading(seg.Readings[0]));
                }
                else
                {
                    runs.Add(new TextRun(CandidateOpen, null));
                    for (int i = 0; i < seg.Readings.Count; i++)
                    {
                        if (i > 0) runs.Add(new TextRun(CandidateSeparator, null));
                        runs.AddRange(ZhuyinToneHelper.SplitReading(seg.Readings[i]));
                    }
                    runs.Add(new TextRun(CandidateClose, null));
                }
            }
            else
            {
                runs.Add(new TextRun(seg.Text, null));
            }
            prev = seg;
        }
        return runs;
    }
}
