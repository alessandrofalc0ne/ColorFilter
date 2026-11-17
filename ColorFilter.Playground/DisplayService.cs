namespace ColorFilter.Playground;

public sealed class DisplayService : IDisposable
{
    private readonly WindowsGammaController _gammaController;
    private readonly NvidiaDisplayController _nvidiaController;
    private readonly Dictionary<string, ushort[]> _originalRamps;

    public bool IsNvidiaAvailable => _nvidiaController.IsAvailable;
    public int NvidiaDisplayCount => _nvidiaController.DisplayCount;
    public bool IsGameProfileActive { get; private set; }
    public string? ActiveProfileName { get; private set; }

    public DisplayService()
    {
        _gammaController = new WindowsGammaController();
        _nvidiaController = new NvidiaDisplayController();
        _originalRamps = _gammaController.GetAllRamps();
    }

    /// <summary>
    /// Applies a game color profile across all active displays.
    /// </summary>
    public void ApplyGameProfile(string profileName, ColorProfile profile)
    {
        ApplyColorValues(profile, isNormalBaseline: false);
        IsGameProfileActive = true;
        ActiveProfileName = profileName;
    }

    /// <summary>
    /// Restores the desktop baseline profile.
    /// </summary>
    public void ApplyNormalProfile(ColorProfile normalProfile)
    {
        ApplyColorValues(normalProfile, isNormalBaseline: true);
        IsGameProfileActive = false;
        ActiveProfileName = null;
    }

    private void ApplyColorValues(ColorProfile profile, bool isNormalBaseline)
    {
        if (_nvidiaController.IsAvailable)
        {
            _nvidiaController.SetVibrancePercentage(profile.Vibrance);
            _nvidiaController.SetHueAngle(profile.Hue);
        }

        bool isNeutralGamma = profile.Brightness == 50
                              && profile.Contrast == 50
                              && Math.Abs(profile.Gamma - 1.0) < 0.01;

        if (isNormalBaseline && isNeutralGamma)
        {
            _gammaController.RestoreAllRamps(_originalRamps);
        }
        else
        {
            ushort[] ramp = _gammaController.BuildRamp(
                profile.Brightness,
                profile.Contrast,
                profile.Gamma);

            foreach (string monitor in _gammaController.GetActiveMonitors())
            {
                _gammaController.SetMonitorRamp(monitor, ramp);
            }
        }
    }

    public void Dispose()
    {
        _nvidiaController.Dispose();
    }
}