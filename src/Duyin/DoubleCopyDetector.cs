using System.ComponentModel;
using System.Runtime.InteropServices;
using static Duyin.NativeMethods;

namespace Duyin;

/// <summary>
/// 低レベルキーボードフックで Ctrl+C の 2 回押しを検出する。
/// UI スレッド（メッセージループのあるスレッド）で生成すること。
/// </summary>
internal sealed class DoubleCopyDetector : IDisposable
{
    /// <summary>
    /// 2 回目の Ctrl+C を検出したときに発生する。
    /// 引数は 1 回目・2 回目それぞれのキー押下時点（アプリがコピーする前）のクリップボードのシーケンス番号。
    /// </summary>
    public event Action<uint, uint>? DoubleCopy;

    /// <summary>1 回目と 2 回目の間隔の上限。</summary>
    public int IntervalMs { get; set; } = 500;

    private readonly LowLevelKeyboardProc _proc; // GC に回収されないよう保持する
    private readonly SynchronizationContext _context;
    private nint _hook;
    private bool _cHeld;
    private long _lastPress = long.MinValue;
    private uint _firstPressSequence;

    public DoubleCopyDetector()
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
                    if (IsCtrlOnly()) OnCopyPressed();
                    else _lastPress = long.MinValue;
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
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void OnCopyPressed()
    {
        long now = Environment.TickCount64;
        if (_lastPress != long.MinValue && now - _lastPress <= IntervalMs)
        {
            _lastPress = long.MinValue; // 3 回目は新たな 1 回目として扱う
            // フック内では重い処理をしない。コピー前のシーケンス番号を渡して UI スレッドで処理する
            uint first = _firstPressSequence;
            uint second = GetClipboardSequenceNumber();
            _context.Post(_ => DoubleCopy?.Invoke(first, second), null);
        }
        else
        {
            _lastPress = now;
            _firstPressSequence = GetClipboardSequenceNumber();
        }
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
