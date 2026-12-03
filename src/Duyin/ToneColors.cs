using Duyin.Core;

namespace Duyin;

/// <summary>声調ごとの表示色。設定ファイルの toneColors から作る。</summary>
internal sealed record ToneColors(Color First, Color Second, Color Third, Color Fourth, Color Neutral,
                                  Color Separator, Color Unknown)
{
    public static ToneColors FromSettings(AppSettings.ToneColorSettings s)
    {
        var d = new AppSettings.ToneColorSettings();
        return new(
            AppSettings.ParseColor(s.First, d.First),
            AppSettings.ParseColor(s.Second, d.Second),
            AppSettings.ParseColor(s.Third, d.Third),
            AppSettings.ParseColor(s.Fourth, d.Fourth),
            AppSettings.ParseColor(s.Neutral, d.Neutral),
            AppSettings.ParseColor(s.Separator, d.Separator),
            AppSettings.ParseColor(s.Unknown, d.Unknown));
    }

    public Color For(TextRun run) => run.Tone switch
    {
        ZhuyinTone.First => First,
        ZhuyinTone.Second => Second,
        ZhuyinTone.Third => Third,
        ZhuyinTone.Fourth => Fourth,
        ZhuyinTone.Neutral => Neutral,
        _ => run.IsUnknown ? Unknown : Separator,
    };
}
