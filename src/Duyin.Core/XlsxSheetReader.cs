using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Duyin.Core;

/// <summary>
/// 外部ライブラリを使わずに xlsx の最初のシートを行単位で読む最小限のリーダー。
/// 共有文字列・インライン文字列・数値セルに対応する。
/// </summary>
public static class XlsxSheetReader
{
    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>最初のワークシートの各行を、列位置（A=0）に合わせた文字列配列として返す。</summary>
    public static IEnumerable<string[]> ReadRows(Stream xlsxStream)
    {
        using var zip = new ZipArchive(xlsxStream, ZipArchiveMode.Read, leaveOpen: true);

        var sharedStrings = new List<string>();
        var sstEntry = zip.GetEntry("xl/sharedStrings.xml");
        if (sstEntry != null)
        {
            using var s = sstEntry.Open();
            ReadSharedStrings(s, sharedStrings);
        }

        var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)
                                      && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
                          .OrderBy(e => e.FullName, StringComparer.Ordinal)
                          .FirstOrDefault()
            ?? throw new InvalidDataException("xlsx にワークシートが見つかりません。");

        using var sheet = sheetEntry.Open();
        using var reader = XmlReader.Create(sheet, new XmlReaderSettings { IgnoreWhitespace = false });

        var row = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != MainNs) continue;
            if (reader.LocalName == "row")
            {
                row.Clear();
                if (reader.IsEmptyElement)
                {
                    yield return [];
                    continue;
                }
                ReadRow(reader, row, sharedStrings);
                yield return row.ToArray();
            }
        }
    }

    private static void ReadSharedStrings(Stream s, List<string> list)
    {
        using var reader = XmlReader.Create(s);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si" && reader.NamespaceURI == MainNs)
            {
                list.Add(ReadStringItem(reader));
            }
        }
    }

    /// <summary>si / is 要素の中の t 要素（rPh の読み仮名は除く）を連結する。</summary>
    private static string ReadStringItem(XmlReader reader)
    {
        if (reader.IsEmptyElement) return "";
        var sb = new StringBuilder();
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t")
            {
                // ReadElementContentAsString は終了タグの次まで進める
                sb.Append(reader.ReadElementContentAsString());
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "rPh")
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }
        return DecodeEscapes(sb.ToString());
    }

    private static void ReadRow(XmlReader reader, List<string> row, List<string> sharedStrings)
    {
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
            {
                reader.Read();
                continue;
            }

            string? cellRef = reader.GetAttribute("r");
            string? type = reader.GetAttribute("t");
            int col = cellRef != null ? ColumnIndex(cellRef) : row.Count;
            string value = "";

            if (reader.IsEmptyElement)
            {
                reader.Read();
            }
            else
            {
                int cDepth = reader.Depth;
                reader.Read();
                while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == cDepth))
                {
                    if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "v")
                    {
                        string v = reader.ReadElementContentAsString();
                        value = type == "s" && int.TryParse(v, out int idx) && idx >= 0 && idx < sharedStrings.Count
                            ? sharedStrings[idx]
                            : v;
                    }
                    else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "is")
                    {
                        value = ReadStringItem(reader);
                        reader.Read();
                    }
                    else if (reader.NodeType == XmlNodeType.Element)
                    {
                        reader.Skip();
                    }
                    else
                    {
                        reader.Read();
                    }
                }
                reader.Read(); // </c> の次へ
            }

            if (col < 0) continue;
            while (row.Count < col) row.Add("");
            if (row.Count == col) row.Add(value);
            else row[col] = value;
        }
    }

    /// <summary>"AB12" → 27 のように列番号（0 始まり）を返す。</summary>
    internal static int ColumnIndex(string cellRef)
    {
        int col = 0;
        foreach (char ch in cellRef)
        {
            if (ch is >= 'A' and <= 'Z') col = col * 26 + (ch - 'A' + 1);
            else break;
        }
        return col - 1;
    }

    /// <summary>OOXML の "_xHHHH_" エスケープ（_x000D_ など）を復元する。</summary>
    internal static string DecodeEscapes(string s)
    {
        if (!s.Contains("_x", StringComparison.Ordinal)) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '_' && i + 6 < s.Length && s[i + 1] == 'x' && s[i + 6] == '_'
                && int.TryParse(s.AsSpan(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
            {
                sb.Append((char)code);
                i += 6;
            }
            else
            {
                sb.Append(s[i]);
            }
        }
        return sb.ToString();
    }
}
