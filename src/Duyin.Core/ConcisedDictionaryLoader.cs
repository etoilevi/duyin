using System.IO.Compression;
using System.Text;

namespace Duyin.Core;

/// <summary>
/// 教育部《國語辭典簡編本》の公開データ（dict_concised_*.xlsx、またはそれを含む zip）を読み込む。
/// </summary>
/// <remarks>
/// 使用する列（見出し行の名前で特定する）:
///   字詞名 / 多音排序 / 注音一式 / 變體類型 / 變體注音
/// 變體類型が「變」（変調）のものは声調変化の表記なので採用しない（一・不の変調は考慮しない方針）。
/// 「又音」「語音」「讀音」の變體注音は別の読みとして候補に加える。
/// </remarks>
public static class ConcisedDictionaryLoader
{
    public const string DownloadPageUrl =
        "https://language.moe.gov.tw/001/Upload/Files/site_content/M0001/respub/dict_concised_download.html";

    private const string ColWord = "字詞名";
    private const string ColOrder = "多音排序";
    private const string ColZhuyin = "注音一式";
    private const string ColVariantType = "變體類型";
    private const string ColVariantZhuyin = "變體注音";

    /// <summary>xlsx または zip ファイルから辞書を読み込む。</summary>
    public static ZhuyinDictionary LoadFile(string path)
    {
        using var fs = File.OpenRead(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = zip.Entries
                .Where(e => e.FullName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.Ordinal)
                .FirstOrDefault()
                ?? throw new InvalidDataException("zip 内に xlsx ファイルがありません。");
            // ZipArchive はシーク可能なストリームを要求するのでメモリに展開する
            using var ms = new MemoryStream();
            using (var es = entry.Open()) es.CopyTo(ms);
            ms.Position = 0;
            return Load(XlsxSheetReader.ReadRows(ms));
        }
        return Load(XlsxSheetReader.ReadRows(fs));
    }

    /// <summary>見出し行を含む行列から辞書を構築する。</summary>
    public static ZhuyinDictionary Load(IEnumerable<string[]> rows)
    {
        using var e = rows.GetEnumerator();
        if (!e.MoveNext()) throw new InvalidDataException("辞書データが空です。");

        var header = e.Current;
        int iWord = FindColumn(header, ColWord, required: true);
        int iZhuyin = FindColumn(header, ColZhuyin, required: true);
        int iOrder = FindColumn(header, ColOrder, required: false);
        int iVarType = FindColumn(header, ColVariantType, required: false);
        int iVarZhuyin = FindColumn(header, ColVariantZhuyin, required: false);

        var records = new List<(string Word, int Order, int Seq, string Reading)>();
        int seq = 0;
        while (e.MoveNext())
        {
            var r = e.Current;
            string word = Cell(r, iWord).Trim();
            if (word.Length == 0) continue;

            int order = int.TryParse(Cell(r, iOrder).Trim(), out int o) ? o : 0;

            string main = NormalizeReading(word, Cell(r, iZhuyin));
            if (main.Length > 0) records.Add((word, order, seq++, main));

            string varType = Cell(r, iVarType).Trim();
            if (IsAlternativeReading(varType))
            {
                string variant = NormalizeReading(word, Cell(r, iVarZhuyin));
                if (variant.Length > 0) records.Add((word, order, seq++, variant));
            }
        }

        // 多音排序の順（同順位は出現順）に候補を並べる
        var dict = new ZhuyinDictionary();
        foreach (var rec in records.OrderBy(x => x.Order).ThenBy(x => x.Seq))
        {
            dict.Add(rec.Word, rec.Reading);
        }
        return dict;
    }

    /// <summary>
    /// 變體類型が別読み（又音・語音・讀音）かどうか。「變」（変調）は除外する。
    /// 見出しは「1:變 2:又音 3:語音 4:讀音」なので数字表記にも対応する。
    /// </summary>
    internal static bool IsAlternativeReading(string varType) => varType switch
    {
        "又音" or "語音" or "讀音" or "2" or "3" or "4" => true,
        _ => false,
    };

    /// <summary>
    /// 音節の区切りを全角スペース 1 つに揃える。
    /// 見出し語に「，」が含まれていて音節数が合う場合は、その位置に「，」を挿入する。
    /// </summary>
    internal static string NormalizeReading(string word, string raw)
    {
        var syllables = raw.Split([' ', '　', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (syllables.Length == 0) return "";

        if (word.Contains('，'))
        {
            int hanCount = word.Count(c => c != '，');
            if (hanCount == syllables.Length)
            {
                var sb = new StringBuilder();
                int si = 0;
                foreach (char c in word)
                {
                    if (c == '，')
                    {
                        sb.Append('，');
                    }
                    else
                    {
                        if (sb.Length > 0 && sb[^1] != '，') sb.Append(ZhuyinDictionary.SyllableSeparator);
                        sb.Append(syllables[si++]);
                    }
                }
                return sb.ToString();
            }
        }
        return string.Join(ZhuyinDictionary.SyllableSeparator, syllables);
    }

    private static int FindColumn(string[] header, string name, bool required)
    {
        for (int i = 0; i < header.Length; i++)
        {
            if (header[i].Trim().StartsWith(name, StringComparison.Ordinal)) return i;
        }
        if (required) throw new InvalidDataException($"辞書データに「{name}」列がありません。");
        return -1;
    }

    private static string Cell(string[] row, int index) =>
        index >= 0 && index < row.Length ? row[index] : "";
}
