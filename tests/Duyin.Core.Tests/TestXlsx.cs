using System.IO.Compression;
using System.Security;
using System.Text;

namespace Duyin.Core.Tests;

/// <summary>テスト用に最小構成の xlsx を組み立てる。</summary>
internal static class TestXlsx
{
    public static MemoryStream Build(IReadOnlyList<string[]> rows, bool useSharedStrings = true)
    {
        var shared = new List<string>();
        var sheet = new StringBuilder();
        sheet.Append("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        for (int r = 0; r < rows.Count; r++)
        {
            sheet.Append($"<row r=\"{r + 1}\">");
            for (int c = 0; c < rows[r].Length; c++)
            {
                string v = rows[r][c];
                if (v.Length == 0) continue; // 空セルは省略（列飛びのテスト）
                string cref = $"{(char)('A' + c)}{r + 1}";
                if (useSharedStrings)
                {
                    shared.Add(v);
                    sheet.Append($"<c r=\"{cref}\" t=\"s\"><v>{shared.Count - 1}</v></c>");
                }
                else
                {
                    sheet.Append($"<c r=\"{cref}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(v)}</t></is></c>");
                }
            }
            sheet.Append("</row>");
        }
        sheet.Append("</sheetData></worksheet>");

        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
            if (useSharedStrings)
            {
                var sst = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
                foreach (var s in shared)
                {
                    // リッチテキスト（複数の r/t）とルビ（rPh）を混ぜて連結処理を確認する
                    if (s.Length >= 2)
                    {
                        sst.Append($"<si><r><t xml:space=\"preserve\">{SecurityElement.Escape(s[..1])}</t></r><r><t xml:space=\"preserve\">{SecurityElement.Escape(s[1..])}</t></r><rPh sb=\"0\" eb=\"1\"><t>ルビ</t></rPh></si>");
                    }
                    else
                    {
                        sst.Append($"<si><t xml:space=\"preserve\">{SecurityElement.Escape(s)}</t></si>");
                    }
                }
                sst.Append("</sst>");
                Write(zip, "xl/sharedStrings.xml", sst.ToString());
            }
        }
        ms.Position = 0;
        return ms;
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        w.Write(content);
    }
}
