using Duyin.Core;

namespace Duyin;

/// <summary>変換結果を声調で色分けして表示する小さなウィンドウ。</summary>
internal sealed class ResultPopup : Form
{
    private const int MinTextWidth = 240;
    private const int MaxTextWidth = 640;
    private const int MaxTextHeight = 360;

    private readonly RichTextBox _text;

    public ResultPopup(string original, IReadOnlyList<TextRun> runs)
    {
        Text = "Duyin";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = SystemColors.Window;
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(10, 8, 10, 8);

        var zhuyinFont = new Font("Microsoft JhengHei UI", 16f);
        var originalFont = new Font("Microsoft JhengHei UI", 10f);

        var originalLabel = new Label
        {
            Dock = DockStyle.Top,
            Text = original.ReplaceLineEndings(" "),
            Font = originalFont,
            ForeColor = SystemColors.GrayText,
            AutoEllipsis = true,
            Height = originalFont.Height + 6,
            UseMnemonic = false,
        };

        _text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = SystemColors.Window,
            Font = zhuyinFont,
            DetectUrls = false,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            ShortcutsEnabled = true,
        };
        foreach (var run in runs)
        {
            _text.SelectionStart = _text.TextLength;
            _text.SelectionLength = 0;
            _text.SelectionColor = ToneColors.For(run.Tone);
            _text.AppendText(run.Text);
        }
        _text.SelectionStart = 0;

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 6, 0, 0),
        };
        foreach (var (label, tone) in ToneColors.Legend)
        {
            bottom.Controls.Add(new Label
            {
                Text = label,
                ForeColor = ToneColors.For(tone),
                Font = originalFont,
                AutoSize = true,
                Margin = new Padding(0, 6, 6, 0),
            });
        }
        var copyButton = new Button { Text = "コピー", AutoSize = true, Margin = new Padding(12, 0, 0, 0) };
        copyButton.Click += (_, _) => CopyToClipboard();
        var closeButton = new Button { Text = "閉じる", AutoSize = true };
        closeButton.Click += (_, _) => Close();
        bottom.Controls.Add(copyButton);
        bottom.Controls.Add(closeButton);
        CancelButton = closeButton;

        Controls.Add(_text);
        Controls.Add(originalLabel);
        Controls.Add(bottom);

        // 本文の大きさに合わせてウィンドウサイズを決める
        string plain = string.Concat(runs.Select(r => r.Text));
        var measured = TextRenderer.MeasureText(plain, zhuyinFont, new Size(MaxTextWidth, 0),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        int textWidth = Math.Clamp(measured.Width + 24, MinTextWidth, MaxTextWidth);
        int textHeight = Math.Clamp(measured.Height + 12, zhuyinFont.Height + 12, MaxTextHeight);
        int bottomHeight = bottom.GetPreferredSize(Size.Empty).Height;
        textWidth = Math.Max(textWidth, bottom.GetPreferredSize(Size.Empty).Width);
        ClientSize = new Size(
            textWidth + Padding.Horizontal,
            originalLabel.Height + textHeight + bottomHeight + Padding.Vertical);

        Deactivate += (_, _) =>
        {
            if (!IsDisposed && !Disposing) Close();
        };
        FormClosed += (_, _) =>
        {
            zhuyinFont.Dispose();
            originalFont.Dispose();
        };
    }

    /// <summary>指定位置（通常はマウスカーソル）の近くに、画面からはみ出さないように表示する。</summary>
    public void ShowNear(Point point)
    {
        var area = Screen.FromPoint(point).WorkingArea;
        int x = point.X + 12;
        int y = point.Y + 16;
        if (x + Width > area.Right) x = Math.Max(area.Left, area.Right - Width);
        if (y + Height > area.Bottom) y = Math.Max(area.Top, point.Y - Height - 8);
        Location = new Point(x, y);
        Show();
        Activate();
    }

    private void CopyToClipboard()
    {
        // 色付き（RTF）とプレーンテキストの両方を入れる
        var data = new DataObject();
        data.SetData(DataFormats.Rtf, _text.Rtf);
        data.SetData(DataFormats.UnicodeText, _text.Text);
        try
        {
            Clipboard.SetDataObject(data, copy: true, retryTimes: 5, retryDelay: 50);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // クリップボードが他のアプリに使用中。何もしない
        }
    }
}
