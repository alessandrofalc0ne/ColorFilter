using System.Runtime.InteropServices;

namespace ColorFilter.Playground;

public sealed class NvidiaDisplayController : IDisposable
{
    // Internal NVAPI function IDs queried via nvapi_QueryInterface
    private const uint ID_INITIALIZE = 0x0150E828;
    private const uint ID_ENUM_NVIDIA_DISPLAY_HANDLE = 0x9ABDD40D;
    private const uint ID_SET_DVC_LEVEL = 0x172409B4;
    private const uint ID_SET_HUE_ANGLE = 0xF5A0F22C;

    // Unmanaged C function pointer delegates (equivalent to ctypes.CFUNCTYPE)
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QueryInterfaceDelegate(uint functionId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumDisplayHandleDelegate(uint index, out IntPtr displayHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetDvcLevelDelegate(IntPtr displayHandle, uint outputId, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetHueAngleDelegate(IntPtr displayHandle, uint outputId, int angle);

    private IntPtr _libraryHandle;
    private QueryInterfaceDelegate? _queryInterface;
    private SetDvcLevelDelegate? _setDvcLevel;
    private SetHueAngleDelegate? _setHueAngle;

    private readonly List<IntPtr> _displayHandles = new();

    public bool IsAvailable { get; private set; }
    public int DisplayCount => _displayHandles.Count;

    public NvidiaDisplayController()
    {
        TryInitialize();
    }

    private void TryInitialize()
    {
        // Safely load nvapi64.dll (returns false on non-NVIDIA systems without crashing)
        if (!NativeLibrary.TryLoad("nvapi64.dll", out _libraryHandle))
            return;

        if (!NativeLibrary.TryGetExport(_libraryHandle, "nvapi_QueryInterface", out IntPtr queryPtr))
            return;

        _queryInterface = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(queryPtr);

        var initialize = ResolveFunction<InitializeDelegate>(ID_INITIALIZE);
        var enumDisplays = ResolveFunction<EnumDisplayHandleDelegate>(ID_ENUM_NVIDIA_DISPLAY_HANDLE);
        _setDvcLevel = ResolveFunction<SetDvcLevelDelegate>(ID_SET_DVC_LEVEL);
        _setHueAngle = ResolveFunction<SetHueAngleDelegate>(ID_SET_HUE_ANGLE);

        if (initialize == null || enumDisplays == null || _setDvcLevel == null || _setHueAngle == null)
            return;

        // 0 means NVAPI_OK
        if (initialize() != 0)
            return;

        EnumerateDisplays(enumDisplays);
        IsAvailable = _displayHandles.Count > 0;
    }

    private TDelegate? ResolveFunction<TDelegate>(uint functionId) where TDelegate : Delegate
    {
        if (_queryInterface == null) return null;

        IntPtr fnPtr = _queryInterface(functionId);
        if (fnPtr == IntPtr.Zero) return null;

        return Marshal.GetDelegateForFunctionPointer<TDelegate>(fnPtr);
    }

    private void EnumerateDisplays(EnumDisplayHandleDelegate enumDisplays)
    {
        uint index = 0;
        while (true)
        {
            int status = enumDisplays(index, out IntPtr handle);
            if (status != 0)
                break;

            _displayHandles.Add(handle);
            index++;
        }
    }

    /// <summary>
    /// Sets Digital Vibrance using a percentage scale (50% = default, 100% = max).
    /// Maps 50..100% to NVAPI's internal 0..63 range.
    /// </summary>
    public void SetVibrancePercentage(int vibrancePct)
    {
        if (!IsAvailable || _setDvcLevel == null) return;

        int level = Math.Clamp((int)Math.Round((vibrancePct - 50.0) / 50.0 * 63.0), 0, 63);

        foreach (IntPtr handle in _displayHandles)
        {
            _setDvcLevel(handle, 0, level);
        }
    }

    /// <summary>
    /// Sets the NVIDIA color hue angle in degrees (0..359).
    /// </summary>
    public void SetHueAngle(int angle)
    {
        if (!IsAvailable || _setHueAngle == null) return;

        int clampedAngle = Math.Clamp(angle, 0, 359);

        foreach (IntPtr handle in _displayHandles)
        {
            _setHueAngle(handle, 0, clampedAngle);
        }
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