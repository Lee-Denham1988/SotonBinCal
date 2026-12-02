using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using SotonBinCal.Views;
using Windows.Graphics;

namespace SotonBinCal;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Instance = this;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        TitleBarIcon.Source = new BitmapImage(new Uri(App.AssetPath("AppIcon.png")));
        AppWindow.SetIcon(App.AssetPath("AppIcon.ico"));

        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(600 * scale), (int)(860 * scale)));
        if (AppWindow.Presenter is OverlappedPresenter p) p.IsMaximizable = false;
        CenterOnScreen();

        // Closing the window just hides it to the tray; "Exit" lives in the tray menu.
        AppWindow.Closing += (s, e) =>
        {
            if (App.Current.IsExiting) return;
            e.Cancel = true;
            s.Hide();
        };

        Nav.SelectedItem = HomeItem;
        if (!App.Current.Services.HasAddress)
            NavigateToSetup();
    }

    public static MainWindow? Instance { get; private set; }

    public void ShowAndActivate()
    {
        Instance = this;
        AppWindow.Show();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    public void NavigateToSetup(string? mode = null)
    {
        Nav.SelectedItem = null;
        ContentFrame.Navigate(typeof(SetupPage), mode, new DrillInNavigationTransitionInfo());
    }

    public void NavigateHome() => Nav.SelectedItem = HomeItem;

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var target = args.IsSettingsSelected ? typeof(SettingsPage)
            : args.SelectedItem is NavigationViewItem { Tag: "home" } ? typeof(HomePage)
            : null;
        if (target is not null && ContentFrame.CurrentSourcePageType != target)
            ContentFrame.Navigate(target, null, new EntranceNavigationTransitionInfo());
    }

    private void CenterOnScreen()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = AppWindow.Size;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2));
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
}
