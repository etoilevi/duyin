namespace Duyin.Core.Tests;

public class DisplayBlockTests
{
    private static ZhuyinConverter Converter()
    {
        var dict = new ZhuyinDictionary();
        dict.Add("銀行", "ㄧㄣˊ　ㄏㄤˊ");
        dict.Add("長", "ㄔㄤˊ");
        dict.Add("長", "ㄓㄤˇ");
        dict.Add("東西", "ㄉㄨㄥ　ㄒㄧ");
        dict.Add("東西", "ㄉㄨㄥ　˙ㄒㄧ");
        dict.Add("頭兒", "ㄊㄡˊㄦ");
        dict.Add("彼此，此", "ㄅㄧˇ　ㄘˇ，ㄘˇ");
        dict.Add("我", "ㄨㄛˇ");
        return new ZhuyinConverter(dict);
    }

    private static List<(string? Annotation, string Text)> Build(string input)
    {
        var segs = Converter().Segment(input);
        return DisplayBlockBuilder.Build(segs).Select(b => (b.Annotation, b.Text)).ToList();
    }

    [Fact]
    public void SingleReadingIsAlignedPerCharacter()
    {
        Assert.Equal(
        [
            ("銀", "ㄧㄣˊ"),
            (null, "　"),
            ("行", "ㄏㄤˊ"),
        ], Build("銀行"));
    }

    [Fact]
    public void MultipleCandidatesFormOneBlock()
    {
        Assert.Equal(
        [
            ("銀", "ㄧㄣˊ"),
            (null, "　"),
            ("行", "ㄏㄤˊ"),
            (null, "　"),
            ("長", "（ㄔㄤˊ／ㄓㄤˇ）"),
        ], Build("銀行長"));
        Assert.Equal([("東西", "（ㄉㄨㄥ　ㄒㄧ／ㄉㄨㄥ　˙ㄒㄧ）")], Build("東西"));
    }

    [Fact]
    public void ErhuaFormsOneBlock() =>
        Assert.Equal([("頭兒", "ㄊㄡˊㄦ")], Build("頭兒"));

    [Fact]
    public void CommaIsAlignedWithoutAnnotation()
    {
        Assert.Equal(
        [
            ("彼", "ㄅㄧˇ"),
            (null, "　"),
            ("此", "ㄘˇ"),
            (null, "，"),
            ("此", "ㄘˇ"),
        ], Build("彼此，此"));
    }

    [Fact]
    public void UnknownTextHasNoAnnotation()
    {
        var blocks = DisplayBlockBuilder.Build(Converter().Segment("我。\r\nA"));
        Assert.Equal(
        [
            ("我", "ㄨㄛˇ"),
            (null, "。"),
            (null, "\r\n"),
            (null, "A"),
        ], blocks.Select(b => (b.Annotation, b.Text)).ToList());
        Assert.True(blocks[2].IsLineBreak);
        Assert.False(blocks[1].IsWhiteSpace);
    }

    [Fact]
    public void BlocksOfSameWordShareWordIndex()
    {
        var blocks = DisplayBlockBuilder.Build(Converter().Segment("銀行長。東西"));
        Assert.Equal(
        [
            ("銀", 0),
            (null, 0),     // 語の中の音節の区切り
            ("行", 0),
            (null, null),  // 語と語の区切り
            ("長", 1),
            (null, null),  // 辞書にない文字
            ("東西", 2),
        ], blocks.Select(b => (b.Annotation, b.Word)).ToList());
    }

    [Theory]
    [InlineData("銀行長。東西\n頭兒ABC彼此，此我")]
    [InlineData("")]
    public void ConcatenatedBlocksEqualToRuns(string input)
    {
        var conv = Converter();
        var segs = conv.Segment(input);
        var fromBlocks = DisplayBlockBuilder.Build(segs).SelectMany(b => b.Runs).ToList();
        var runs = ZhuyinConverter.ToRuns(segs);
        // 辞書にない部分は 1 文字ずつに分かれるので、連結した文字列と声調付きの断片で比較する
        Assert.Equal(string.Concat(runs.Select(r => r.Text)), string.Concat(fromBlocks.Select(r => r.Text)));
        Assert.Equal(runs.Where(r => r.Tone != null), fromBlocks.Where(r => r.Tone != null));
    }
}
