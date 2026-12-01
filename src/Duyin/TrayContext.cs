using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Duyin.Core;

namespace Duyin;

/// <summary>タスクトレイに常駐し、Ctrl+C 2 回押しで選択文字列の注音を表示する。</summary>
internal sealed class TrayContext : ApplicationContext
{
    private const int MaxInputLength = 2000;
    private const int ClipboardWaitMs = 600;

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _enabledItem;
    private readonly DoubleCopyDetector _detector;
    private readonly nint _hIcon;
    private readonly Icon _icon;

    private ZhuyinConverter? _converter;
    private bool _loading;
    private bool _busy;
    private ResultPopup? _popup;

    public TrayContext()
    {
        (_icon, _hIcon) = CreateTrayIcon();

        _enabledItem = new ToolStripMenuItem("有効(&E)") { Checked = true, CheckOnClick = true };
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add(CreateStartupMenuItem());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("辞書ファイルを選択(&D)...", null, (_, _) => SelectDictionaryFile());
        menu.Items.Add("辞書のダウンロードページを開く(&W)", null, (_, _) => OpenDownloadPage());
        menu.Items.Add("このアプリについて(&A)", null, (_, _) => ShowAbout());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了(&X)", null, (_, _) => ExitThread());

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "Duyin",
            ContextMenuStrip = menu,
            Visible = true,
        };

        _detector = new DoubleCopyDetector();
        _detector.DoubleCopy += OnDoubleCopy;

