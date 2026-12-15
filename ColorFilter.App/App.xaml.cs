using ColorFilter.App.ViewModels;
using ColorFilter.Playground;
using H.NotifyIcon;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Velopack;

namespace ColorFilter.App;

public partial class App : Application
{
    private const string MutexName = "Global\\ColorFilter_SingleInstance_Mutex";
    private const string ShowEventName = "Global\\ColorFilter_ShowWindow_Event";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private CancellationTokenSource? _ipcCts;

    private ConfigService _configService = null!;
    private AppConfig _config = null!;
    private DisplayService _displayService = null!;
    private ForegroundWindowWatcher _watcher = null!;
    private ColorEngineService _engine = null!;

    private TaskbarIcon? _trayIcon;
    private byte[]? _normalIconBytes;
    private byte[]? _activeIconBytes;
    private MainWindow? _mainWindow;
    private MainViewModel? _mainViewModel;
    private bool _isCleanedUp;

    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => new Services.StartupService().SetEnabled(false))
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        var updateService = new Services.UpdateService();
        var pendingUpdate = await updateService.CheckAndDownloadAsync();

        if (pendingUpdate != null && _trayIcon?.ContextMenu != null)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                var updateItem = new MenuItem
                {
                    Header = $"Update to v{pendingUpdate.TargetFullRelease.Version} (Restart)",
                    FontWeight = FontWeights.Bold
                };
                updateItem.Click += (_, _) =>
                    updateService.ApplyAndRestart(pendingUpdate, CleanupAndRestoreDisplay);

                _trayIcon.ContextMenu.Items.Insert(0, updateItem);
                _trayIcon.ContextMenu.Items.Insert(1, new Separator());
            });
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 1. Single-Instance Guard: if already running, signal the existing instance and exit
        _instanceMutex = new Mutex(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            SignalExistingInstance();
            Shutdown();
            return;
        }

        StartShowWindowListener();

        // 2. Safety hooks for OS shutdown/restart and unexpected crashes
        SystemEvents.SessionEnding += OnSessionEnding;
        DispatcherUnhandledException += OnUnhandledException;

        // 3. Initialize core services
        _configService = new ConfigService();
        _config = _configService.Load();
        _displayService = new DisplayService();
        _watcher = new ForegroundWindowWatcher();
        _engine = new ColorEngineService(_config, _displayService, _watcher);

        _engine.ProfileStateChanged += OnProfileStateChanged;

        // 4. Create System Tray icon and start the 0%-CPU window watcher
        InitializeTrayIcon();
        _engine.Start();

        // Open the configuration window on launch unless started with --minimized
        if (!e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
        {
            ShowMainWindow();
        }

        _ = CheckForUpdatesInBackgroundAsync();
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using var existingEvent = EventWaitHandle.OpenExisting(ShowEventName);
            existingEvent.Set();
        }
        catch
        {
            // Ignore if the primary instance is still initializing
        }
    }

    private void StartShowWindowListener()
    {
        _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _ipcCts = new CancellationTokenSource();
        var token = _ipcCts.Token;

        Task.Run(() =>
        {
            while (!token.IsCancellationRequested)
            {
                if (_showWindowEvent.WaitOne(TimeSpan.FromMilliseconds(500)))
                {
                    Dispatcher.Invoke(ShowMainWindow);
                }
            }
        }, token);
    }

    private void InitializeTrayIcon()
    {
        var contextMenu = new ContextMenu();

        var openItem = new MenuItem { Header = "Open ColorFilter", FontWeight = FontWeights.Bold };
        openItem.Click += (_, _) => ShowMainWindow();

        var normalItem = new MenuItem { Header = "Restore Normal Colors" };
        normalItem.Click += (_, _) => _engine.RestoreNormal();

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => ExitApplication();

        contextMenu.Items.Add(openItem);
        contextMenu.Items.Add(normalItem);
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(exitItem);

        // Pre-generate and cache raw ICO bytes once at startup
        _normalIconBytes = CreateStatusIconBytes(isGameActive: false);
        _activeIconBytes = CreateStatusIconBytes(isGameActive: true);

        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "ColorFilter - Normal",
            Icon = CreateIconFromBytes(_normalIconBytes),
            ContextMenu = contextMenu
        };

        _trayIcon.TrayMouseDoubleClick += (_, _) => ShowMainWindow();
        _trayIcon.ForceCreate(enablesEfficiencyMode: false);
    }

    private void OnProfileStateChanged(bool isGameActive, string? profileName)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_trayIcon == null) return;

            // Pass a fresh Icon instance because TaskbarIcon disposes the previous one automatically
            byte[]? iconBytes = isGameActive ? _activeIconBytes : _normalIconBytes;
            if (iconBytes != null)
            {
                _trayIcon.Icon = CreateIconFromBytes(iconBytes);
            }

            _trayIcon.ToolTipText = isGameActive
                ? $"ColorFilter - Active: {profileName}"
                : "ColorFilter - Normal";
        });
    }

    private static System.Drawing.Icon CreateIconFromBytes(byte[] icoBytes)
    {
        using var stream = new MemoryStream(icoBytes);
        return new System.Drawing.Icon(stream);
    }

    private static byte[] CreateStatusIconBytes(bool isGameActive)
    {
        const int size = 32;

        // Load Assets/app.ico embedded as a WPF Resource
        var iconUri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
        var resourceInfo = Application.GetResourceStream(iconUri);

        BitmapSource? baseIcon = null;
        if (resourceInfo != null)
        {
            using Stream iconStream = resourceInfo.Stream;
            var decoder = new IconBitmapDecoder(
                iconStream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            // Select the frame closest to 32x32 for crisp tray rendering
            baseIcon = decoder.Frames
                .OrderBy(frame => Math.Abs(frame.PixelWidth - size))
                .FirstOrDefault();
        }

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            if (baseIcon != null)
            {
                dc.DrawImage(baseIcon, new Rect(0, 0, size, size));

                // Draw a small emerald status badge in the bottom-right corner when a game profile is active
                if (isGameActive)
                {
                    var badgeBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                    var badgePen = new Pen(new SolidColorBrush(Color.FromRgb(17, 24, 39)), 2.0);
                    badgeBrush.Freeze();
                    badgePen.Freeze();

                    dc.DrawEllipse(badgeBrush, badgePen, new Point(size - 7, size - 7), 6, 6);
                }
            }
            else
            {
                // Fallback circle if Assets/app.ico is missing from Resources
                Color fillColor = isGameActive
                    ? Color.FromRgb(16, 185, 129)
                    : Color.FromRgb(156, 163, 175);

                var brush = new SolidColorBrush(fillColor);
                var pen = new Pen(new SolidColorBrush(Color.FromRgb(17, 24, 39)), 2.5);
                brush.Freeze();
                pen.Freeze();

                dc.DrawEllipse(brush, pen, new Point(size / 2.0, size / 2.0), 12, 12);
            }
        }

        var renderBitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        renderBitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(renderBitmap));

        using var pngStream = new MemoryStream();
        encoder.Save(pngStream);
        byte[] pngBytes = pngStream.ToArray();

        // Wrap the PNG bytes in a standard 22-byte Windows ICO header
        using var icoStream = new MemoryStream();
        using (var writer = new BinaryWriter(icoStream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((short)0);        // Reserved
            writer.Write((short)1);        // Type: 1 = ICO
            writer.Write((short)1);        // Image count: 1
            writer.Write((byte)size);      // Width
            writer.Write((byte)size);      // Height
            writer.Write((byte)0);         // Color palette
            writer.Write((byte)0);         // Reserved
            writer.Write((short)1);        // Color planes
            writer.Write((short)32);       // Bits per pixel
            writer.Write(pngBytes.Length); // Payload size
            writer.Write(22);              // Offset to PNG data (6 + 16 bytes)
            writer.Write(pngBytes);
        }

        return icoStream.ToArray();
    }

    public void ShowMainWindow()
    {
        if (_mainWindow == null)
        {
            _mainViewModel ??= new MainViewModel(_config, _configService, _displayService, _engine);
            _mainWindow = new MainWindow(_mainViewModel);
            _mainWindow.Closing += (_, args) =>
            {
                if (_config.MinimizeToTray)
                {
                    args.Cancel = true;
                    _mainWindow.Hide();
                }
                else
                {
                    ExitApplication();
                }
            };
        }

        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        CleanupAndRestoreDisplay();
    }

    private void OnUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        CleanupAndRestoreDisplay();
    }

    public void ExitApplication()
    {
        CleanupAndRestoreDisplay();
        Shutdown();
    }

    private void CleanupAndRestoreDisplay()
    {
        if (_isCleanedUp) return;
        _isCleanedUp = true;

        SystemEvents.SessionEnding -= OnSessionEnding;

        _ipcCts?.Cancel();
        _engine?.Dispose();
        _watcher?.Dispose();
        _displayService?.Dispose();

        _trayIcon?.Dispose();
        _trayIcon = null;

        _showWindowEvent?.Dispose();

        try
        {
            _instanceMutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Safe to ignore if cleanup is invoked from a non-owner thread
        }
        _instanceMutex?.Dispose();
    }
}