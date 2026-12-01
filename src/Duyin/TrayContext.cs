using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Duyin.Core;

namespace Duyin;

/// <summary>タスクトレイに常駐し、Ctrl+C 2 回押しで選択文字列の注音を表示する。</summary>
internal sealed class TrayContext : ApplicationContext
{
    private static readonly Color IconBackColor = Color.FromArgb(0x15, 0x65, 0xC0);

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _enabledItem;
    private readonly DoubleCopyDetector _detector;
    private readonly nint _hIcon;
    private readonly Icon _icon;

    private AppSettings _settings;
    private ZhuyinConverter? _converter;
    private string? _loadedDictionaryPath;
    private bool _loading;
    private bool _busy;
    private ResultPopup? _popup;

    public TrayContext()
    {
        _settings = AppSettings.Load();
        (_icon, _hIcon) = CreateTrayIcon();

        _enabledItem = new ToolStripMenuItem("有効(&E)") { Checked = _settings.Enabled, CheckOnClick = true };
        _enabledItem.CheckedChanged += (_, _) =>
        {
            if (_settings.Enabled == _enabledItem.Checked) return;
            _settings.Enabled = _enabledItem.Checked;
            _settings.Save();
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add(CreateStartupMenuItem());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("辞書ファイルを選択(&D)...", null, (_, _) => SelectDictionaryFile());
        menu.Items.Add("辞書のダウンロードページを開く(&W)", null, (_, _) => OpenDownloadPage());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("設定ファイルを開く(&O)", null, (_, _) => OpenSettingsFile());
        menu.Items.Add("設定を再読み込み(&R)", null, (_, _) => ReloadSettings());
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

        _detector = new DoubleCopyDetector { IntervalMs = _settings.DoublePressIntervalMs };
        _detector.DoubleCopy += OnDoubleCopy;

        string? path = DictionaryLocator.Find(_settings.DictionaryPath);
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

    // ---- 設定 ----

    private static void OpenSettingsFile()
    {
        if (!File.Exists(AppSettings.FilePath)) new AppSettings().Save();
        try
        {
            Process.Start(new ProcessStartInfo(AppSettings.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // .json に関連付けがなければメモ帳で開く
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{AppSettings.FilePath}\"") { UseShellExecute = true });
        }
    }

    private void ReloadSettings()
    {
        _settings = AppSettings.Load();
        _detector.IntervalMs = _settings.DoublePressIntervalMs;
        _enabledItem.Checked = _settings.Enabled;

        string? path = DictionaryLocator.Find(_settings.DictionaryPath);
        if (path != null && !string.Equals(path, _loadedDictionaryPath, StringComparison.OrdinalIgnoreCase))
        {
            StartLoading(path);
        }
        _notifyIcon.ShowBalloonTip(2000, "Duyin", "設定を再読み込みしました。", ToolTipIcon.Info);
    }

    private void SetStatus(string status) =>
        _notifyIcon.Text = Truncate($"Duyin - {status}", 127);

    // ---- 辞書 ----

    /// <param name="saveToSettings">読み込めたら設定ファイルの dictionaryPath に保存する（ファイル選択時）。</param>
    private async void StartLoading(string path, bool saveToSettings = false)
    {
        if (_loading) return;
        _loading = true;
        SetStatus("辞書を読み込み中...");
        try
        {
            var dict = await Task.Run(() => ConcisedDictionaryLoader.LoadFile(path));
            _converter = new ZhuyinConverter(dict);
            _loadedDictionaryPath = path;
            if (saveToSettings)
            {
                _settings.DictionaryPath = path;
                _settings.Save();
            }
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
        if (dialog.ShowDialog() == DialogResult.OK) StartLoading(dialog.FileName, saveToSettings: true);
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
            $"Duyin {AppVersion} — 選択した漢字の注音表示\n\n"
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
            while (NativeMethods.GetClipboardSequenceNumber() == sequenceBeforeCopy && sw.ElapsedMilliseconds < _settings.ClipboardWaitMs)
            {
                await Task.Delay(30);
            }

            string? text = await ReadClipboardTextAsync();
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            if (text.Length > _settings.MaxInputLength) text = text[.._settings.MaxInputLength];

            if (_converter == null)
            {
                _notifyIcon.ShowBalloonTip(3000, "Duyin",
                    _loading ? "辞書を読み込み中です。しばらくお待ちください。" : "辞書が設定されていません。",
                    ToolTipIcon.Info);
                return;
            }

            var segments = _converter.Segment(text);
            if (!segments.Any(s => s.IsKnown)) return; // 漢字を含まない選択（英文など）は無視

            ShowPopup(ZhuyinConverter.ToRuns(segments, _settings.Candidates.ToFormat()));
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
        _popup = new ResultPopup(runs, _settings.Popup, ToneColors.FromSettings(_settings.ToneColors));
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

    /// <summary>アイコンの文字に使うフォント（先頭から順にインストール済みのものを使う）。</summary>
    private static readonly string[] IconFonts =
        ["Microsoft JhengHei UI", "Microsoft JhengHei", "Yu Gothic UI", "Meiryo UI", "DFKai-SB", "MS UI Gothic"];

    /// <summary>トレイ用アイコン（青地に白で「讀」）を描画する。表示倍率に合わせた大きさで作る。</summary>
    private static (Icon Icon, nint Handle) CreateTrayIcon()
    {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var path = new GraphicsPath();
            int r = Math.Max(2, size / 5);
            int last = size - 1;
            path.AddArc(0, 0, r * 2, r * 2, 180, 90);
            path.AddArc(last - r * 2, 0, r * 2, r * 2, 270, 90);
            path.AddArc(last - r * 2, last - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(0, last - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var bg = new SolidBrush(IconBackColor);
            g.FillPath(bg, path);

            // DrawString は行の高さが枠を超えると何も描かないことがあるため、
            // 字形をパスにして、字の外形が枠に収まるよう拡大縮小して塗りつぶす
            using var glyph = CreateGlyphPath("讀");
            if (glyph != null)
            {
                var b = glyph.GetBounds();
                float scale = size * 0.80f / Math.Max(b.Width, b.Height);
                using var m = new Matrix();
                m.Translate(size / 2f, size / 2f);
                m.Scale(scale, scale);
                m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                glyph.Transform(m);
                g.FillPath(Brushes.White, glyph);
            }
        }
        nint h = bmp.GetHicon();
        return (Icon.FromHandle(h), h);
    }

    private static GraphicsPath? CreateGlyphPath(string text)
    {
        foreach (string name in IconFonts)
        {
            FontFamily family;
            try
            {
                family = new FontFamily(name);
            }
            catch (ArgumentException)
            {
                continue; // 未インストール
            }
            using (family)
            {
                var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
                var glyph = new GraphicsPath();
                glyph.AddString(text, family, (int)style, 100f, PointF.Empty, StringFormat.GenericDefault);
                var b = glyph.GetBounds();
                if (glyph.PointCount > 0 && b.Width > 1 && b.Height > 1) return glyph;
                glyph.Dispose();
            }
        }
        return null;
    }

    private static string AppVersion =>
        typeof(TrayContext).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}" : "";

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
