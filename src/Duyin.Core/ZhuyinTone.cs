namespace Duyin.Core;

/// <summary>注音の声調。</summary>
public enum ZhuyinTone
{
    /// <summary>一聲（声調記号なし）</summary>
    First = 1,
    /// <summary>二聲 ˊ</summary>
    Second = 2,
    /// <summary>三聲 ˇ</summary>
    Third = 3,
    /// <summary>四聲 ˋ</summary>
    Fourth = 4,
    /// <summary>輕聲 ˙</summary>
    Neutral = 5,
}

/// <summary>
/// 表示用の断片。Tone が null なら注音ではない（区切り・括弧など）。
/// IsUnknown は辞書に見つからなかった原文（そのまま出力する文字）。
/// </summary>
public sealed record TextRun(string Text, ZhuyinTone? Tone, bool IsUnknown = false);

public static class ZhuyinToneHelper
{
    /// <summary>1 音節（兒化の「ㄊㄡˊㄦ」なども含む）の声調を判定する。</summary>
    public static ZhuyinTone GetTone(string syllable)
    {
        if (syllable.Contains('˙')) return ZhuyinTone.Neutral;
        if (syllable.Contains('ˊ')) return ZhuyinTone.Second;
        if (syllable.Contains('ˇ')) return ZhuyinTone.Third;
        if (syllable.Contains('ˋ')) return ZhuyinTone.Fourth;
        return ZhuyinTone.First;
    }

    /// <summary>
    /// 1 つの読み（音節を全角スペースで区切ったもの。「，」を含む場合あり）を
    /// 音節ごとの声調付き断片に分ける。
    /// </summary>
    public static IEnumerable<TextRun> SplitReading(string reading)
    {
        int start = 0;
        for (int i = 0; i <= reading.Length; i++)
        {
            if (i == reading.Length || reading[i] is ZhuyinDictionary.SyllableSeparator or '，')
            {
                if (i > start)
                {
                    string syl = reading[start..i];
                    yield return new TextRun(syl, GetTone(syl));
                }
                if (i < reading.Length) yield return new TextRun(reading[i].ToString(), null);
                start = i + 1;
            }
        }
    }
}
