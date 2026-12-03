using Duyin.Core;

namespace Duyin;

/// <summary>
/// 声調で色分けした注音を、指定フォントで直接描画するコントロール。
/// 元の漢字を注音の上に小さく添え、辞書と一致した語の範囲をその下の線で示すこともできる。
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
    private readonly bool _wordUnderline;
    private readonly int _underlineThickness;
    private readonly int _syllableGapWidth;

    /// <param name="annotationFont">元の漢字用のフォント。null なら元の漢字を表示しない。</param>
    /// <param name="wordUnderline">元の漢字の下に、辞書と一致した語ごとの線を引くか。</param>
    /// <param name="syllableGap">音節の間の全角スペースの表示幅（文字 1 字分の幅に対する比率）。</param>
    public ZhuyinView(IReadOnlyList<DisplayBlock> blocks, Font font, Font? annotationFont, Color annotationColor,
                      bool wordUnderline, float syllableGap, ToneColors colors, int maxWidth)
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
        _syllableGapWidth = (int)Math.Round(TextRenderer.MeasureText("國", font, Size.Empty, Flags).Width * syllableGap);
        _wordUnderline = wordUnderline && annotationFont != null;
        if (_wordUnderline)
        {
            // 線（表示倍率に合わせた太さ）の分だけ上段を高くする。すき間は空けない
            _underlineThickness = Math.Max(1, (int)Math.Round(DeviceDpi / 96f));
            _annotationHeight += _underlineThickness;
        }
        PlainText = string.Concat(blocks.Select(b => b.Text));
        Size = LayoutBlocks(blocks, maxWidth);
    }

    /// <summary>表示している注音の文字列（コピー用。元の漢字は含まない）。</summary>
    public string PlainText { get; }

    /// <summary>
    /// ブロック単位で左から並べ、幅を超えたら折り返す。改行ブロックでは改行する。
    /// 辞書と一致した語は途中で折り返さず、語ごと次の行に送る（語が 1 行に収まらない場合だけ語の途中で折り返す）。
    /// </summary>
    private Size LayoutBlocks(IReadOnlyList<DisplayBlock> blocks, int maxWidth)
    {
        int mainHeight = Math.Max(_font.Height, TextRenderer.MeasureText("ㄅˊ", _font, Size.Empty, Flags).Height);
        int lineHeight = _annotationHeight + mainHeight;

        var measured = blocks.Select(Measure).ToList();
        int x = 0, y = 0, contentWidth = 0;

        for (int i = 0; i < measured.Count; i++)
        {
            var (block, runWidths, runsWidth, annotationWidth, w) = measured[i];
            if (block.IsLineBreak)
            {
                x = 0;
                y += lineHeight;
                continue;
            }

            // 語の先頭では語全体の幅で折り返しを判断する
            if (x > 0 && block.Word is { } word && (i == 0 || measured[i - 1].Block.Word != word))
            {
                int wordWidth = 0;
                for (int j = i; j < measured.Count && measured[j].Block.Word == word; j++) wordWidth += measured[j].Width;
                if (x + wordWidth > maxWidth && wordWidth <= maxWidth)
                {
                    x = 0;
                    y += lineHeight;
                }
            }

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

    private (DisplayBlock Block, int[] RunWidths, int RunsWidth, int AnnotationWidth, int Width) Measure(DisplayBlock block)
    {
        if (block.IsLineBreak) return (block, [], 0, 0, 0);
        int[] runWidths = block.Runs
            .Select(r => IsSyllableGap(r)
                ? _syllableGapWidth
                : TextRenderer.MeasureText(DisplayText(r.Text), _font, Size.Empty, Flags).Width)
            .ToArray();
        int runsWidth = runWidths.Sum();
        int annotationWidth = _annotationFont != null && block.Annotation != null
            ? TextRenderer.MeasureText(block.Annotation, _annotationFont, Size.Empty, Flags).Width
            : 0;
        return (block, runWidths, runsWidth, annotationWidth, Math.Max(runsWidth, annotationWidth));
    }

    private static string DisplayText(string s) => s == "\t" ? " " : s;

    /// <summary>辞書の読みの音節の区切り（全角スペース）。表示では設定した幅のすき間にする。</summary>
    private static bool IsSyllableGap(TextRun run) =>
        run is { Tone: null, IsUnknown: false } && run.Text == ZhuyinDictionary.SyllableSeparator.ToString();

    /// <summary>
    /// 辞書と一致した語ごとに、元の漢字の下へ線を引く。同じ語の連続したブロックを 1 本の線にし、
    /// 折り返しで行が分かれた場合は行ごとに引く。線の両端は少し内側に寄せて、隣の語の線と離す。
    /// </summary>
    private void DrawWordUnderlines(Graphics g)
    {
        using var brush = new SolidBrush(_annotationColor);
        int inset = _underlineThickness;
        int i = 0;
        while (i < _placed.Count)
        {
            var first = _placed[i];
            if (first.Block.Word is not { } word)
            {
                i++;
                continue;
            }
            int j = i;
            while (j + 1 < _placed.Count && _placed[j + 1].Block.Word == word && _placed[j + 1].Bounds.Y == first.Bounds.Y)
            {
                j++;
            }
            // 語が 1 行に収まらず折り返した場合、続きのある側の端は内側に寄せず、つながっていることを示す
            bool continuesFromPrevious = i > 0 && _placed[i - 1].Block.Word == word;
            bool continuesToNext = j + 1 < _placed.Count && _placed[j + 1].Block.Word == word;
            int left = first.Bounds.Left + (continuesFromPrevious ? 0 : inset);
            int right = _placed[j].Bounds.Right - (continuesToNext ? 0 : inset);
            int y = first.Bounds.Y + _annotationHeight - _underlineThickness; // 上段の一番下
            if (right > left) g.FillRectangle(brush, left, y, right - left, _underlineThickness);
            i = j + 1;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_wordUnderline) DrawWordUnderlines(e.Graphics);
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
                if (IsSyllableGap(run))
                {
                    x += p.RunWidths[i];
                    continue;
                }
                var r = new Rectangle(x, y, p.RunWidths[i], b.Height - _annotationHeight);
                TextRenderer.DrawText(e.Graphics, DisplayText(run.Text), _font, r, _colors.For(run), Flags);
                x += p.RunWidths[i];
            }
        }
    }
}
