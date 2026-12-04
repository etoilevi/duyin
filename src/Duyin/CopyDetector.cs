using System.ComponentModel;
using System.Runtime.InteropServices;
using static Duyin.NativeMethods;

namespace Duyin;

/// <summary>
/// 低レベルキーボードフックで Ctrl+C を検出する。2 回押し・1 回押しのどちらで反応するかを切り替えられる。
/// UI スレッド（メッセージループのあるスレッド）で生成すること。
/// </summary>
internal sealed class CopyDetector : IDisposable
{
    /// <summary>
    /// 表示のきっかけとなる Ctrl+C を検出したときに発生する。
    /// 引数は、最初の Ctrl+C と最後の Ctrl+C それぞれのキー押下時点（アプリがコピーする前）のクリップボードのシーケンス番号。
    /// 1 回押しでは両方とも同じ値になる。
    /// </summary>
    public event Action<uint, uint>? Triggered;

    /// <summary>
    /// Ctrl+C 以外のキー（Ctrl などの修飾キーを除く）が押されたときに発生する。
    /// <see cref="ReportKeyDown"/> が true のときだけ通知する。
    /// </summary>
    public event Action? OtherKeyDown;

    /// <summary>true なら Ctrl+C 1 回で、false なら 2 回押しで <see cref="Triggered"/> を発生させる。</summary>
    public bool SinglePress { get; set; }

    /// <summary>2 回押しとみなす 1 回目と 2 回目の間隔の上限。</summary>
    public int IntervalMs { get; set; } = 500;

    /// <summary><see cref="OtherKeyDown"/> を通知するか（不要なときにキー入力ごとの通知をしないため）。</summary>
    public bool ReportKeyDown { get; set; }

    private readonly LowLevelKeyboardProc _proc; // GC に回収されないよう保持する
    private readonly SynchronizationContext _context;
    private nint _hook;
    private bool _cHeld;
    private long _lastPress = long.MinValue;
    private uint _firstPressSequence;

    public CopyDetector()
    {
        _context = SynchronizationContext.Current
            ?? throw new InvalidOperationException("UI スレッドで生成してください。");
        _proc = HookProc;
        _hook = SetWindowsHookExW(WH_KEYBOARD_LL, _proc, GetModuleHandleW(null), 0);
        if (_hook == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private nint HookProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            int msg = (int)wParam;
            bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
            bool up = msg is WM_KEYUP or WM_SYSKEYUP;

            if (info.vkCode == VK_C)
            {
                if (down && !_cHeld) // キーリピートは無視
                {
                    _cHeld = true;
                    if (IsCtrlOnly())
                    {
                        OnCopyPressed();
                    }
                    else
                    {
                        _lastPress = long.MinValue;
                        NotifyOtherKeyDown();
                    }
                }
                else if (up)
                {
                    _cHeld = false;
                }
            }
            else if (down && !IsModifier((int)info.vkCode))
            {
                // 間に別のキーが押されたら連続とみなさない
                _lastPress = long.MinValue;
                NotifyOtherKeyDown();
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void OnCopyPressed()
    {
        // フック内では重い処理をしない。コピー前のシーケンス番号を渡して UI スレッドで処理する
        uint current = GetClipboardSequenceNumber();
        if (SinglePress)
        {
            _context.Post(_ => Triggered?.Invoke(current, current), null);
            return;
        }

        long now = Environment.TickCount64;
        if (_lastPress != long.MinValue && now - _lastPress <= IntervalMs)
        {
            _lastPress = long.MinValue; // 3 回目は新たな 1 回目として扱う
            uint first = _firstPressSequence;
            _context.Post(_ => Triggered?.Invoke(first, current), null);
        }
        else
        {
            _lastPress = now;
            _firstPressSequence = current;
        }
    }

    private void NotifyOtherKeyDown()
    {
        if (ReportKeyDown) _context.Post(_ => OtherKeyDown?.Invoke(), null);
    }

    private static bool IsCtrlOnly() =>
        IsKeyDown(VK_CONTROL) && !IsKeyDown(VK_MENU) && !IsKeyDown(VK_SHIFT)
        && !IsKeyDown(VK_LWIN) && !IsKeyDown(VK_RWIN);

    private static bool IsModifier(int vk) =>
        vk is VK_SHIFT or VK_CONTROL or VK_MENU or VK_LWIN or VK_RWIN
            or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5; // L/R Shift, Ctrl, Alt

    public void Dispose()
    {
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
    }
}
