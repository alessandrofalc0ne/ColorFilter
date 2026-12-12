namespace ColorFilter.Playground;

public sealed class ColorEngineService : IDisposable
{
    private readonly AppConfig _config;
    private readonly DisplayService _displayService;
    private readonly ForegroundWindowWatcher _watcher;
    private readonly object _stateLock = new();

    private CancellationTokenSource? _reapplyCts;
    private bool _manualOverride;

    /// <summary>
    /// Raised whenever the active color profile changes (e.g., to update UI or Tray icon).
    /// </summary>
    public event Action<bool, string?>? ProfileStateChanged;

    public bool IsGameProfileActive => _displayService.IsGameProfileActive;
    public string? ActiveProfileName => _displayService.ActiveProfileName;

    public ColorEngineService(
        AppConfig config,
        DisplayService displayService,
        ForegroundWindowWatcher watcher)
    {
        _config = config;
        _displayService = displayService;
        _watcher = watcher;

        _watcher.ForegroundWindowChanged += OnForegroundWindowChanged;
    }

    public void Start()
    {
        _watcher.Start();
    }

    /// <summary>
    /// Re-applies the profile immediately if it is currently active (used for live slider adjustments).
    /// </summary>
    public void RefreshIfActive(string profileName)
    {
        lock (_stateLock)
        {
            if (_displayService.IsGameProfileActive &&
                string.Equals(_displayService.ActiveProfileName, profileName, StringComparison.OrdinalIgnoreCase) &&
                _config.Profiles.TryGetValue(profileName, out var profile))
            {
                _displayService.ApplyGameProfile(profileName, profile, _displayService.ActiveTargetMonitor);
            }
        }
    }

    public void EnableManualPreview(string profileName)
    {
        bool applied = false;

        lock (_stateLock)
        {
            if (_config.Profiles.TryGetValue(profileName, out var profile))
            {
                CancelPendingReapply();
                _manualOverride = true;
                // Manual preview applies across all displays so the user sees it immediately
                _displayService.ApplyGameProfile(profileName, profile, targetMonitor: null);
                applied = true;
            }
        }

        if (applied)
        {
            ProfileStateChanged?.Invoke(true, profileName);
        }
    }

    public void RestoreNormal()
    {
        lock (_stateLock)
        {
            CancelPendingReapply();
            _manualOverride = false;
            _displayService.ApplyNormalProfile(_config.NormalProfile);
        }

        ProfileStateChanged?.Invoke(false, null);
    }

    private void OnForegroundWindowChanged(ForegroundWindowInfo windowInfo)
    {
        bool shouldNotify = false;
        bool notifyIsGame = false;
        string? notifyProfileName = null;

        lock (_stateLock)
        {
            if (!_config.AutoSwitch || _manualOverride)
                return;

            var matchedEntry = FindMatchingProfile(windowInfo.ExecutableName);

            if (matchedEntry is { } match)
            {
                bool sameProfile = _displayService.IsGameProfileActive &&
                                   _displayService.ActiveProfileName == match.Name;
                bool sameMonitor = string.Equals(
                    _displayService.ActiveTargetMonitor,
                    windowInfo.MonitorName,
                    StringComparison.OrdinalIgnoreCase);

                if (sameProfile && sameMonitor)
                    return;

                _displayService.ApplyGameProfile(match.Name, match.Profile, windowInfo.MonitorName);
                ScheduleDelayedReapply(match.Name, match.Profile, windowInfo.MonitorName);

                shouldNotify = true;
                notifyIsGame = true;
                notifyProfileName = match.Name;
            }
            else if (_displayService.IsGameProfileActive)
            {
                CancelPendingReapply();
                _displayService.ApplyNormalProfile(_config.NormalProfile);

                shouldNotify = true;
                notifyIsGame = false;
                notifyProfileName = null;
            }
        }

        if (shouldNotify)
        {
            ProfileStateChanged?.Invoke(notifyIsGame, notifyProfileName);
        }
    }

    private (string Name, ColorProfile Profile)? FindMatchingProfile(string? exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName))
            return null;

        if (_config.Profiles.TryGetValue(_config.SelectedProfile, out var selected) &&
            string.Equals(selected.ProcessName.Trim(), exeName, StringComparison.OrdinalIgnoreCase))
        {
            return (_config.SelectedProfile, selected);
        }

        foreach (var (name, profile) in _config.Profiles)
        {
            if (string.Equals(profile.ProcessName.Trim(), exeName, StringComparison.OrdinalIgnoreCase))
            {
                return (name, profile);
            }
        }

        return null;
    }

    private void ScheduleDelayedReapply(string profileName, ColorProfile profile, string? targetMonitor)
    {
        CancelPendingReapply();

        var cts = new CancellationTokenSource();
        _reapplyCts = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);

                lock (_stateLock)
                {
                    if (!cts.Token.IsCancellationRequested &&
                        _displayService.IsGameProfileActive &&
                        _displayService.ActiveProfileName == profileName &&
                        string.Equals(_displayService.ActiveTargetMonitor, targetMonitor, StringComparison.OrdinalIgnoreCase))
                    {
                        _displayService.ApplyGameProfile(profileName, profile, targetMonitor);
                    }
                }
            }
            catch (TaskCanceledException)
            {
                // Expected when focus leaves the game before 5 seconds elapse
            }
        }, cts.Token);
    }

    private void CancelPendingReapply()
    {
        _reapplyCts?.Cancel();
        _reapplyCts?.Dispose();
        _reapplyCts = null;
    }

    public void Dispose()
    {
        _watcher.ForegroundWindowChanged -= OnForegroundWindowChanged;
        CancelPendingReapply();
        _displayService.ApplyNormalProfile(_config.NormalProfile);
    }
}