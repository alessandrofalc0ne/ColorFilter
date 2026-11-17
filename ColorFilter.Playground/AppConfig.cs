namespace ColorFilter.Playground;

/// <summary>
/// Represents color settings for either the desktop baseline or a specific game.
/// </summary>
public class ColorProfile
{
    public string ProcessName { get; set; } = string.Empty;
    public int Brightness { get; set; } = 50;
    public int Contrast { get; set; } = 50;
    public double Gamma { get; set; } = 1.00;
    public int Vibrance { get; set; } = 50;
    public int Hue { get; set; } = 0;
}

/// <summary>
/// Root application configuration serialized to JSON.
/// </summary>
public class AppConfig
{
    public bool AutoSwitch { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public string SelectedProfile { get; set; } = "Escape From Tarkov";

    public ColorProfile NormalProfile { get; set; } = new();

    public Dictionary<string, ColorProfile> Profiles { get; set; } = new()
    {
        ["Escape From Tarkov"] = new ColorProfile
        {
            ProcessName = "EscapeFromTarkov.exe",
            Brightness = 50,
            Contrast = 50,
            Gamma = 1.40,
            Vibrance = 80,
            Hue = 0
        },
        ["Counter-Strike 2"] = new ColorProfile
        {
            ProcessName = "cs2.exe",
            Brightness = 50,
            Contrast = 55,
            Gamma = 1.15,
            Vibrance = 85,
            Hue = 0
        }
    };
}