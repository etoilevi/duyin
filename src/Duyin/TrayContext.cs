using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Duyin.Core;

namespace Duyin;

/// <summary>タスクトレイに常駐し、Ctrl+C 2 回押し（設定により 1 回）で選択文字列の注音を表示する。</summary>
internal sealed class TrayContext : ApplicationContext
{
    // 有効時は青地に白（Ctrl+C 1 回モードでは青緑の地に黄色。字の面積が大きいので字の色でも区別する）、無効時は灰色地に薄い灰色（目立たないように）、
    // エラー時は赤橙の地に白
    private static readonly Color IconBackColor = Color.FromArgb(0x15, 0x65, 0xC0);
    private static readonly Color IconForeColor = Color.White;
    private static readonly Color DisabledIconBackColor = Color.FromArgb(0x8A, 0x8A, 0x8A);
    private static readonly Color DisabledIconForeColor = Color.FromArgb(0xD6, 0xD6, 0xD6);
    private static readonly Color SinglePressIconBackColor = Color.FromArgb(0x14, 0xB8, 0xA6);
    private static readonly Color SinglePressIconForeColor = Color.FromArgb(0xFF, 0xF1, 0x76);
    private static readonly Color ErrorIconBackColor = Color.FromArgb(0xE6, 0x4A, 0x19);
    private static readonly Color ErrorIconForeColor = Color.White;

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _enabledItem;
    private readonly ToolStripMenuItem _singlePressItem;
    private readonly CopyDetector _detector;
    private readonly nint _hIcon;
    private readonly Icon _icon;
    private readonly nint _hDisabledIcon;
    private readonly Icon _disabledIcon;
    private readonly nint _hSinglePressIcon;
    private readonly Icon _singlePressIcon;
    private readonly nint _hErrorIcon;
    private readonly Icon _errorIcon;

    private AppSettings _settings;
    private ZhuyinConverter? _converter;
    private string? _loadedDictionaryPath;
    private string? _loadingDictionaryPath;
    private int _loadGeneration; // 読み込み要求ごとに増やし、古い要求の結果は捨てる
    private bool _loading;
    private bool _busy;
    private bool _hasError; // 辞書が読み込めない・設定されていない
    private ResultPopup? _popup;

    public TrayContext()
    {
        _settings = AppSettings.Load();
        (_icon, _hIcon) = CreateTrayIcon(IconBackColor, IconForeColor);
        (_disabledIcon, _hDisabledIcon) = CreateTrayIcon(DisabledIconBackColor, DisabledIconForeColor);
        (_singlePressIcon, _hSinglePressIcon) = CreateTrayIcon(SinglePressIconBackColor, SinglePressIconForeColor);
        (_errorIcon, _hErrorIcon) = CreateTrayIcon(ErrorIconBackColor, ErrorIconForeColor);

        _enabledItem = new ToolStripMenuItem("有効(&E)") { Checked = _settings.Enabled, CheckOnClick = true };
        _enabledItem.CheckedChanged += (_, _) =>
        {
            UpdateIcon();
            if (_settings.Enabled == _enabledItem.Checked) return;
            _settings.Enabled = _enabledItem.Checked;
            _settings.Save();
        };
        _detector = new CopyDetector { IntervalMs = _settings.DoublePressIntervalMs, SinglePress = _settings.SinglePress };
        _detector.Triggered += OnCopyTriggered;
        _detector.OtherKeyDown += () => _popup?.Close(); // 1 回押しのとき、次のキー入力でポップアップを閉じる

        _singlePressItem = new ToolStripMenuItem("Ctrl+C 1 回で表示(&1)") { Checked = _settings.SinglePress, CheckOnClick = true };
        _singlePressItem.CheckedChanged += (_, _) =>
        {
            _detector.SinglePress = _singlePressItem.Checked;
            _popup?.Close(); // 表示方法が変わるので、開いているポップアップは閉じる
            UpdateIcon();
            if (_settings.SinglePress == _singlePressItem.Checked) return;
            _settings.Trigger = _singlePressItem.Checked ? AppSettings.TriggerSingle : AppSettings.TriggerDouble;
            _settings.Save();
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add(_singlePressItem);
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
            Text = "Duyin",
            ContextMenuStrip = menu,
        };
        UpdateIcon();
        _notifyIcon.Visible = true;
        // 左ダブルクリックで有効・無効を切り替える（アイコンと設定は CheckedChanged で更新される）
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _enabledItem.Checked = !_enabledItem.Checked;
        };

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
        _singlePressItem.Checked = _settings.SinglePress;

