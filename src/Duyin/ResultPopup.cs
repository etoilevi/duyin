using Duyin.Core;

namespace Duyin;

/// <summary>
/// 変換結果を声調で色分けして表示する、枠なしの最小限のポップアップ。
/// Esc またはポップアップの外をクリックすると閉じる。
/// </summary>
internal sealed class ResultPopup : Form
{
    private const int MaxTextWidth = 560;
    private const int MaxTextHeight = 320;
    private const int Inset = 4;
    private const int CS_DROPSHADOW = 0x00020000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private static readonly Color BorderColor = Color.FromArgb(0xBD, 0xBD, 0xBD);

    private readonly RichTextBox _text;
    private readonly Font _font;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;

    public ResultPopup(IReadOnlyList<TextRun> runs)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = SystemColors.Window;
        Padding = new Padding(1 + Inset); // 1px は枠線

        _font = CreateFont(14f);
        _text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = SystemColors.Window,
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
            _text.SelectionColor = ToneColors.For(run.Tone);
            _text.AppendText(run.Text);
        }
        _text.SelectionStart = 0;
        Controls.Add(_text);

        // 本文がちょうど収まる大きさにする（長い場合は折り返し、さらに長ければスクロール）
        string plain = string.Concat(runs.Select(r => r.Text));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding;
        var measured = TextRenderer.MeasureText(plain, _font, new Size(MaxTextWidth, 0), flags);
        int width = Math.Min(measured.Width + 6, MaxTextWidth);
        int height = measured.Height + 4;
        if (height > MaxTextHeight)
        {
            height = MaxTextHeight;
            _text.ScrollBars = RichTextBoxScrollBars.Vertical;
            width = Math.Min(width + SystemInformation.VerticalScrollBarWidth, MaxTextWidth + SystemInformation.VerticalScrollBarWidth);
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

    /// <summary>標楷體（DFKai-SB）を使う。未インストールなら Microsoft JhengHei UI にする。</summary>
    private static Font CreateFont(float size)
    {
        foreach (string name in new[] { "DFKai-SB", "標楷體", "Microsoft JhengHei UI" })
        {
            var font = new Font(name, size);
            // 存在しないフォント名は既定のフォントに置き換えられるので、実際の名前で判定する
            if (string.Equals(font.Name, name, StringComparison.OrdinalIgnoreCase)) return font;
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
        using var pen = new Pen(BorderColor);
        e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    /// <summary>指定位置（通常はマウスカーソル）の近くに、画面からはみ出さないように表示する。</summary>
    public void ShowNear(Point point)
    {
        var area = Screen.FromPoint(point).WorkingArea;
        int x = point.X + 8;
        int y = point.Y + 16;
        if (x + Width > area.Right) x = Math.Max(area.Left, area.Right - Width);
        if (y + Height > area.Bottom) y = Math.Max(area.Top, point.Y - Height - 4);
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
