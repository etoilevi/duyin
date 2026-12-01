using System.Globalization;
using Duyin.Core;

namespace Duyin;

/// <summary>
/// 声調で色分けした注音を、指定フォントで直接描画するコントロール。
/// </summary>
/// <remarks>
/// RichTextBox は東アジアの文字に対して自動でフォントを差し替える（IMF_AUTOFONT）ため、
/// DFKai-SB などを指定しても別のフォントで表示されることがある。
/// そのため GDI（TextRenderer）で指定フォントのまま描画する。
/// </remarks>
internal sealed class ZhuyinView : Control
{
    private const TextFormatFlags Flags =
        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;

    private readonly List<(string Text, Color Color, Rectangle Bounds)> _items = [];

    public ZhuyinView(IReadOnlyList<TextRun> runs, Font font, ToneColors colors, int maxWidth)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Font = font;
        PlainText = string.Concat(runs.Select(r => r.Text));
        Size = LayoutItems(runs, font, colors, maxWidth);
    }

    /// <summary>表示している文字列（コピー用）。</summary>
    public string PlainText { get; }

    /// <summary>
    /// 1 音節（声調付き）は分割しない単位、それ以外の文字列は 1 文字ずつを単位として並べ、
    /// 幅を超えたら折り返す。改行文字では改行する。
    /// </summary>
    private Size LayoutItems(IReadOnlyList<TextRun> runs, Font font, ToneColors colors, int maxWidth)
    {
        int lineHeight = Math.Max(font.Height, TextRenderer.MeasureText("ㄅˊ", font, Size.Empty, Flags).Height);
        int x = 0, y = 0, contentWidth = 0;

        foreach (var (text, tone) in Tokens(runs))
        {
            if (text == "\n")
            {
                x = 0;
                y += lineHeight;
                continue;
            }

            int w = TextRenderer.MeasureText(text, font, Size.Empty, Flags).Width;
            if (x > 0 && x + w > maxWidth)
            {
                x = 0;
                y += lineHeight;
                if (string.IsNullOrWhiteSpace(text)) continue; // 行頭の区切りは描かない
            }
            _items.Add((text, colors.For(tone), new Rectangle(x, y, w, lineHeight)));
            x += w;
            contentWidth = Math.Max(contentWidth, x);
        }
        return new Size(Math.Max(contentWidth, 1), y + lineHeight);
    }

    private static IEnumerable<(string Text, ZhuyinTone? Tone)> Tokens(IReadOnlyList<TextRun> runs)
    {
        foreach (var run in runs)
        {
            if (run.Tone != null)
            {
                yield return (run.Text, run.Tone);
                continue;
            }
            var e = StringInfo.GetTextElementEnumerator(run.Text.Replace("\r\n", "\n").Replace('\r', '\n'));
            while (e.MoveNext())
            {
                string s = e.GetTextElement();
                yield return (s == "\t" ? " " : s, null);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        foreach (var (text, color, bounds) in _items)
        {
            if (!bounds.IntersectsWith(e.ClipRectangle)) continue;
            TextRenderer.DrawText(e.Graphics, text, Font, bounds, color, Flags);
        }
    }
}