        string? path = DictionaryLocator.Find(_settings.DictionaryPath);
        string? current = _loading ? _loadingDictionaryPath : _loadedDictionaryPath;
        if (path != null && !string.Equals(path, current, StringComparison.OrdinalIgnoreCase))
        {
            StartLoading(path);
        }
        _notifyIcon.ShowBalloonTip(2000, "Duyin", "設定を再読み込みしました。", ToolTipIcon.Info);
    }

    /// <summary>
    /// トレイアイコンのツールチップとアイコンを更新する。
    /// ツールチップは通常「Duyin」だけにし、読み込み中やエラーのときだけ状態を添える。
    /// </summary>
    private void SetStatus(string? status, bool isError = false)
    {
        _notifyIcon.Text = Truncate(status == null ? "Duyin" : $"Duyin - {status}", 127);
        _hasError = isError;
        UpdateIcon();
    }

    // ---- 辞書 ----

    /// <summary>
    /// 辞書を読み込む。読み込み中に呼ばれた場合も新しい読み込みを始め、最後に要求したものの結果だけを使う。
    /// </summary>
    /// <param name="saveToSettings">読み込めたら設定ファイルの dictionaryPath に保存する（ファイル選択時）。</param>
    private async void StartLoading(string path, bool saveToSettings = false)
    {
        int generation = ++_loadGeneration;
        _loading = true;
        _loadingDictionaryPath = path;
        SetStatus("辞書を読み込み中...");
        try
        {
            var dict = await Task.Run(() => ConcisedDictionaryLoader.LoadFile(path));
            if (generation != _loadGeneration) return; // より新しい読み込みが始まっている
            _loading = false;
            _converter = new ZhuyinConverter(dict);
            _loadedDictionaryPath = path;
            if (saveToSettings)
            {
                _settings.DictionaryPath = path;
                _settings.Save();
            }
            SetStatus(null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or System.Xml.XmlException)
        {
            if (generation != _loadGeneration) return; // より新しい読み込みが始まっている
            // ここでファイルを選び直せるよう、ダイアログを出す前に読み込み中の状態を解除する
            _loading = false;
            SetStatus(_converter != null ? "辞書が読み込めません（前の辞書を使用中）" : "辞書が読み込めません", isError: true);
            MessageBox.Show($"辞書ファイルを読み込めませんでした。\n\n{path}\n\n{ex.Message}",
                "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (_converter == null) PromptForDictionary();
        }
        finally
        {
            // 想定外の例外でも読み込み中のままにしない（新しい読み込みが始まっていればそちらに任せる）
            if (generation == _loadGeneration) _loading = false;
        }
    }

    private void PromptForDictionary()
    {
        SetStatus("辞書が設定されていません", isError: true);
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
            $"Duyin バージョン {AppVersion}\n\n"
            + "選択した漢字（繁體字）の読みを注音符號で表示するツールです。\n\n"
            + "【使い方】\n"
            + "読みを調べたい文字列を選択し、Ctrl+C をすばやく 2 回押してください。"
            + "マウスカーソルの近くに注音が表示されます。\n"
            + "・注音は声調ごとに色分けして表示します。\n"
            + "・読みが複数ある語は、候補を「（Ａ／Ｂ）」の形で並べて表示します。\n"
            + "・ポップアップは Esc キーまたは外側のクリックで閉じます。"
            + "ポップアップ上で Ctrl+C を押すと、注音をコピーできます。\n"
            + "・トレイアイコンをダブルクリックすると、有効と無効を切り替えられます。\n"
            + "・トレイメニューの「Ctrl+C 1 回で表示」をオンにすると、Ctrl+C 1 回で表示します。"
            + "このときポップアップはフォーカスを取らず、次のキー入力やクリックで閉じます。\n\n"
            + "【辞書について】\n"
            + "読みは中華民國教育部《國語辭典簡編本》のデータに基づいています。"
            + "「一」「不」の変調は反映せず、辞書の表記どおりに表示します。\n"
            + "辞書データは「創用CC 姓名標示-禁止改作 3.0 臺灣」授權條款のもとで提供されています。",
            "Duyin について", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---- Ctrl+C の検出 ----

    /// <param name="sequenceAtFirst">最初の Ctrl+C を押した時点（コピー前）のクリップボードのシーケンス番号。</param>
    /// <param name="sequenceAtSecond">最後の Ctrl+C を押した時点（コピー前）のクリップボードのシーケンス番号（1 回押しでは同じ値）。</param>
    private async void OnCopyTriggered(uint sequenceAtFirst, uint sequenceAtSecond)
    {
        if (!_enabledItem.Checked || _busy) return;
        _busy = true;
        try
        {
            // 最後のコピーでクリップボードが更新されるのを待つ（2 回押しでは、更新されなくても 1 回目の内容で処理する）
            var sw = Stopwatch.StartNew();
            while (NativeMethods.GetClipboardSequenceNumber() == sequenceAtSecond && sw.ElapsedMilliseconds < _settings.ClipboardWaitMs)
            {
                await Task.Delay(30);
            }

            // 最初の Ctrl+C の時点から一度も更新されていなければ、何もコピーされていない
            // （ターミナルでの Ctrl+C など）。古いクリップボードの内容は表示しない
            if (NativeMethods.GetClipboardSequenceNumber() == sequenceAtFirst) return;

            string? text = await ReadClipboardTextAsync();
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            if (text.Length > _settings.MaxInputLength) text = text[.._settings.MaxInputLength];

            if (_converter == null)
            {
                if (_settings.SinglePress) return; // 普段のコピーのたびに通知しない
                _notifyIcon.ShowBalloonTip(3000, "Duyin",
                    _loading ? "辞書を読み込み中です。しばらくお待ちください。" : "辞書が設定されていません。",
                    ToolTipIcon.Info);
                return;
            }

            var segments = _converter.Segment(text);
            if (!segments.Any(s => s.IsKnown)) return; // 漢字を含まない選択（英文など）は無視

            ShowPopup(DisplayBlockBuilder.Build(segments, _settings.Candidates.ToFormat()));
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

    private void ShowPopup(IReadOnlyList<DisplayBlock> blocks)
    {
        if (_popup is { IsDisposed: false }) _popup.Close();
        // 1 回押しのときは、作業の邪魔をしないようフォーカスを取らない
        bool activate = !_settings.SinglePress;
        _popup = new ResultPopup(blocks, _settings.Popup, ToneColors.FromSettings(_settings.ToneColors), activate);
        _detector.ReportKeyDown = !activate;
        _popup.FormClosed += (s, _) =>
        {
            // モードレスのフォームは Close で破棄される
            if (!ReferenceEquals(_popup, s)) return;
            _popup = null;
            _detector.ReportKeyDown = false;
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
        _disabledIcon.Dispose();
        NativeMethods.DestroyIcon(_hDisabledIcon);
        _singlePressIcon.Dispose();
        NativeMethods.DestroyIcon(_hSinglePressIcon);
        _errorIcon.Dispose();
        NativeMethods.DestroyIcon(_hErrorIcon);
        base.ExitThreadCore();
    }

    /// <summary>状態に合わせてトレイアイコンを切り替える。エラーは有効・無効より優先して示す。</summary>
    private void UpdateIcon()
    {
        _notifyIcon.Icon = _hasError ? _errorIcon
            : !_enabledItem.Checked ? _disabledIcon
            : _singlePressItem.Checked ? _singlePressIcon
            : _icon;
    }

    /// <summary>トレイ用アイコン（角丸の背景に「讀」）を描画する。表示倍率に合わせた大きさで作る。</summary>
    private static (Icon Icon, nint Handle) CreateTrayIcon(Color backColor, Color foreColor)
    {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // 整数座標をピクセルの境界にする（既定はピクセルの中心で、背景と文字の中心が 0.5px ずれる）
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(Color.Transparent);
            using var path = new GraphicsPath();
            int r = Math.Max(2, size / 5);
            path.AddArc(0, 0, r * 2, r * 2, 180, 90);
            path.AddArc(size - r * 2, 0, r * 2, r * 2, 270, 90);
            path.AddArc(size - r * 2, size - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(0, size - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var bg = new SolidBrush(backColor);
            g.FillPath(bg, path);

            // DrawString は行の高さが枠を超えると何も描かないことがあるため、
            // 字形をパスにして、字の外形が枠に収まるよう拡大縮小して塗りつぶす
            using var family = new FontFamily("Microsoft JhengHei UI"); // Windows 10/11 の標準フォント
            using var glyph = new GraphicsPath();
            glyph.AddString("讀", family, (int)FontStyle.Bold, 100f, PointF.Empty, StringFormat.GenericDefault);
            var b = glyph.GetBounds();
            float scale = size * 0.80f / Math.Max(b.Width, b.Height);
            using var m = new Matrix();
            m.Translate(size / 2f, size / 2f);
            m.Scale(scale, scale);
            m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
            glyph.Transform(m);
            using var fg = new SolidBrush(foreColor);
            g.FillPath(fg, glyph);
        }
        nint h = bmp.GetHicon();
        return (Icon.FromHandle(h), h);
    }

    private static string AppVersion =>
        typeof(TrayContext).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}" : "";

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
