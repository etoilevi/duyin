using System.Globalization;

namespace Duyin.Core;

/// <summary>
/// 表示の単位。折り返しでは分割しない。
/// Annotation は注音の上に小さく添える元の文字（null なら添えない）。
/// Word は辞書と一致した語の通し番号（同じ語のブロックは同じ値）。語に属さないブロックは null。
/// </summary>
public sealed record DisplayBlock(string? Annotation, IReadOnlyList<TextRun> Runs, int? Word = null)
{
    public string Text => string.Concat(Runs.Select(r => r.Text));

    public bool IsLineBreak => Annotation is null && Text is "\n" or "\r\n" or "\r";

    /// <summary>区切りの空白だけのブロック（行頭では描かない）。</summary>
    public bool IsWhiteSpace => Annotation is null && !IsLineBreak && string.IsNullOrWhiteSpace(Text);
}

public static class DisplayBlockBuilder
{
    /// <summary>
    /// 分割結果を表示ブロックに変換する。全ブロックの Runs を連結すると
    /// <see cref="ZhuyinConverter.ToRuns"/> と同じになる。
    /// </summary>
    /// <remarks>
    /// - 読みが 1 つで、文字数と音節数が一致する語は 1 文字ずつ（漢字の真下に音節）のブロックにする
    /// - 候補が複数ある語や兒化（「頭兒」→「ㄊㄡˊㄦ」）などは、語全体を 1 ブロックにする
    /// - 辞書にない部分は 1 文字ずつのブロック（元の文字は添えない）
    /// </remarks>
    public static IReadOnlyList<DisplayBlock> Build(IReadOnlyList<Segment> segments, CandidateFormat? format = null)
    {
        format ??= CandidateFormat.Default;
        var blocks = new List<DisplayBlock>();
        Segment? prev = null;
        int word = -1;

        foreach (var seg in segments)
        {
            if (!seg.IsKnown)
            {
                var e = StringInfo.GetTextElementEnumerator(seg.Text);
                while (e.MoveNext())
                {
                    blocks.Add(new DisplayBlock(null, [new TextRun(e.GetTextElement(), null, IsUnknown: true)]));
                }
                prev = seg;
                continue;
            }

            if (prev is { IsKnown: true })
            {
                blocks.Add(new DisplayBlock(null, [new TextRun(ZhuyinDictionary.SyllableSeparator.ToString(), null)]));
            }

            word++;
            if (seg.Readings.Count == 1 && TryAlignPerCharacter(seg.Text, seg.Readings[0], word, blocks))
            {
                prev = seg;
                continue;
            }

            // 語全体を 1 ブロックにする
            var runs = new List<TextRun>();
            if (seg.Readings.Count == 1)
            {
                runs.AddRange(ZhuyinToneHelper.SplitReading(seg.Readings[0]));
            }
            else
            {
                runs.Add(new TextRun(format.Open, null));
                for (int i = 0; i < seg.Readings.Count; i++)
                {
                    if (i > 0) runs.Add(new TextRun(format.Separator, null));
                    runs.AddRange(ZhuyinToneHelper.SplitReading(seg.Readings[i]));
                }
                runs.Add(new TextRun(format.Close, null));
            }
            blocks.Add(new DisplayBlock(seg.Text, runs, word));
            prev = seg;
        }
        return blocks;
    }

    /// <summary>
    /// 読みの音節（と「，」）が語の文字と 1 対 1 に対応する場合、1 文字ずつのブロックを追加する。
    /// 音節の間の全角スペースも同じ語のブロックにする。対応しなければ何もせず false を返す。
    /// </summary>
    private static bool TryAlignPerCharacter(string word, string reading, int wordIndex, List<DisplayBlock> blocks)
    {
        var runs = ZhuyinToneHelper.SplitReading(reading).ToList();
        var units = runs.Where(r => r.Text != ZhuyinDictionary.SyllableSeparator.ToString()).ToList();

        var chars = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(word);
        while (e.MoveNext()) chars.Add(e.GetTextElement());

        if (units.Count != chars.Count) return false;
        for (int i = 0; i < chars.Count; i++)
        {
            // 「，」は「，」と、音節は「，」以外の文字と対応していること
            if ((chars[i] == "，") != (units[i].Text == "，")) return false;
        }

        int ci = 0;
        foreach (var run in runs)
        {
            if (run.Text == ZhuyinDictionary.SyllableSeparator.ToString())
            {
                blocks.Add(new DisplayBlock(null, [run], wordIndex));
            }
            else
            {
                string ch = chars[ci++];
                blocks.Add(new DisplayBlock(ch == "，" ? null : ch, [run], wordIndex));
            }
        }
        return true;
    }
}
