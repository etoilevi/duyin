using Duyin.Core;

namespace Duyin;

/// <summary>
/// 声調で色分けした注音を、指定フォントで直接描画するコントロール。
/// 元の漢字を注音の上に小さく添えることもできる。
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

    /// <summary>配置済みのブロック。注音の各断片の幅も保持する。</summary>
    private sealed record Placed(DisplayBlock Block, Rectangle Bounds, int AnnotationWidth, int[] RunWidths, int RunsWidth);

    private readonly List<Placed> _placed = [];
    private readonly Font _font;
    private readonly Font? _annotationFont;
    private readonly ToneColors _colors;
    private readonly Color _annotationColor;
    private readonly int _annotationHeight;

    /// <param name="annotationFont">元の漢字用のフォント。null なら元の漢字を表示しない。</param>
    public ZhuyinView(IReadOnlyList<DisplayBlock> blocks, Font font, Font? annotationFont, Color annotationColor,
                      ToneColors colors, int maxWidth)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        _font = font;
        _annotationFont = annotationFont;
        _annotationColor = annotationColor;
        _colors = colors;
        _annotationHeight = annotationFont != null
            ? Math.Max(annotationFont.Height, TextRenderer.MeasureText("國", annotationFont, Size.Empty, Flags).Height)
            : 0;
        PlainText = string.Concat(blocks.Select(b => b.Text));
        Size = LayoutBlocks(blocks, maxWidth);
    }

    /// <summary>表示している注音の文字列（コピー用。元の漢字は含まない）。</summary>
    public string PlainText { get; }

    /// <summary>ブロック単位で左から並べ、幅を超えたら折り返す。改行ブロックでは改行する。</summary>
    private Size LayoutBlocks(IReadOnlyList<DisplayBlock> blocks, int maxWidth)
    {
        int mainHeight = Math.Max(_font.Height, TextRenderer.MeasureText("ㄅˊ", _font, Size.Empty, Flags).Height);
        int lineHeight = _annotationHeight + mainHeight;
        int x = 0, y = 0, contentWidth = 0;

        foreach (var block in blocks)
        {
            if (block.IsLineBreak)
            {
                x = 0;
                y += lineHeight;
                continue;
            }

            int[] runWidths = block.Runs
                .Select(r => TextRenderer.MeasureText(DisplayText(r.Text), _font, Size.Empty, Flags).Width)
                .ToArray();
            int runsWidth = runWidths.Sum();
            int annotationWidth = _annotationFont != null && block.Annotation != null
                ? TextRenderer.MeasureText(block.Annotation, _annotationFont, Size.Empty, Flags).Width
                : 0;
            int w = Math.Max(runsWidth, annotationWidth);

            if (x > 0 && x + w > maxWidth)
            {
                x = 0;
                y += lineHeight;
                if (block.IsWhiteSpace) continue; // 行頭の区切りは描かない
            }
            _placed.Add(new Placed(block, new Rectangle(x, y, w, lineHeight), annotationWidth, runWidths, runsWidth));
            x += w;
            contentWidth = Math.Max(contentWidth, x);
        }
        return new Size(Math.Max(contentWidth, 1), y + lineHeight);
    }

    private static string DisplayText(string s) => s == "\t" ? " " : s;

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        foreach (var p in _placed)
        {
            var b = p.Bounds;
            if (!b.IntersectsWith(e.ClipRectangle)) continue;

            // 元の漢字（上段、中央揃え）
            if (_annotationFont != null && p.Block.Annotation != null)
            {
                var r = new Rectangle(b.X + (b.Width - p.AnnotationWidth) / 2, b.Y, p.AnnotationWidth, _annotationHeight);
                TextRenderer.DrawText(e.Graphics, p.Block.Annotation, _annotationFont, r, _annotationColor, Flags);
            }

            // 注音（下段、中央揃え）
            int x = b.X + (b.Width - p.RunsWidth) / 2;
            int y = b.Y + _annotationHeight;
            for (int i = 0; i < p.Block.Runs.Count; i++)
            {
                var run = p.Block.Runs[i];
                var r = new Rectangle(x, y, p.RunWidths[i], b.Height - _annotationHeight);
                TextRenderer.DrawText(e.Graphics, DisplayText(run.Text), _font, r, _colors.For(run.Tone), Flags);
                x += p.RunWidths[i];
            }
        }
    }
}
