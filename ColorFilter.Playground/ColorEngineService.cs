namespace ColorFilter.Playground;

public sealed class ColorEngineService : IDisposable
{
    private readonly AppConfig _config;
    private readonly DisplayService _displayService;
    private readonly ForegroundWindowWatcher _watcher;
    private readonly object _stateLock = new();

    private CancellationTokenSource? _reapplyCts;
    private bool _manualOverride;

    public bool IsGameProfileActive => _displayService.IsGameProfileActive;
    public string? ActiveProfileName => _displayService.ActiveProfileName;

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
                _displayService.ApplyGameProfile(profileName, profile);
            }
        }
    }
    public event Action<bool, string?>? ProfileStateChanged;

    public ColorEngineService(
        AppConfig config,
        DisplayService displayService,
        ForegroundWindowWatcher watcher)
    {
        _config = config;
        _displayService = displayService;
        _watcher = watcher;

        _watcher.ForegroundProcessChanged += OnForegroundProcessChanged;
    }

    public void Start()
    {
        _watcher.Start();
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
                _displayService.ApplyGameProfile(profileName, profile);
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

    private void OnForegroundProcessChanged(string? exeName)
    {
        bool shouldNotify = false;
        bool notifyIsGame = false;
        string? notifyProfileName = null;

        lock (_stateLock)
        {
            if (!_config.AutoSwitch || _manualOverride)
                return;

            var matchedEntry = FindMatchingProfile(exeName);

            if (matchedEntry is { } match)
            {
                if (_displayService.IsGameProfileActive && _displayService.ActiveProfileName == match.Name)
                    return;

                _displayService.ApplyGameProfile(match.Name, match.Profile);
                ScheduleDelayedReapply(match.Name, match.Profile);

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

        // Prioritize the currently selected profile if multiple entries share the same .exe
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

    private void ScheduleDelayedReapply(string profileName, ColorProfile profile)
    {
        CancelPendingReapply();

        var cts = new CancellationTokenSource();
        _reapplyCts = cts;

        // Re-applies gamma/vibrance after 5 seconds because DirectX/Vulkan games often reset LUTs on focus
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);

                lock (_stateLock)
                {
                    if (!cts.Token.IsCancellationRequested &&
                        _displayService.IsGameProfileActive &&
                        _displayService.ActiveProfileName == profileName)
                    {
                        _displayService.ApplyGameProfile(profileName, profile);
                    }
                }
            }
            catch (TaskCanceledException)
            {
                // Expected when the user Alt+Tabs away before 5 seconds elapse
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
        _watcher.ForegroundProcessChanged -= OnForegroundProcessChanged;
        CancelPendingReapply();
        _displayService.ApplyNormalProfile(_config.NormalProfile);
    }
}