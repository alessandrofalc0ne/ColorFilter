using System.Runtime.InteropServices;

namespace ColorFilter.Playground;

public sealed class ForegroundWindowWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint WM_QUIT = 0x0012;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public POINT Pt;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(
        uint dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
        uint dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess,
        uint dwFlags,
        char[] lpExeName,
        ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    // Keep a class-level reference so the Garbage Collector never collects the unmanaged callback
    private readonly WinEventDelegate _winEventCallback;
    private readonly ManualResetEventSlim _startedEvent = new(false);

    private Thread? _hookThread;
    private uint _nativeThreadId;
    private bool _disposed;

    /// <summary>
    /// Fired whenever the active foreground window changes. Passes the executable file name (e.g., "cs2.exe").
    /// </summary>
    public event Action<string?>? ForegroundProcessChanged;

    public ForegroundWindowWatcher()
    {
        _winEventCallback = OnWinEventReceived;
    }

    public void Start()
    {
        if (_hookThread != null) return;

        _hookThread = new Thread(MessageLoop)
        {
            Name = "WinEventHookThread",
            IsBackground = true
        };
        _hookThread.Start();
        _startedEvent.Wait();
    }

    private void MessageLoop()
    {
        _nativeThreadId = GetCurrentThreadId();

        IntPtr hook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventCallback,
            0,
            0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        _startedEvent.Set();

        // Evaluate the window that is already focused at startup
        IntPtr initialHwnd = GetForegroundWindow();
        if (initialHwnd != IntPtr.Zero)
        {
            ForegroundProcessChanged?.Invoke(GetExecutableNameFromWindow(initialHwnd));
        }

        // Blocks at 0% CPU until Windows posts a window event or WM_QUIT
        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        if (hook != IntPtr.Zero)
        {
            UnhookWinEvent(hook);
        }
    }

    private void OnWinEventReceived(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero) return;

        string? exeName = GetExecutableNameFromWindow(hwnd);
        ForegroundProcessChanged?.Invoke(exeName);
    }

    private static string? GetExecutableNameFromWindow(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint processId);
        if (processId == 0) return null;

        IntPtr processHandle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (processHandle == IntPtr.Zero) return null;

        try
        {
            char[] buffer = new char[1024];
            uint size = (uint)buffer.Length;

            if (QueryFullProcessImageName(processHandle, 0, buffer, ref size))
            {
                string fullPath = new string(buffer, 0, (int)size);
                return Path.GetFileName(fullPath);
            }

            return null;
        }
        finally
        {
            CloseHandle(processHandle);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_nativeThreadId != 0)
        {
            PostThreadMessage(_nativeThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        _hookThread?.Join(TimeSpan.FromSeconds(1));
        _startedEvent.Dispose();
    }
}