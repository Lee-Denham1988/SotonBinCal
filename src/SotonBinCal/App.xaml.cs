using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using SotonBinCal.Core;
using SotonBinCal.Services;

namespace SotonBinCal;

public partial class App : Application
{
    private MainWindow? _window;
    private TaskbarIcon? _tray;
    private DispatcherQueue _dispatcher = null!;

    public App()
    {
        // Keep WebView2's profile out of the program folder.
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SotonBinCal", "WebView2"));
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log.Write($"Unhandled: {e.Exception}");
            e.Handled = true;
        };
    }

    public static new App Current => (App)Application.Current;
    public AppServices Services { get; private set; } = null!;
    public bool IsExiting { get; private set; }
    public static string AssetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Services = new AppServices(_dispatcher);

        Services.Notifications.Invoked += e => _dispatcher.TryEnqueue(() => HandleNotification(e));
        Services.Notifications.Register();

        AppInstance.GetCurrent().Activated += (_, e) => _dispatcher.TryEnqueue(() => HandleActivation(e));

        CreateTray();
        _window = new MainWindow();

        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        var startInTray = Environment.GetCommandLineArgs().Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        if (activation.Kind == ExtendedActivationKind.AppNotification)
            HandleActivation(activation);
        else if (!startInTray)
            ShowWindow();

        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--test-toast", StringComparison.OrdinalIgnoreCase)))
        {
            var day = Schedule.Next(Services.Days, DateOnly.FromDateTime(DateTime.Now))
                      ?? new CollectionDay(DateOnly.FromDateTime(DateTime.Now).AddDays(1), (BinType[])[BinType.Household]);
            Log.Write($"Test toast shown: {Services.Notifications.Show(day, ReminderKind.Evening)}");
        }

        Services.Changed += (_, _) => UpdateTray();
        Services.Start();
        UpdateTray();
    }

    private void HandleActivation(AppActivationArguments e)
    {
        if (e.Kind == ExtendedActivationKind.AppNotification && e.Data is AppNotificationActivatedEventArgs n)
            HandleNotification(n);
        else
            ShowWindow(); // second launch of the exe → bring us to front
    }

    private void HandleNotification(AppNotificationActivatedEventArgs e)
    {
        var (action, date) = NotificationService.ParseArguments(e.Arguments);
        switch (action)
        {
            case "done" when date is { } d:
                Services.Acknowledge(d);
                break;
            case "snooze" when date is { } d:
                Services.Snooze(d, TimeSpan.FromHours(1));
                break;
            default:
                ShowWindow();
                break;
        }
    }

    public void ShowWindow()
    {
        _window ??= new MainWindow();
        _window.ShowAndActivate();
    }

    public void ExitApp()
    {
        IsExiting = true;
        Services.Stop();
        _tray?.Dispose();
        _window?.Close();
        Exit();
    }

    private void CreateTray()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem { Text = "Open", Command = new RelayCommand(ShowWindow) });
        menu.Items.Add(new MenuFlyoutItem { Text = "Refresh now", Command = new RelayCommand(() => _ = Services.RefreshAsync(force: true)) });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Exit", Command = new RelayCommand(ExitApp) });

        _tray = new TaskbarIcon
        {
            ToolTipText = "Soton Bin Calendar",
            Icon = new System.Drawing.Icon(AssetPath("AppIcon.ico")),
            ContextMenuMode = ContextMenuMode.SecondWindow,
            ContextFlyout = menu,
            LeftClickCommand = new RelayCommand(ShowWindow),
            NoLeftClickDelay = true,
        };
        _tray.ForceCreate(enablesEfficiencyMode: false);
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var next = Schedule.Next(Services.Days, today);
        // Tooltips are limited to 127 chars.
        var text = next is null
            ? "Soton Bin Calendar – no collections loaded"
            : $"Bins {next.RelativeLabel(today).ToLowerInvariant() switch { "today" => "today", "tomorrow" => "tomorrow", var s => "on " + next.RelativeLabel(today) }}: {next.BinsText}";
        _tray.ToolTipText = text.Length > 127 ? text[..127] : text;
    }
}
