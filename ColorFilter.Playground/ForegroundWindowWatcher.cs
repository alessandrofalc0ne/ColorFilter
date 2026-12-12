using System.Runtime.InteropServices;

namespace ColorFilter.Playground;

/// <summary>
/// Describes the currently focused window's executable and the Windows display hosting it.
/// </summary>
public readonly record struct ForegroundWindowInfo(string? ExecutableName, string? MonitorName);

public sealed class ForegroundWindowWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor;
        public RECT WorkArea;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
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

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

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

    private readonly WinEventDelegate _winEventCallback;
    private readonly ManualResetEventSlim _startedEvent = new(false);

    private Thread? _hookThread;
    private uint _nativeThreadId;
    private bool _disposed;

    /// <summary>
    /// Fired whenever the active foreground window changes.
    /// </summary>
    public event Action<ForegroundWindowInfo>? ForegroundWindowChanged;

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
            WINEVENT_OUTOFCONTEXT);

        _startedEvent.Set();

        IntPtr initialHwnd = GetForegroundWindow();
        if (initialHwnd != IntPtr.Zero)
        {
            ForegroundWindowChanged?.Invoke(InspectWindow(initialHwnd));
        }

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

        ForegroundWindowChanged?.Invoke(InspectWindow(hwnd));
    }

    private static ForegroundWindowInfo InspectWindow(IntPtr hwnd)
    {
        string? exeName = GetExecutableNameFromWindow(hwnd);
        string? monitorName = GetMonitorNameFromWindow(hwnd);
        return new ForegroundWindowInfo(exeName, monitorName);
    }

    private static string? GetMonitorNameFromWindow(IntPtr hwnd)
    {
        IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (hMonitor == IntPtr.Zero) return null;

        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
        return GetMonitorInfo(hMonitor, ref info) ? info.DeviceName : null;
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