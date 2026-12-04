using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Duyin.Core;

namespace Duyin;

/// <summary>
/// 設定ファイル（%LOCALAPPDATA%\Duyin\settings.json）。
/// ファイルがなければ既定値で作成する。トレイメニューの「設定を再読み込み」で反映できる。
/// </summary>
internal sealed class AppSettings
{
    public static readonly string Directory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duyin");

    public static readonly string FilePath = Path.Combine(Directory, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // 漢字・注音をエスケープせずに書く
    };

    /// <summary>辞書ファイル（xlsx / zip）のパス。null なら Duyin.exe のフォルダから自動検出する。</summary>
    public string? DictionaryPath { get; set; }

    /// <summary>Ctrl+C 2 回押しの検出を有効にするか（トレイメニューの「有効」）。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 表示のきっかけ。"double" なら Ctrl+C 2 回押し、"single" なら Ctrl+C 1 回（トレイメニューの「Ctrl+C 1 回で表示」）。
    /// 1 回のときはポップアップがフォーカスを取らず、次のキー入力やクリックで閉じる。
    /// </summary>
    public string Trigger { get; set; } = TriggerDouble;

    public const string TriggerDouble = "double";
    public const string TriggerSingle = "single";

    [JsonIgnore]
    public bool SinglePress => Trigger == TriggerSingle;

    /// <summary>Ctrl+C 2 回押しとみなす間隔（ミリ秒）。</summary>
    public int DoublePressIntervalMs { get; set; } = 500;

    /// <summary>2 回目のコピーでクリップボードが更新されるのを待つ最大時間（ミリ秒）。</summary>
    public int ClipboardWaitMs { get; set; } = 600;

    /// <summary>変換する最大文字数。これを超える部分は切り捨てる。</summary>
    public int MaxInputLength { get; set; } = 2000;

    public CandidateSettings Candidates { get; set; } = new();
    public PopupSettings Popup { get; set; } = new();
    public ToneColorSettings ToneColors { get; set; } = new();

    /// <summary>読み込みに失敗した場合は false（壊れたファイルを上書きしないため）。</summary>
    [JsonIgnore]
    public bool CanSave { get; private set; } = true;

    public sealed class CandidateSettings
    {
        public string Open { get; set; } = "（";
        public string Separator { get; set; } = "／";
        public string Close { get; set; } = "）";

        public CandidateFormat ToFormat() => new(Open ?? "", Separator ?? "", Close ?? "");
    }

    public sealed class PopupSettings
    {
        /// <summary>使用するフォント。先頭から順にインストールされているものを使う。</summary>
        public string[] Fonts { get; set; } = ["Noto Sans TC", "Microsoft JhengHei UI"];
        public float FontSize { get; set; } = 14f;
        public int MaxWidth { get; set; } = 560;
        public int MaxHeight { get; set; } = 320;
        /// <summary>本文と枠の間の余白（ピクセル）。左右と上下で別に指定する。</summary>
        public int PaddingHorizontal { get; set; } = 6;
        public int PaddingVertical { get; set; } = 2;

        /// <summary>
        /// 音節の間（辞書の読みの全角スペース）の表示幅。文字 1 字分の幅に対する比率で、0 で詰め、1 で全角スペースと同じ。
        /// コピーする文字列には影響しない（全角スペースのまま）。
        /// </summary>
        public float SyllableGap { get; set; } = 0.25f;
        public string BackColor { get; set; } = "#FFFFFF";
        public string BorderColor { get; set; } = "#919191";

        /// <summary>注音の上に元の漢字を小さく表示するか。</summary>
        public bool ShowOriginal { get; set; } = true;
        public float OriginalFontSize { get; set; } = 9f;
        public string OriginalColor { get; set; } = "#919191";

        /// <summary>辞書と一致した語の範囲を、元の漢字の下に線で示すか（showOriginal が true のときのみ）。</summary>
        public bool ShowWordUnderline { get; set; } = true;
    }

    public sealed class ToneColorSettings
    {
        public string First { get; set; } = "#B3251E";   // 一聲: 赤
        public string Second { get; set; } = "#006C35";  // 二聲: 緑
        public string Third { get; set; } = "#1157CE";   // 三聲: 青
        public string Fourth { get; set; } = "#7438D2";  // 四聲: 紫
        public string Neutral { get; set; } = "#5E5E5E"; // 輕聲: 灰
        public string Separator { get; set; } = "#919191"; // 複数候補の括弧・区切り（「（」「／」「）」）や読みの中の「，」
        public string Unknown { get; set; } = "#C7C7C7";   // 辞書に見つからなかった文字（そのまま表示する原文）
    }

    /// <summary>設定を読み込む。ファイルがなければ既定値で作成する。</summary>
    public static AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            var defaults = new AppSettings();
            defaults.Save();
            return defaults;
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions)
                           ?? new AppSettings();
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            MessageBox.Show($"設定ファイルを読み込めなかったため、既定の設定で動作します。\n\n{FilePath}\n\n{ex.Message}",
                "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return new AppSettings { CanSave = false };
        }
    }

    public void Save()
    {
        if (!CanSave) return;
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 保存できなくても動作は続ける
        }
    }

    /// <summary>欠けている値や範囲外の値を補正する。</summary>
    private void Normalize()
    {
        if (string.IsNullOrWhiteSpace(DictionaryPath)) DictionaryPath = null;
        Trigger = Trigger?.Trim().ToLowerInvariant() == TriggerSingle ? TriggerSingle : TriggerDouble;
        DoublePressIntervalMs = Math.Clamp(DoublePressIntervalMs, 100, 3000);
        ClipboardWaitMs = Math.Clamp(ClipboardWaitMs, 0, 5000);
        MaxInputLength = Math.Clamp(MaxInputLength, 1, 100_000);

        Candidates ??= new();
        Popup ??= new();
        ToneColors ??= new();

        var defaultPopup = new PopupSettings();
        if (Popup.Fonts is not { Length: > 0 }) Popup.Fonts = defaultPopup.Fonts;
        if (Popup.FontSize is < 6f or > 72f) Popup.FontSize = defaultPopup.FontSize;
        if (Popup.OriginalFontSize is < 4f or > 72f) Popup.OriginalFontSize = defaultPopup.OriginalFontSize;
        Popup.MaxWidth = Math.Clamp(Popup.MaxWidth, 100, 4000);
        Popup.MaxHeight = Math.Clamp(Popup.MaxHeight, 30, 4000);
        Popup.PaddingHorizontal = Math.Clamp(Popup.PaddingHorizontal, 0, 50);
        Popup.PaddingVertical = Math.Clamp(Popup.PaddingVertical, 0, 50);
        Popup.SyllableGap = float.IsFinite(Popup.SyllableGap) ? Math.Clamp(Popup.SyllableGap, 0f, 2f) : defaultPopup.SyllableGap;
    }

    /// <summary>"#RRGGBB" や色名を Color に変換する。不正な値なら既定色を使う。</summary>
    public static Color ParseColor(string? value, string fallback)
    {
        foreach (string? candidate in new[] { value, fallback })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                var c = ColorTranslator.FromHtml(candidate.Trim());
                if (!c.IsEmpty) return c;
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException)
            {
            }
        }
        return Color.Black;
    }
}
