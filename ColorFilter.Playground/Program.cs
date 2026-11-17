using ColorFilter.Playground;

var configService = new ConfigService();
AppConfig config = configService.Load();

Console.WriteLine($"Config loaded from: {configService.ConfigFilePath}");
Console.WriteLine($"Configured profiles: {string.Join(", ", config.Profiles.Keys)}");

using var displayService = new DisplayService();
Console.WriteLine($"NVAPI status: {displayService.IsNvidiaAvailable} (Displays: {displayService.NvidiaDisplayCount})");

Console.WriteLine("\nPress ENTER to apply CS2 profile...");
Console.ReadLine();

if (config.Profiles.TryGetValue("Counter-Strike 2", out var cs2Profile))
{
    displayService.ApplyGameProfile("Counter-Strike 2", cs2Profile);
    Console.WriteLine($"Active profile: {displayService.ActiveProfileName}");
}

Console.WriteLine("Press ENTER to restore Normal profile...");
Console.ReadLine();

displayService.ApplyNormalProfile(config.NormalProfile);
Console.WriteLine("Normal profile restored. Press ENTER to exit.");
Console.ReadLine();