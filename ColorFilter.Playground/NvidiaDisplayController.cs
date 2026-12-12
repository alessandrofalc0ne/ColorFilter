using System.Runtime.InteropServices;
using System.Text;

namespace ColorFilter.Playground;

/// <summary>
/// Holds raw NVAPI Vibrance (0..63) and Hue (0..359) values captured from a display.
/// </summary>
public readonly record struct NvidiaColorState(int DvcLevel, int HueAngle);

public sealed class NvidiaDisplayController : IDisposable
{
    // Internal NVAPI function IDs queried via nvapi_QueryInterface
    private const uint ID_INITIALIZE = 0x0150E828;
    private const uint ID_ENUM_NVIDIA_DISPLAY_HANDLE = 0x9ABDD40D;
    private const uint ID_GET_ASSOCIATED_DISPLAY_NAME = 0x22A78B05;
    private const uint ID_GET_DVC_INFO = 0x4085DE45;
    private const uint ID_SET_DVC_LEVEL = 0x172409B4;
    private const uint ID_GET_HUE_INFO = 0x95B64341;
    private const uint ID_SET_HUE_ANGLE = 0xF5A0F22C;

    [StructLayout(LayoutKind.Sequential)]
    private struct NV_DISPLAY_DVC_INFO
    {
        public uint Version;
        public int CurrentLevel;
        public int MinLevel;
        public int MaxLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NV_DISPLAY_HUE_INFO
    {
        public uint Version;
        public int CurrentHueAngle;
        public int DefaultHueAngle;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QueryInterfaceDelegate(uint functionId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumDisplayHandleDelegate(uint index, out IntPtr displayHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetAssociatedDisplayNameDelegate(IntPtr displayHandle, [Out] byte[] displayName);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetDvcInfoDelegate(IntPtr displayHandle, uint outputId, ref NV_DISPLAY_DVC_INFO dvcInfo);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetDvcLevelDelegate(IntPtr displayHandle, uint outputId, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetHueInfoDelegate(IntPtr displayHandle, uint outputId, ref NV_DISPLAY_HUE_INFO hueInfo);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetHueAngleDelegate(IntPtr displayHandle, uint outputId, int angle);

    private IntPtr _libraryHandle;
    private QueryInterfaceDelegate? _queryInterface;
    private GetDvcInfoDelegate? _getDvcInfo;
    private SetDvcLevelDelegate? _setDvcLevel;
    private GetHueInfoDelegate? _getHueInfo;
    private SetHueAngleDelegate? _setHueAngle;

    // Maps Windows monitor names (e.g. "\\.\DISPLAY1") to their NVAPI display handle
    private readonly Dictionary<string, IntPtr> _displayHandlesByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IntPtr> _allDisplayHandles = new();

    public bool IsAvailable { get; private set; }
    public int DisplayCount => _allDisplayHandles.Count;

    public NvidiaDisplayController()
    {
        TryInitialize();
    }

    private void TryInitialize()
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out _libraryHandle))
            return;

        if (!NativeLibrary.TryGetExport(_libraryHandle, "nvapi_QueryInterface", out IntPtr queryPtr))
            return;

        _queryInterface = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(queryPtr);

        var initialize = ResolveFunction<InitializeDelegate>(ID_INITIALIZE);
        var enumDisplays = ResolveFunction<EnumDisplayHandleDelegate>(ID_ENUM_NVIDIA_DISPLAY_HANDLE);
        var getDisplayName = ResolveFunction<GetAssociatedDisplayNameDelegate>(ID_GET_ASSOCIATED_DISPLAY_NAME);
        _getDvcInfo = ResolveFunction<GetDvcInfoDelegate>(ID_GET_DVC_INFO);
        _setDvcLevel = ResolveFunction<SetDvcLevelDelegate>(ID_SET_DVC_LEVEL);
        _getHueInfo = ResolveFunction<GetHueInfoDelegate>(ID_GET_HUE_INFO);
        _setHueAngle = ResolveFunction<SetHueAngleDelegate>(ID_SET_HUE_ANGLE);

        if (initialize == null || enumDisplays == null || _setDvcLevel == null || _setHueAngle == null)
            return;

        if (initialize() != 0)
            return;

        EnumerateDisplays(enumDisplays, getDisplayName);
        IsAvailable = _allDisplayHandles.Count > 0;
    }

    private TDelegate? ResolveFunction<TDelegate>(uint functionId) where TDelegate : Delegate
    {
        if (_queryInterface == null) return null;

        IntPtr fnPtr = _queryInterface(functionId);
        if (fnPtr == IntPtr.Zero) return null;

        return Marshal.GetDelegateForFunctionPointer<TDelegate>(fnPtr);
    }

    private void EnumerateDisplays(
        EnumDisplayHandleDelegate enumDisplays,
        GetAssociatedDisplayNameDelegate? getDisplayName)
    {
        uint index = 0;
        while (true)
        {
            int status = enumDisplays(index, out IntPtr handle);
            if (status != 0)
                break;

            _allDisplayHandles.Add(handle);

            if (getDisplayName != null)
            {
                // NvAPI_ShortString is a 64-byte null-terminated ANSI buffer
                byte[] nameBuffer = new byte[64];
                if (getDisplayName(handle, nameBuffer) == 0)
                {
                    int nullIndex = Array.IndexOf(nameBuffer, (byte)0);
                    int length = nullIndex >= 0 ? nullIndex : nameBuffer.Length;
                    string monitorName = Encoding.ASCII.GetString(nameBuffer, 0, length);

                    if (!string.IsNullOrWhiteSpace(monitorName))
                    {
                        _displayHandlesByName[monitorName] = handle;
                    }
                }
            }

            index++;
        }
    }

    /// <summary>
    /// Captures the actual Vibrance and Hue currently configured in the NVIDIA driver for each display.
    /// </summary>
    public Dictionary<string, NvidiaColorState> CaptureCurrentStates()
    {
        var states = new Dictionary<string, NvidiaColorState>(StringComparer.OrdinalIgnoreCase);
        if (!IsAvailable) return states;

        foreach (var (monitorName, handle) in _displayHandlesByName)
        {
            int dvcLevel = 0;
            int hueAngle = 0;

            if (_getDvcInfo != null)
            {
                var dvcInfo = new NV_DISPLAY_DVC_INFO
                {
                    Version = (uint)Marshal.SizeOf<NV_DISPLAY_DVC_INFO>() | (1u << 16)
                };

                if (_getDvcInfo(handle, 0, ref dvcInfo) == 0)
                {
                    dvcLevel = dvcInfo.CurrentLevel;
                }
            }

            if (_getHueInfo != null)
            {
                var hueInfo = new NV_DISPLAY_HUE_INFO
                {
                    Version = (uint)Marshal.SizeOf<NV_DISPLAY_HUE_INFO>() | (1u << 16)
                };

                if (_getHueInfo(handle, 0, ref hueInfo) == 0)
                {
                    hueAngle = hueInfo.CurrentHueAngle;
                }
            }

            states[monitorName] = new NvidiaColorState(dvcLevel, hueAngle);
        }

        return states;
    }

    /// <summary>
    /// Sets Digital Vibrance (50..100% -> 0..63) on a specific monitor, or on all displays if targetMonitor is null.
    /// </summary>
    public void SetVibrancePercentage(int vibrancePct, string? targetMonitor = null)
    {
        if (!IsAvailable || _setDvcLevel == null) return;

        int level = Math.Clamp((int)Math.Round((vibrancePct - 50.0) / 50.0 * 63.0), 0, 63);

        foreach (IntPtr handle in ResolveTargetHandles(targetMonitor))
        {
            _setDvcLevel(handle, 0, level);
        }
    }

    /// <summary>
    /// Sets the NVIDIA hue angle (0..359) on a specific monitor, or on all displays if targetMonitor is null.
    /// </summary>
    public void SetHueAngle(int angle, string? targetMonitor = null)
    {
        if (!IsAvailable || _setHueAngle == null) return;

        int clampedAngle = Math.Clamp(angle, 0, 359);

        foreach (IntPtr handle in ResolveTargetHandles(targetMonitor))
        {
            _setHueAngle(handle, 0, clampedAngle);
        }
    }

    /// <summary>
    /// Restores exact raw Vibrance and Hue values previously captured from the NVIDIA driver.
    /// </summary>
    public void RestoreStates(Dictionary<string, NvidiaColorState> savedStates)
    {
        if (!IsAvailable || _setDvcLevel == null || _setHueAngle == null) return;

        foreach (var (monitorName, state) in savedStates)
        {
            if (_displayHandlesByName.TryGetValue(monitorName, out IntPtr handle))
            {
                _setDvcLevel(handle, 0, state.DvcLevel);
                _setHueAngle(handle, 0, state.HueAngle);
            }
        }
    }

    private IEnumerable<IntPtr> ResolveTargetHandles(string? targetMonitor)
    {
        if (!string.IsNullOrWhiteSpace(targetMonitor) &&
            _displayHandlesByName.TryGetValue(targetMonitor, out IntPtr singleHandle))
        {
            return [singleHandle];
        }

        return _allDisplayHandles;
    }

    public void Dispose()
    {
        if (_libraryHandle != IntPtr.Zero)
        {
            NativeLibrary.Free(_libraryHandle);
            _libraryHandle = IntPtr.Zero;
        }
    }
}