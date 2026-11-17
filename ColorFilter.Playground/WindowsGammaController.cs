using System.Runtime.InteropServices;

namespace ColorFilter.Playground;

public class WindowsGammaController
{
    // --- Win32 API Declarations ---

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDC(
        string lpszDriver,
        string lpszDevice,
        string? lpszOutput,
        IntPtr lpInitData);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDeviceGammaRamp(IntPtr hdc, [Out] ushort[] lpRamp);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDeviceGammaRamp(IntPtr hdc, [In] ushort[] lpRamp);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(
        string? lpDevice,
        uint iDevNum,
        ref DISPLAY_DEVICE lpDisplayDevice,
        uint dwFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    private const int DISPLAY_DEVICE_ACTIVE = 0x00000001;

    // --- Public Methods ---

    /// <summary>
    /// Returns the system device names of all active monitors (e.g., "\\.\DISPLAY1").
    /// </summary>
    public List<string> GetActiveMonitors()
    {
        var monitors = new List<string>();
        uint index = 0;

        while (true)
        {
            var device = new DISPLAY_DEVICE();
            device.cb = Marshal.SizeOf<DISPLAY_DEVICE>();

            if (!EnumDisplayDevices(null, index, ref device, 0))
                break;

            if ((device.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0)
            {
                monitors.Add(device.DeviceName);
            }

            index++;
        }

        return monitors;
    }

    /// <summary>
    /// Captures and returns the current gamma LUT for every active monitor.
    /// </summary>
    public Dictionary<string, ushort[]> GetAllRamps()
    {
        var ramps = new Dictionary<string, ushort[]>();

        foreach (string monitor in GetActiveMonitors())
        {
            IntPtr hdc = CreateDC("DISPLAY", monitor, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) continue;

            try
            {
                // 3 channels (R, G, B) x 256 entries = 768 ushort values
                ushort[] ramp = new ushort[256 * 3];
                if (GetDeviceGammaRamp(hdc, ramp))
                {
                    ramps[monitor] = ramp;
                }
            }
            finally
            {
                DeleteDC(hdc);
            }
        }

        return ramps;
    }

    /// <summary>
    /// Applies a gamma LUT to a single target monitor.
    /// </summary>
    public bool SetMonitorRamp(string monitorName, ushort[] ramp)
    {
        IntPtr hdc = CreateDC("DISPLAY", monitorName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;

        try
        {
            return SetDeviceGammaRamp(hdc, ramp);
        }
        finally
        {
            DeleteDC(hdc);
        }
    }

    /// <summary>
    /// Restores previously saved gamma LUTs across all monitors.
    /// </summary>
    public void RestoreAllRamps(Dictionary<string, ushort[]> savedRamps)
    {
        foreach (var (monitor, ramp) in savedRamps)
        {
            SetMonitorRamp(monitor, ramp);
        }
    }

    /// <summary>
    /// Builds a 256-entry RGB gamma ramp from Brightness (0-100), Contrast (0-100), and Gamma (0.5-2.5).
    /// </summary>
    public ushort[] BuildRamp(int brightnessPct, int contrastPct, double gammaVal)
    {
        double brightness = (brightnessPct - 50.0) / 100.0;
        double contrast = contrastPct / 50.0;
        double gamma = Math.Max(0.1, gammaVal);

        ushort[] ramp = new ushort[256 * 3];

        for (int i = 0; i < 256; i++)
        {
            double v = i / 255.0;
            v = (v - 0.5) * contrast + 0.5 + brightness;
            v = Math.Clamp(v, 0.0, 1.0);
            v = Math.Pow(v, 1.0 / gamma);

            ushort val = (ushort)(Math.Clamp(v, 0.0, 1.0) * 65535);

            ramp[i] = val;         // Red channel   (0..255)
            ramp[256 + i] = val;   // Green channel (256..511)
            ramp[512 + i] = val;   // Blue channel  (512..767)
        }

        return ramp;
    }
}
