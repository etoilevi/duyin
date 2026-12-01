using System.IO.Compression;

namespace Duyin.Core.Tests;

public class LoaderAndConverterTests
{
    private static readonly string[] Header =
        ["字詞名", "字詞號", "部首字", "總筆畫數", "部首外筆畫數", "多音排序", "注音一式",
         "變體類型 1:變 2:又音 3:語音 4:讀音", "變體注音", "漢語拼音"];

    private static string[] Row(string word, string order, string zhuyin, string varType = "", string varZhuyin = "") =>
        [word, "", "", "", "", order, zhuyin, varType, varZhuyin, ""];

    private static ZhuyinDictionary Sample() => ConcisedDictionaryLoader.Load(
    [
        Header,
        Row("銀", "0", "ㄧㄣˊ"),
        Row("行", "3", "ㄏㄤˊ"),
        Row("行", "1", "ㄒㄧㄥˊ"),
        Row("行", "2", "ㄒㄧㄥˋ"),
        Row("銀行", "0", "ㄧㄣˊ　ㄏㄤˊ　"),
        Row("長", "2", "ㄓㄤˇ"),
        Row("長", "1", "ㄔㄤˊ"),
        Row("一", "0", "ㄧ"),
        Row("不", "1", "ㄅㄨˋ"),
        Row("不", "2", "ㄈㄡˇ"),
        Row("不必", "0", "ㄅㄨˋ　ㄅㄧˋ　", "變", "ㄅㄨˊ　ㄅㄧˋ"),
        Row("一個", "0", "ㄧ　ㄍㄜˋ", "  ", ""),
        Row("配角", "0", "ㄆㄟˋ　ㄐㄩㄝˊ　", "語音", "ㄆㄟˋ　ㄐㄧㄠˇ"),
        Row("東西", "1", "ㄉㄨㄥ　ㄒㄧ"),
        Row("東西", "2", "ㄉㄨㄥ　˙ㄒㄧ"),
        Row("彼一時，此一時", "0", "ㄅㄧˇ　ㄧ　ㄕˊ　ㄘˇ　ㄧ　ㄕˊ　"),
        Row("頭兒", "0", "ㄊㄡˊㄦ"),
    ]);

    [Fact]
    public void CandidatesAreOrderedByPolyphoneOrder()
    {
        var dict = Sample();
        Assert.True(dict.TryGetReadings("行", out var r));
        Assert.Equal(["ㄒㄧㄥˊ", "ㄒㄧㄥˋ", "ㄏㄤˊ"], r);
    }

    [Fact]
    public void LongestMatchWins()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ㄧㄣˊ　ㄏㄤˊ", conv.Convert("銀行"));
    }

    [Fact]
    public void MultipleCandidatesAreListed()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ㄧㄣˊ　ㄏㄤˊ　（ㄔㄤˊ／ㄓㄤˇ）", conv.Convert("銀行長"));
        Assert.Equal("（ㄉㄨㄥ　ㄒㄧ／ㄉㄨㄥ　˙ㄒㄧ）", conv.Convert("東西"));
    }

    [Fact]
    public void CandidateFormatIsConfigurable()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ㄧㄣˊ　ㄏㄤˊ　[ㄔㄤˊ|ㄓㄤˇ]", conv.Convert("銀行長", new CandidateFormat("[", "|", "]")));
    }

    [Fact]
    public void ToneSandhiVariantIsIgnored()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ㄅㄨˋ　ㄅㄧˋ", conv.Convert("不必"));
        Assert.Equal("ㄧ　ㄍㄜˋ", conv.Convert("一個"));
    }

    [Fact]
    public void AlternativeReadingVariantIsAdded()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("（ㄆㄟˋ　ㄐㄩㄝˊ／ㄆㄟˋ　ㄐㄧㄠˇ）", conv.Convert("配角"));
    }

    [Fact]
    public void UnknownTextPassesThrough()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ABC ㄧㄣˊ。𠀀ㄧ\n", conv.Convert("ABC 銀。𠀀一\n"));
    }

    [Fact]
    public void CommaInHeadwordIsKept()
    {
        var conv = new ZhuyinConverter(Sample());
        Assert.Equal("ㄅㄧˇ　ㄧ　ㄕˊ，ㄘˇ　ㄧ　ㄕˊ", conv.Convert("彼一時，此一時"));
    }

    [Fact]
    public void ErhuaWordIsOneSegment()
    {
        var conv = new ZhuyinConverter(Sample());
        var segs = conv.Segment("頭兒");
        Assert.Single(segs);
        Assert.Equal("ㄊㄡˊㄦ", conv.Convert("頭兒"));
    }

    [Fact]
    public void MissingRequiredColumnThrows() =>
        Assert.Throws<InvalidDataException>(() => ConcisedDictionaryLoader.Load([["foo"], ["bar"]]));

    [Fact]
    public void LoadsFromXlsxAndZip()
    {
        string dir = Directory.CreateTempSubdirectory("duyin").FullName;
        try
        {
            string xlsx = Path.Combine(dir, "dict_concised_test.xlsx");
            using (var ms = TestXlsx.Build([Header, Row("銀行", "0", "ㄧㄣˊ　ㄏㄤˊ")]))
                File.WriteAllBytes(xlsx, ms.ToArray());
            string zip = Path.Combine(dir, "dict_concised_test.zip");
            using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                z.CreateEntryFromFile(xlsx, "dict_concised_test.xlsx");

            foreach (var path in new[] { xlsx, zip })
            {
                var dict = ConcisedDictionaryLoader.LoadFile(path);
                Assert.True(dict.TryGetReadings("銀行", out var r));
                Assert.Equal(["ㄧㄣˊ　ㄏㄤˊ"], r);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
