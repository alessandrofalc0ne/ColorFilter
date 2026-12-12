namespace ColorFilter.Playground;

public sealed class DisplayService : IDisposable
{
    private readonly WindowsGammaController _gammaController;
    private readonly NvidiaDisplayController _nvidiaController;
    private readonly Dictionary<string, ushort[]> _originalRamps;
    private readonly Dictionary<string, NvidiaColorState> _originalNvidiaStates;

    public bool IsNvidiaAvailable => _nvidiaController.IsAvailable;
    public int NvidiaDisplayCount => _nvidiaController.DisplayCount;
    public bool IsGameProfileActive { get; private set; }
    public string? ActiveProfileName { get; private set; }
    public string? ActiveTargetMonitor { get; private set; }

    public DisplayService()
    {
        _gammaController = new WindowsGammaController();
        _nvidiaController = new NvidiaDisplayController();

        // Capture real desktop baseline from both Windows GDI and NVIDIA drivers
        _originalRamps = _gammaController.GetAllRamps();
        _originalNvidiaStates = _nvidiaController.CaptureCurrentStates();
    }

    /// <summary>
    /// Applies a game color profile to a single target monitor, or to all monitors when targetMonitor is null (e.g., manual preview).
    /// </summary>
    public void ApplyGameProfile(string profileName, ColorProfile profile, string? targetMonitor = null)
    {
        // If another monitor was previously altered, restore baseline first so no monitor stays stuck
        if (IsGameProfileActive &&
            !string.Equals(ActiveTargetMonitor, targetMonitor, StringComparison.OrdinalIgnoreCase))
        {
            RestoreOriginalHardwareState();
        }

        if (_nvidiaController.IsAvailable)
        {
            _nvidiaController.SetVibrancePercentage(profile.Vibrance, targetMonitor);
            _nvidiaController.SetHueAngle(profile.Hue, targetMonitor);
        }

        ushort[] ramp = _gammaController.BuildRamp(
            profile.Brightness,
            profile.Contrast,
            profile.Gamma);

        if (!string.IsNullOrWhiteSpace(targetMonitor))
        {
            _gammaController.SetMonitorRamp(targetMonitor, ramp);
        }
        else
        {
            foreach (string monitor in _gammaController.GetActiveMonitors())
            {
                _gammaController.SetMonitorRamp(monitor, ramp);
            }
        }

        IsGameProfileActive = true;
        ActiveProfileName = profileName;
        ActiveTargetMonitor = targetMonitor;
    }

    /// <summary>
    /// Restores the desktop baseline across all displays using the real hardware state captured at startup.
    /// </summary>
    public void ApplyNormalProfile(ColorProfile normalProfile)
    {
        if (_nvidiaController.IsAvailable)
        {
            if (_originalNvidiaStates.Count > 0)
            {
                _nvidiaController.RestoreStates(_originalNvidiaStates);
            }
            else
            {
                _nvidiaController.SetVibrancePercentage(normalProfile.Vibrance);
                _nvidiaController.SetHueAngle(normalProfile.Hue);
            }
        }

        bool isNeutralGamma = normalProfile.Brightness == 50
                              && normalProfile.Contrast == 50
                              && Math.Abs(normalProfile.Gamma - 1.0) < 0.01;

        if (isNeutralGamma && _originalRamps.Count > 0)
        {
            _gammaController.RestoreAllRamps(_originalRamps);
        }
        else
        {
            ushort[] ramp = _gammaController.BuildRamp(
                normalProfile.Brightness,
                normalProfile.Contrast,
                normalProfile.Gamma);

            foreach (string monitor in _gammaController.GetActiveMonitors())
            {
                _gammaController.SetMonitorRamp(monitor, ramp);
            }
        }

        IsGameProfileActive = false;
        ActiveProfileName = null;
        ActiveTargetMonitor = null;
    }

    private void RestoreOriginalHardwareState()
    {
        if (_nvidiaController.IsAvailable && _originalNvidiaStates.Count > 0)
        {
            _nvidiaController.RestoreStates(_originalNvidiaStates);
        }

        if (_originalRamps.Count > 0)
        {
            _gammaController.RestoreAllRamps(_originalRamps);
        }
    }

    public void Dispose()
    {
        _nvidiaController.Dispose();
    }
}