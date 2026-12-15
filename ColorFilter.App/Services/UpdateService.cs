using Velopack;
using Velopack.Sources;

namespace ColorFilter.App.Services;

public class UpdateService
{
    private const string RepoUrl = "https://github.com/alessandrofalc0ne/ColorFilter";

    private readonly UpdateManager _manager;

    public UpdateService()
    {
        // For public GitHub repositories, accessToken stays null (60 unauthenticated requests/hour per IP)
        _manager = new UpdateManager(new GithubSource(RepoUrl, accessToken: null, prerelease: false));
    }

    public bool IsInstalled => _manager.IsInstalled;

    /// <summary>
    /// Checks GitHub Releases and downloads any available update in the background.
    /// Returns UpdateInfo if ready to apply, or null if up-to-date or running in Visual Studio debug.
    /// </summary>
    public async Task<UpdateInfo?> CheckAndDownloadAsync()
    {
        if (!_manager.IsInstalled)
            return null;

        try
        {
            UpdateInfo? newVersion = await _manager.CheckForUpdatesAsync();
            if (newVersion == null)
                return null;

            await _manager.DownloadUpdatesAsync(newVersion);
            return newVersion;
        }
        catch
        {
            // Ignore offline or transient GitHub API errors silently
            return null;
        }
    }

    /// <summary>
    /// Restores display colors via callback, then restarts the app into the newly downloaded version.
    /// </summary>
    public void ApplyAndRestart(UpdateInfo updateInfo, Action beforeRestart)
    {
        beforeRestart();
        _manager.ApplyUpdatesAndRestart(updateInfo);
    }
}