using ColorFilter.Playground;

var configService = new ConfigService();
AppConfig config = configService.Load();

// Optional quick test profile using Windows Notepad
config.Profiles["Notepad Test"] = new ColorProfile
{
    ProcessName = "notepad.exe",
    Brightness = 50,
    Contrast = 50,
    Gamma = 1.40,
    Vibrance = 85,
    Hue = 0
};

using var displayService = new DisplayService();
using var watcher = new ForegroundWindowWatcher();
using var engine = new ColorEngineService(config, displayService, watcher);

watcher.ForegroundProcessChanged += exe =>
{
    Console.WriteLine($"[Focus Event] Active window executable: {exe ?? "Unknown"}");
};

engine.ProfileStateChanged += (isGame, profileName) =>
{
    if (isGame)
        Console.ForegroundColor = ConsoleColor.Green;
    else
        Console.ResetColor();

    Console.WriteLine(isGame
        ? $"[ColorEngine] GAME PROFILE ACTIVE -> {profileName}"
        : "[ColorEngine] NORMAL PROFILE RESTORED");
    Console.ResetColor();
};

engine.Start();

Console.WriteLine("Engine running at 0% CPU! Open Notepad (or a configured game) and Alt+Tab to test.");
Console.WriteLine("Press ENTER to stop and exit...");
Console.ReadLine();