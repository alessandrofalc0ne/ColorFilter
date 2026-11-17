using System.Text.Json;

namespace ColorFilter.Playground;

public class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string ConfigFilePath { get; }

    public ConfigService()
    {
        // Resolves to C:\Users\<User>\AppData\Roaming\ColorFilter\config.json
        string appDataDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string appFolder = Path.Combine(appDataDir, "ColorFilter");
        Directory.CreateDirectory(appFolder);

        ConfigFilePath = Path.Combine(appFolder, "config.json");
    }

    /// <summary>
    /// Loads the configuration from disk, or creates a default one if missing/corrupted.
    /// </summary>
    public AppConfig Load()
    {
        if (!File.Exists(ConfigFilePath))
        {
            var defaultConfig = new AppConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        try
        {
            string json = File.ReadAllText(ConfigFilePath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);

            if (config == null || config.Profiles.Count == 0)
                return new AppConfig();

            if (!config.Profiles.ContainsKey(config.SelectedProfile))
                config.SelectedProfile = config.Profiles.Keys.First();

            return config;
        }
        catch
        {
            return new AppConfig();
        }
    }

    /// <summary>
    /// Atomically writes the configuration to disk to prevent corruption on crash.
    /// </summary>
    public void Save(AppConfig config)
    {
        string tempPath = ConfigFilePath + ".tmp";
        string json = JsonSerializer.Serialize(config, JsonOptions);

        File.WriteAllText(tempPath, json);
        File.Move(tempPath, ConfigFilePath, overwrite: true);
    }
}