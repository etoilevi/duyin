namespace Duyin.Core.Tests;

public class ToneTests
{
    [Theory]
    [InlineData("ㄅㄚ", ZhuyinTone.First)]
    [InlineData("ㄏㄤˊ", ZhuyinTone.Second)]
    [InlineData("ㄨㄛˇ", ZhuyinTone.Third)]
    [InlineData("ㄅㄨˋ", ZhuyinTone.Fourth)]
    [InlineData("˙ㄇㄣ", ZhuyinTone.Neutral)]
    [InlineData("ㄊㄡˊㄦ", ZhuyinTone.Second)]
    [InlineData("˙ㄉㄨㄛㄦ", ZhuyinTone.Neutral)]
    public void GetTone(string syllable, ZhuyinTone expected) =>
        Assert.Equal(expected, ZhuyinToneHelper.GetTone(syllable));

    [Fact]
    public void RunsCarryTonePerSyllable()
    {
        var dict = new ZhuyinDictionary();
        dict.Add("銀行", "ㄧㄣˊ　ㄏㄤˊ");
        dict.Add("長", "ㄔㄤˊ");
        dict.Add("長", "ㄓㄤˇ");
        dict.Add("彼此，此", "ㄅㄧˇ　ㄘˇ，ㄘˇ");
        dict.Add("們", "˙ㄇㄣ");
        var conv = new ZhuyinConverter(dict);

        var runs = conv.ConvertToRuns("銀行長。們");
        Assert.Equal(
        [
            new TextRun("ㄧㄣˊ", ZhuyinTone.Second),
            new TextRun("　", null),
            new TextRun("ㄏㄤˊ", ZhuyinTone.Second),
            new TextRun("　", null),
            new TextRun("（", null),
            new TextRun("ㄔㄤˊ", ZhuyinTone.Second),
            new TextRun("／", null),
            new TextRun("ㄓㄤˇ", ZhuyinTone.Third),
            new TextRun("）", null),
            new TextRun("。", null, IsUnknown: true),
            new TextRun("˙ㄇㄣ", ZhuyinTone.Neutral),
        ], runs);
        Assert.Equal(conv.Convert("銀行長。們"), string.Concat(runs.Select(r => r.Text)));

        Assert.Equal(
        [
            new TextRun("ㄅㄧˇ", ZhuyinTone.Third),
            new TextRun("　", null),
            new TextRun("ㄘˇ", ZhuyinTone.Third),
            new TextRun("，", null),
            new TextRun("ㄘˇ", ZhuyinTone.Third),
        ], conv.ConvertToRuns("彼此，此"));
    }
}
