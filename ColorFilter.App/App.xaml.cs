using ColorFilter.Playground;
using H.NotifyIcon;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ColorFilter.App.ViewModels;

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

        Color fillColor = isGameActive
            ? Color.FromRgb(16, 185, 129)
            : Color.FromRgb(156, 163, 175);

        var brush = new SolidColorBrush(fillColor);
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(17, 24, 39)), 2.5);
        brush.Freeze();
        pen.Freeze();

        // Render vector circle to a 32x32 bitmap
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawEllipse(brush, pen, new Point(size / 2.0, size / 2.0), 12, 12);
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