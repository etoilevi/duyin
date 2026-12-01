namespace Duyin.Core.Tests;

/// <summary>
/// 実際の辞書ファイルを使うテスト。環境変数 DUYIN_DICT に xlsx / zip のパスを指定したときだけ検証する。
/// </summary>
public class RealDictionaryTests
{
    private static readonly Lazy<ZhuyinDictionary?> Dict = new(() =>
    {
        string? path = Environment.GetEnvironmentVariable("DUYIN_DICT");
        return string.IsNullOrEmpty(path) || !File.Exists(path) ? null : ConcisedDictionaryLoader.LoadFile(path);
    });

    [Theory]
    [InlineData("銀行", "ㄧㄣˊ　ㄏㄤˊ")]
    [InlineData("我們去銀行", "ㄨㄛˇ　˙ㄇㄣ　ㄑㄩˋ　ㄧㄣˊ　ㄏㄤˊ")]
    [InlineData("一個", "ㄧ　（ㄍㄜˋ／ㄍㄜˇ）")]
    [InlineData("不必", "ㄅㄨˋ　ㄅㄧˋ")]
    [InlineData("長", "（ㄔㄤˊ／ㄓㄤˇ）")]
    public void Converts(string input, string expected)
    {
        if (Dict.Value is not { } dict) return; // 辞書がなければスキップ
        Assert.Equal(expected, new ZhuyinConverter(dict).Convert(input));
    }
}
