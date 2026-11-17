using ColorFilter.Playground;

var gammaController = new WindowsGammaController();
using var nvidiaController = new NvidiaDisplayController();

// 1. Inspect hardware and backup initial gamma state
var monitors = gammaController.GetActiveMonitors();
var originalRamps = gammaController.GetAllRamps();

Console.WriteLine($"Active Windows monitors: {string.Join(", ", monitors)}");
Console.WriteLine($"NVAPI available: {nvidiaController.IsAvailable} (Displays: {nvidiaController.DisplayCount})");

Console.WriteLine("\nPress ENTER to apply Tarkov profile (Gamma: 1.40, Vibrance: 80%)...");
Console.ReadLine();

// 2. Apply game profile
ushort[] tarkovRamp = gammaController.BuildRamp(brightnessPct: 50, contrastPct: 50, gammaVal: 1.40);
foreach (string monitor in monitors)
{
    gammaController.SetMonitorRamp(monitor, tarkovRamp);
}
nvidiaController.SetVibrancePercentage(80);
nvidiaController.SetHueAngle(0);

Console.WriteLine("Profile applied! Press ENTER to restore default colors...");
Console.ReadLine();

// 3. Restore defaults
gammaController.RestoreAllRamps(originalRamps);
nvidiaController.SetVibrancePercentage(50);
nvidiaController.SetHueAngle(0);

Console.WriteLine("Default colors restored. Press ENTER to exit.");
Console.ReadLine();