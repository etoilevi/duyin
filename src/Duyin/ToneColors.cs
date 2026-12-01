using Duyin.Core;

namespace Duyin;

/// <summary>声調ごとの表示色（白背景で読みやすい濃さにしている）。</summary>
internal static class ToneColors
{
    public static readonly Color First = Color.FromArgb(0xD3, 0x2F, 0x2F);   // 一聲: 赤
    public static readonly Color Second = Color.FromArgb(0x2E, 0x7D, 0x32);  // 二聲: 緑
    public static readonly Color Third = Color.FromArgb(0x15, 0x65, 0xC0);   // 三聲: 青
    public static readonly Color Fourth = Color.FromArgb(0x7B, 0x1F, 0xA2);  // 四聲: 紫
    public static readonly Color Neutral = Color.FromArgb(0x75, 0x75, 0x75); // 輕聲: 灰
    public static readonly Color Other = Color.FromArgb(0x21, 0x21, 0x21);   // 注音以外

    public static Color For(ZhuyinTone? tone) => tone switch
    {
        ZhuyinTone.First => First,
        ZhuyinTone.Second => Second,
        ZhuyinTone.Third => Third,
        ZhuyinTone.Fourth => Fourth,
        ZhuyinTone.Neutral => Neutral,
        _ => Other,
    };

    public static readonly (string Label, ZhuyinTone Tone)[] Legend =
    [
        ("一聲", ZhuyinTone.First),
        ("二聲", ZhuyinTone.Second),
        ("三聲", ZhuyinTone.Third),
        ("四聲", ZhuyinTone.Fourth),
        ("輕聲", ZhuyinTone.Neutral),
    ];
}
