using Duyin.Core;

namespace Duyin;

/// <summary>
/// 変換結果を声調で色分けして表示する、枠なしの最小限のポップアップ。
/// Esc またはポップアップの外をクリックすると閉じる。Ctrl+C で注音をコピーする。
/// </summary>
internal sealed class ResultPopup : Form
{
    private const int CS_DROPSHADOW = 0x00020000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int MinMaxInfoMinTrackSizeOffset = 24; // MINMAXINFO.ptMinTrackSize

    private readonly ZhuyinView _view;
    private readonly Font _font;
    private readonly Font? _annotationFont;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;
    private readonly Color _borderColor;
    private readonly bool _activate;

    /// <param name="activate">
    /// true なら表示時にフォーカスを取る（Esc で閉じる・Ctrl+C で注音をコピーできる）。
    /// false ならフォーカスを取らず、元のウィンドウでの作業を妨げない（閉じるのは呼び出し側や外側のクリック）。
    /// </param>
    public ResultPopup(IReadOnlyList<DisplayBlock> blocks, AppSettings.PopupSettings settings, ToneColors colors,
                       bool activate = true)
    {
        _activate = activate;
        var defaults = new AppSettings.PopupSettings();
        var backColor = AppSettings.ParseColor(settings.BackColor, defaults.BackColor);
        _borderColor = AppSettings.ParseColor(settings.BorderColor, defaults.BorderColor);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = backColor;
        // 余白は 100%（96 DPI）のときのピクセル数として、表示倍率に合わせて拡大する。1px は枠線
        float scale = DeviceDpi / 96f;
        int horizontal = 1 + (int)Math.Round(settings.PaddingHorizontal * scale);
        int vertical = 1 + (int)Math.Round(settings.PaddingVertical * scale);
        Padding = new Padding(horizontal, vertical, horizontal, vertical);

        _font = CreateFont(settings.Fonts, settings.FontSize);
        _annotationFont = settings.ShowOriginal ? CreateFont(settings.Fonts, settings.OriginalFontSize) : null;
        var annotationColor = AppSettings.ParseColor(settings.OriginalColor, defaults.OriginalColor);
        _view = new ZhuyinView(blocks, _font, _annotationFont, annotationColor, settings.ShowWordUnderline,
                               settings.SyllableGap, colors, settings.MaxWidth)
        {
            BackColor = backColor,
        };

        // 本文がちょうど収まる大きさにする（幅を超えたら折り返し、高さを超えたらスクロール）
        var host = new Panel { Dock = DockStyle.Fill, BackColor = backColor };
        host.Controls.Add(_view);
        int width = _view.Width;
        int height = _view.Height;
        if (height > settings.MaxHeight)
        {
            height = settings.MaxHeight;
            width += SystemInformation.VerticalScrollBarWidth;
            host.AutoScroll = true;
        }
        Controls.Add(host);
        ClientSize = new Size(width + Padding.Horizontal, height + Padding.Vertical);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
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
            _annotationFont?.Dispose();
        };
    }

    /// <summary>候補のうち最初にインストールされているフォントを使う。どれもなければ既定のフォント。</summary>
    private static Font CreateFont(IEnumerable<string> names, float size)
    {
        foreach (string name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            try
            {
                // 未インストールのフォント名は例外になる（Font のように黙って置き換えられない）
                using var family = new FontFamily(name.Trim());
                return new Font(family, size);
            }
            catch (ArgumentException)
            {
            }
        }
        return new Font(FontFamily.GenericSansSerif, size);
    }

    /// <summary>表示中の注音をプレーンテキストでコピーする。</summary>
    private void CopyToClipboard()
    {
        try
        {
            Clipboard.SetText(_view.PlainText);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // クリップボードが他のアプリに使用中
        }
    }

    protected override bool ShowWithoutActivation => !_activate;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (!_activate) cp.ExStyle |= WS_EX_NOACTIVATE;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_GETMINMAXINFO)
        {
            // Windows 既定の最小サイズ（SM_CXMINTRACK など）で本文より大きくならないようにする
            System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, MinMaxInfoMinTrackSizeOffset, 1);
            System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, MinMaxInfoMinTrackSizeOffset + 4, 1);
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
        if (_activate) Activate();
        _outsideClickTimer.Start();
    }

    private void CloseSafely()
    {
        if (!IsDisposed && !Disposing) Close();
    }
}
