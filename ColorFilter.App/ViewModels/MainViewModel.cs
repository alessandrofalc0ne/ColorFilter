using ColorFilter.Playground;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Diagnostics.Contracts;
using System.Windows;
using ColorFilter.App.Services;

namespace ColorFilter.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly AppConfig _config;
    private readonly ConfigService _configService;
    private readonly DisplayService _displayService;
    private readonly ColorEngineService _engine;

    // Prevents saving or re-applying while sliders are being populated from disk
    private bool _isLoadingProfile;

    public ObservableCollection<string> ProfileNames { get; } = new();

    [ObservableProperty]
    private string _selectedProfileName = string.Empty;

    [ObservableProperty]
    private string _processName = string.Empty;

    [ObservableProperty]
    private int _brightness = 50;

    [ObservableProperty]
    private int _contrast = 50;

    [ObservableProperty]
    private double _gamma = 1.00;

    [ObservableProperty]
    private int _vibrance = 50;

    [ObservableProperty]
    private int _hue = 0;

    [ObservableProperty]
    private bool _autoSwitch;

    [ObservableProperty]
    private bool _minimizeToTray;
    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _isGameActive;

    [ObservableProperty]
    private string _statusText = "NORMAL PROFILE ACTIVE";

    [ObservableProperty]
    private string _subStatusText = string.Empty;

    [ObservableProperty]
    private string _previewButtonText = "Test Selected Profile";
    private readonly StartupService _startupService = new();

    public MainViewModel(
        AppConfig config,
        ConfigService configService,
        DisplayService displayService,
        ColorEngineService engine)
    {
        _config = config;
        _configService = configService;
        _displayService = displayService;
        _engine = engine;

        foreach (string name in _config.Profiles.Keys)
        {
            ProfileNames.Add(name);
        }

        _isLoadingProfile = true;
        AutoSwitch = _config.AutoSwitch;
        MinimizeToTray = _config.MinimizeToTray;
        StartWithWindows = _startupService.IsEnabled();
        SelectedProfileName = _config.Profiles.ContainsKey(_config.SelectedProfile)
            ? _config.SelectedProfile
            : ProfileNames.FirstOrDefault() ?? string.Empty;
        _isLoadingProfile = false;

        LoadSelectedProfileValues();
        UpdateSubStatus();
        UpdateActiveState(_engine.IsGameProfileActive, _engine.ActiveProfileName);

        _engine.ProfileStateChanged += OnEngineProfileStateChanged;
    }

    private ColorProfile? CurrentProfile =>
        !string.IsNullOrEmpty(SelectedProfileName) && _config.Profiles.TryGetValue(SelectedProfileName, out var profile)
            ? profile
            : null;

    private void LoadSelectedProfileValues()
    {
        var profile = CurrentProfile;
        if (profile == null) return;

        _isLoadingProfile = true;
        ProcessName = profile.ProcessName;
        Brightness = profile.Brightness;
        Contrast = profile.Contrast;
        Gamma = profile.Gamma;
        Vibrance = profile.Vibrance;
        Hue = profile.Hue;
        _isLoadingProfile = false;
    }

    private void UpdateSubStatus()
    {
        string nvInfo = _displayService.IsNvidiaAvailable
            ? $"NVAPI connected ({_displayService.NvidiaDisplayCount} displays)"
            : "NVAPI not detected (Windows Gamma only)";

        SubStatusText = $"{nvInfo}  •  Monitoring {_config.Profiles.Count} games";
    }

    private void OnEngineProfileStateChanged(bool isGameActive, string? profileName)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            UpdateActiveState(isGameActive, profileName);

            // Auto-select the detected game in the UI for convenience
            if (isGameActive && !string.IsNullOrEmpty(profileName) &&
                ProfileNames.Contains(profileName) &&
                SelectedProfileName != profileName)
            {
                SelectedProfileName = profileName;
            }
        });
    }

    private void UpdateActiveState(bool isGameActive, string? profileName)
    {
        IsGameActive = isGameActive;
        StatusText = isGameActive && !string.IsNullOrEmpty(profileName)
            ? $"ACTIVE: {profileName.ToUpperInvariant()}"
            : "NORMAL PROFILE ACTIVE";

        PreviewButtonText = isGameActive
            ? "Restore Normal Colors"
            : "Test Selected Profile";
    }

    // --- Auto-generated property change hooks (CommunityToolkit.Mvvm) ---

    partial void OnSelectedProfileNameChanged(string value)
    {
        if (string.IsNullOrEmpty(value) || !_config.Profiles.ContainsKey(value))
            return;

        _config.SelectedProfile = value;
        if (!_isLoadingProfile)
        {
            _configService.Save(_config);
        }

        LoadSelectedProfileValues();
    }

    partial void OnProcessNameChanged(string value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.ProcessName = value.Trim();
        _configService.Save(_config);
    }

    partial void OnBrightnessChanged(int value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.Brightness = value;
        SaveAndLiveRefresh();
    }

    partial void OnContrastChanged(int value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.Contrast = value;
        SaveAndLiveRefresh();
    }

    partial void OnGammaChanged(double value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.Gamma = Math.Round(value, 2);
        SaveAndLiveRefresh();
    }

    partial void OnVibranceChanged(int value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.Vibrance = value;
        SaveAndLiveRefresh();
    }

    partial void OnHueChanged(int value)
    {
        if (_isLoadingProfile || CurrentProfile == null) return;

        CurrentProfile.Hue = value;
        SaveAndLiveRefresh();
    }

    partial void OnAutoSwitchChanged(bool value)
    {
        if (_isLoadingProfile) return;

        _config.AutoSwitch = value;
        _configService.Save(_config);
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (_isLoadingProfile) return;

        _config.MinimizeToTray = value;
        _configService.Save(_config);
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isLoadingProfile) return;
        _startupService.SetEnabled(value);
    }

    private void SaveAndLiveRefresh()
    {
        _configService.Save(_config);
        _engine.RefreshIfActive(SelectedProfileName);
    }

    // --- UI Commands ---

    [RelayCommand]
    private void TogglePreview()
    {
        if (IsGameActive)
        {
            _engine.RestoreNormal();
        }
        else if (!string.IsNullOrEmpty(SelectedProfileName))
        {
            _engine.EnableManualPreview(SelectedProfileName);
        }
    }

    [RelayCommand]
    private void ResetProfileValues()
    {
        var profile = CurrentProfile;
        if (profile == null) return;

        _isLoadingProfile = true;
        Brightness = profile.Brightness = 50;
        Contrast = profile.Contrast = 50;
        Gamma = profile.Gamma = 1.00;
        Vibrance = profile.Vibrance = 50;
        Hue = profile.Hue = 0;
        _isLoadingProfile = false;

        SaveAndLiveRefresh();
    }

    public bool CanDeleteSelectedProfile => ProfileNames.Count > 1;

    public void AddProfile(string name)
    {
        string trimmed = name.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;

        if (!_config.Profiles.ContainsKey(trimmed))
        {
            _config.Profiles[trimmed] = new ColorProfile
            {
                ProcessName = string.Empty,
                Brightness = 50,
                Contrast = 50,
                Gamma = 1.25,
                Vibrance = 75,
                Hue = 0
            };
            ProfileNames.Add(trimmed);
            DeleteSelectedProfileCommand.NotifyCanExecuteChanged();
        }

        SelectedProfileName = trimmed;
        _configService.Save(_config);
        UpdateSubStatus();
    }

    public void SetTargetExecutable(string exeName)
    {
        string cleaned = exeName.Trim();
        if (!string.IsNullOrEmpty(cleaned) && !cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            cleaned += ".exe";
        }

        ProcessName = cleaned;
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedProfile))]
    private void DeleteSelectedProfile()
    {
        if (ProfileNames.Count <= 1 || string.IsNullOrEmpty(SelectedProfileName))
            return;

        string toDelete = SelectedProfileName;
        bool wasActive = IsGameActive &&
                         string.Equals(_engine.ActiveProfileName, toDelete, StringComparison.OrdinalIgnoreCase);

        _config.Profiles.Remove(toDelete);
        ProfileNames.Remove(toDelete);

        string nextProfile = ProfileNames[0];
        SelectedProfileName = nextProfile;
        _configService.Save(_config);

        UpdateSubStatus();
        DeleteSelectedProfileCommand.NotifyCanExecuteChanged();

        if (wasActive)
        {
            _engine.RestoreNormal();
        }
    }
}