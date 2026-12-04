using System.Runtime.InteropServices;

namespace AutoClickerTester.Interop;

/// <summary>
/// Runs the low-level hooks on a dedicated high-priority thread with its own
/// message loop. Windows delivers low-level hook callbacks on the installing
/// thread, so hosting them on the UI thread would let rendering and layout
/// delay them, bunching clicks together and timestamping them late.
/// </summary>
public sealed class InputHookThread : IDisposable
{
    private const uint WM_QUIT = 0x0012;
    private const uint PM_NOREMOVE = 0x0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private uint _threadId;

    public InputHookThread(LowLevelMouseHook mouseHook, LowLevelKeyboardHook keyboardHook)
    {
        _thread = new Thread(() => Run(mouseHook, keyboardHook))
        {
            IsBackground = true,
            Name = "Input hooks",
            Priority = ThreadPriority.Highest
        };
        _thread.Start();
        _started.Wait();
    }

    private void Run(LowLevelMouseHook mouseHook, LowLevelKeyboardHook keyboardHook)
    {
        _threadId = GetCurrentThreadId();

        // Forces creation of this thread's message queue so a quit message
        // posted from Dispose can't be lost.
        PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE);

        mouseHook.Install();
        keyboardHook.Install();
        _started.Set();

        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0)
        {
        }

        mouseHook.Uninstall();
        keyboardHook.Uninstall();
    }

    public void Dispose()
    {
        PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(TimeSpan.FromSeconds(1));
        _started.Dispose();
    }
}