        string? path = DictionaryLocator.Find();
        if (path != null) StartLoading(path);
        else SynchronizationContext.Current?.Post(_ => PromptForDictionary(), null); // メッセージループ開始後に表示
    }

    private static ToolStripMenuItem CreateStartupMenuItem()
    {
        var item = new ToolStripMenuItem("Windows 起動時に実行(&S)");
        try
        {
            StartupRegistration.RefreshPathIfRegistered();
            item.Checked = StartupRegistration.IsRegistered;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            item.Enabled = false;
        }
        item.Click += (_, _) =>
        {
            try
            {
                if (item.Checked) StartupRegistration.Unregister();
                else StartupRegistration.Register();
                item.Checked = StartupRegistration.IsRegistered;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                MessageBox.Show($"スタートアップの設定を変更できませんでした。\n\n{ex.Message}",
                    "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        return item;
    }

    private void SetStatus(string status) =>
        _notifyIcon.Text = Truncate($"Duyin - {status}", 127);

    // ---- 辞書 ----

    private async void StartLoading(string path)
    {
        if (_loading) return;
        _loading = true;
        SetStatus("辞書を読み込み中...");
        try
        {
            var dict = await Task.Run(() => ConcisedDictionaryLoader.LoadFile(path));
            _converter = new ZhuyinConverter(dict);
            DictionaryLocator.Save(path);
            SetStatus($"Ctrl+C 2回で注音表示（{dict.Count:N0}語）");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or System.Xml.XmlException)
        {
            SetStatus("辞書が読み込めません");
            MessageBox.Show($"辞書ファイルを読み込めませんでした。\n\n{path}\n\n{ex.Message}",
                "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (_converter == null) PromptForDictionary();
        }
        finally
        {
            _loading = false;
        }
    }

    private void PromptForDictionary()
    {
        SetStatus("辞書が設定されていません");
        var select = new TaskDialogButton("ファイルを選択...");
        var download = new TaskDialogButton("ダウンロードページを開く") { AllowCloseDialog = false };
        download.Click += (_, _) => OpenDownloadPage();
        var page = new TaskDialogPage
        {
            Caption = "Duyin",
            Heading = "辞書ファイルが見つかりません",
            Text = "教育部《國語辭典簡編本》のデータ（dict_concised_*.zip または .xlsx）を選択してください。\n"
                 + "Duyin.exe と同じフォルダ（または dict フォルダ）に置くと自動で読み込みます。",
            Icon = TaskDialogIcon.Information,
            Buttons = { select, download, TaskDialogButton.Close },
        };
        if (TaskDialog.ShowDialog(page) == select) SelectDictionaryFile();
    }

    private void SelectDictionaryFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "國語辭典簡編本のデータを選択",
            Filter = "國語辭典簡編本 (*.zip;*.xlsx)|*.zip;*.xlsx|すべてのファイル (*.*)|*.*",
        };
        if (dialog.ShowDialog() == DialogResult.OK) StartLoading(dialog.FileName);
    }

    private static void OpenDownloadPage() => OpenUrl(ConcisedDictionaryLoader.DownloadPageUrl);

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(url, "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private static void ShowAbout()
    {
        MessageBox.Show(
            "Duyin — 選択した漢字の注音表示\n\n"
            + "使い方: 文字列を選択して Ctrl+C を 2 回すばやく押します。\n\n"
            + "辞書: 中華民國教育部《國語辭典簡編本》\n"
            + "（創用CC 姓名標示-禁止改作 3.0 臺灣 授權條款）",
            "Duyin について", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---- Ctrl+C 2 回押し ----

    private async void OnDoubleCopy(uint sequenceBeforeCopy)
    {
        if (!_enabledItem.Checked || _busy) return;
        _busy = true;
        try
        {
            // 2 回目のコピーでクリップボードが更新されるのを待つ（更新されなくても 1 回目の内容で処理する）
            var sw = Stopwatch.StartNew();
            while (NativeMethods.GetClipboardSequenceNumber() == sequenceBeforeCopy && sw.ElapsedMilliseconds < ClipboardWaitMs)
            {
                await Task.Delay(30);
            }

            string? text = await ReadClipboardTextAsync();
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            if (text.Length > MaxInputLength) text = text[..MaxInputLength];

            if (_converter == null)
            {
                _notifyIcon.ShowBalloonTip(3000, "Duyin",
                    _loading ? "辞書を読み込み中です。しばらくお待ちください。" : "辞書が設定されていません。",
                    ToolTipIcon.Info);
                return;
            }

            var segments = _converter.Segment(text);
            if (!segments.Any(s => s.IsKnown)) return; // 漢字を含まない選択（英文など）は無視

            ShowPopup(ZhuyinConverter.ToRuns(segments));
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task<string?> ReadClipboardTextAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : null;
            }
            catch (ExternalException)
            {
                await Task.Delay(50); // 他のアプリがクリップボードを開いている
            }
        }
        return null;
    }

    private void ShowPopup(IReadOnlyList<TextRun> runs)
    {
        if (_popup is { IsDisposed: false }) _popup.Close();
        _popup = new ResultPopup(runs);
        _popup.FormClosed += (s, _) =>
        {
            // モードレスのフォームは Close で破棄される
            if (ReferenceEquals(_popup, s)) _popup = null;
        };
        _popup.ShowNear(Cursor.Position);
    }

    // ---- 後始末 ----

    protected override void ExitThreadCore()
    {
        _detector.Dispose();
        _popup?.Close();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
        NativeMethods.DestroyIcon(_hIcon);
        base.ExitThreadCore();
    }

    /// <summary>トレイ用アイコン（青地に白で「注」）を描画する。</summary>
    private static (Icon Icon, nint Handle) CreateTrayIcon()
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            using var path = new GraphicsPath();
            const int r = 8;
            path.AddArc(0, 0, r * 2, r * 2, 180, 90);
            path.AddArc(size - r * 2 - 1, 0, r * 2, r * 2, 270, 90);
            path.AddArc(size - r * 2 - 1, size - r * 2 - 1, r * 2, r * 2, 0, 90);
            path.AddArc(0, size - r * 2 - 1, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var bg = new SolidBrush(ToneColors.Third);
            g.FillPath(bg, path);
            using var font = new Font("Microsoft JhengHei UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("注", font, Brushes.White, new RectangleF(0, 1, size, size), sf);
        }
        nint h = bmp.GetHicon();
        return (Icon.FromHandle(h), h);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
