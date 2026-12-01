namespace Duyin.Core.Tests;

public class XlsxSheetReaderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadsRowsWithGapsAndRichText(bool shared)
    {
        string[][] rows =
        [
            ["字詞名", "多音排序", "注音一式"],
            ["銀行", "", "ㄧㄣˊ　ㄏㄤˊ"],
            ["a&b<c>", "1", "x"],
        ];
        using var xlsx = TestXlsx.Build(rows, shared);
        var read = XlsxSheetReader.ReadRows(xlsx).ToList();

        Assert.Equal(3, read.Count);
        Assert.Equal(rows[0], read[0]);
        Assert.Equal(["銀行", "", "ㄧㄣˊ　ㄏㄤˊ"], read[1]);
        Assert.Equal(rows[2], read[2]);
    }

    [Theory]
    [InlineData("A1", 0)]
    [InlineData("O12", 14)]
    [InlineData("AA3", 26)]
    public void ColumnIndex(string cellRef, int expected) =>
        Assert.Equal(expected, XlsxSheetReader.ColumnIndex(cellRef));

    [Fact]
    public void DecodesEscapes() =>
        Assert.Equal("a\rb_x", XlsxSheetReader.DecodeEscapes("a_x000D_b_x"));
}
