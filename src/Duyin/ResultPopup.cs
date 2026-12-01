using Duyin.Core;

namespace Duyin;

/// <summary>
/// 変換結果を声調で色分けして表示する、枠なしの最小限のポップアップ。
/// Esc またはポップアップの外をクリックすると閉じる。
/// </summary>
internal sealed class ResultPopup : Form
{
    private const int CS_DROPSHADOW = 0x00020000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private readonly RichTextBox _text;
    private readonly Font _font;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;
    private readonly Color _borderColor;

    public ResultPopup(IReadOnlyList<TextRun> runs, AppSettings.PopupSettings settings, ToneColors colors)
    {
        var defaults = new AppSettings.PopupSettings();
        var backColor = AppSettings.ParseColor(settings.BackColor, defaults.BackColor);
        _borderColor = AppSettings.ParseColor(settings.BorderColor, defaults.BorderColor);
        int maxTextWidth = settings.MaxWidth;
        int maxTextHeight = settings.MaxHeight;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = backColor;
        Padding = new Padding(1 + settings.Padding); // 1px は枠線

        _font = CreateFont(settings.Fonts, settings.FontSize);
        _text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = backColor,
            Font = _font,
            DetectUrls = false,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.None,
            Cursor = Cursors.Arrow,
        };
        foreach (var run in runs)
        {
            _text.SelectionStart = _text.TextLength;
            _text.SelectionLength = 0;
            _text.SelectionColor = colors.For(run.Tone);
            _text.AppendText(run.Text);
        }
        _text.SelectionStart = 0;
        Controls.Add(_text);

        // 本文がちょうど収まる大きさにする（長い場合は折り返し、さらに長ければスクロール）
        string plain = string.Concat(runs.Select(r => r.Text));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding;
        var measured = TextRenderer.MeasureText(plain, _font, new Size(maxTextWidth, 0), flags);
        int width = Math.Min(measured.Width + 6, maxTextWidth);
        int height = measured.Height + 4;
        if (height > maxTextHeight)
        {
            height = maxTextHeight;
            _text.ScrollBars = RichTextBoxScrollBars.Vertical;
            width = Math.Min(width + SystemInformation.VerticalScrollBarWidth, maxTextWidth + SystemInformation.VerticalScrollBarWidth);
        }
        ClientSize = new Size(width + Padding.Horizontal, height + Padding.Vertical);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.Control && e.KeyCode == Keys.A) _text.SelectAll();
        };
        Deactivate += (_, _) => CloseSafely();

        // フォーカスを取れなかった場合でも、外側をクリックしたら閉じる
        _outsideClickTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _outsideClickTimer.Tick += (_, _) =>
        {
            bool pressed = NativeMethods.IsKeyDown(VK_LBUTTON) || NativeMethods.IsKeyDown(VK_RBUTTON);
            if (pressed && !Bounds.Contains(Cursor.Position)) CloseSafely();
        };

        FormClosed += (_, _) =>
        {
            _outsideClickTimer.Dispose();
            _font.Dispose();
        };
    }

    /// <summary>候補のうち最初にインストールされているフォントを使う。どれもなければ既定のフォント。</summary>
    private static Font CreateFont(IEnumerable<string> names, float size)
    {
        foreach (string name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var font = new Font(name.Trim(), size);
            // 存在しないフォント名は既定のフォントに置き換えられるので、実際の名前で判定する
            if (string.Equals(font.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) return font;
            font.Dispose();
        }
        return new Font(FontFamily.GenericSansSerif, size);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_borderColor);
        e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    /// <summary>指定位置（通常はマウスカーソル）の右上に、画面からはみ出さないように表示する。</summary>
    public void ShowNear(Point point)
    {
        // カーソルに被らないよう右上に出す。上に収まらなければカーソルの下に出す
        var area = Screen.FromPoint(point).WorkingArea;
        int x = point.X + 8;
        int y = point.Y - Height - 8;
        if (x + Width > area.Right) x = Math.Max(area.Left, area.Right - Width);
        if (y < area.Top) y = Math.Min(point.Y + SystemInformation.CursorSize.Height, area.Bottom - Height);
        Location = new Point(x, y);
        Show();
        Activate();
        _outsideClickTimer.Start();
    }

    private void CloseSafely()
    {
        if (!IsDisposed && !Disposing) Close();
    }
}
