using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Web.WebView2.Core;
using SotonBinCal.Core;
using SotonBinCal.Services;

namespace SotonBinCal.Views;

/// <summary>
/// Hosts the council's own bin-collection page in WebView2. The user searches as normal; we:
///  • read the chosen address text via a tiny injected script (select#ddlAddress change),
///  • detect the UPRN when the page navigates to /whereilive/waste-calendar?UPRN=…,
///  • fetch the ICS over HTTP, or — if the site insists on a browser — capture the file when the
///    user clicks the page's own "Download" button.
/// </summary>
public sealed partial class SetupPage : Page
{
    private const string SearchUrl = "https://www.southampton.gov.uk/bins-recycling/bins/collections/";

    private const string CaptureScript = """
        (() => {
          const send = (o) => { try { window.chrome.webview.postMessage(JSON.stringify(o)); } catch {} };
          document.addEventListener('change', (e) => {
            const t = e.target;
            if (t && t.id === 'ddlAddress' && t.selectedIndex >= 0) {
              const o = t.options[t.selectedIndex];
              const pc = document.querySelector('input[name="SearchString"]');
              send({ type: 'address', uprn: (o.value || '').split(',')[0], text: o.text, postcode: pc ? pc.value : '' });
            }
          }, true);
        })();
        """;

    [GeneratedRegex(@"/whereilive/waste-calendar\?UPRN=(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex CalendarUrlRegex();

    private AppServices Services => App.Current.Services;
    private bool _refreshMode;
    private string? _uprn;
    private string? _label;
    private string? _postcode;
    private bool _imported;

    public SetupPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _refreshMode = e.Parameter as string == "refresh" && Services.HasAddress;
        if (_refreshMode)
        {
            Heading.Text = "Refresh your calendar";
            Instructions.Text = "The council site wanted a browser check. Click \"Download\" on the page below and the calendar will be imported.";
        }
        CancelButton.Visibility = Services.HasAddress ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await Web.EnsureCoreWebView2Async();
        }
        catch (Exception ex)
        {
            Log.Write($"WebView2 init failed: {ex}");
            ShowStatus(InfoBarSeverity.Error, "WebView2 runtime not available",
                "Install the Microsoft Edge WebView2 Runtime, then try again.");
            WebLoading.IsActive = false;
            return;
        }

        var core = Web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(CaptureScript);
        core.WebMessageReceived += OnWebMessage;
        core.SourceChanged += (_, _) => CheckUrl(core.Source);
        core.NavigationStarting += (_, _) => WebLoading.IsActive = true;
        core.NavigationCompleted += (_, _) => { WebLoading.IsActive = false; CheckUrl(core.Source); };
        core.DownloadStarting += OnDownloadStarting;
        // Links that open new windows stay inside our view.
        core.NewWindowRequested += (_, a) => { a.Handled = true; core.Navigate(a.Uri); };

        if (_refreshMode && Services.Settings.Uprn is { } uprn)
        {
            _uprn = uprn;
            core.Navigate("https://www.southampton.gov.uk" + SouthamptonBinClient.CalendarPath(uprn));
        }
        else
        {
            core.Navigate(SearchUrl);
        }
    }

    private void OnWebMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            using var doc = JsonDocument.Parse(args.TryGetWebMessageAsString());
            var root = doc.RootElement;
            if (root.GetProperty("type").GetString() != "address") return;
            _label = root.GetProperty("text").GetString()?.Trim();
            _postcode = root.TryGetProperty("postcode", out var pc) ? pc.GetString()?.Trim().ToUpperInvariant() : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // ignore unexpected messages
        }
    }

    private async void CheckUrl(string url)
    {
        var m = CalendarUrlRegex().Match(url ?? "");
        if (!m.Success) return;
        var uprn = m.Groups[1].Value;
        if (_refreshMode || (uprn == _uprn && _imported)) return;
        _uprn = uprn;
        _imported = false;

        Services.SetAddress(uprn, _label, _postcode);
        ShowStatus(InfoBarSeverity.Informational, "Found your property", $"{_label ?? "UPRN " + uprn} – downloading your calendar…");

        if (await Services.RefreshAsync(force: true))
        {
            OnImported();
        }
        else if (!_imported)
        {
            ShowStatus(InfoBarSeverity.Warning, "One more step",
                "Automatic download was refused. Click the \"Download\" button on the page below to import your calendar.");
        }
    }

    private void OnDownloadStarting(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs args)
    {
        var uri = args.DownloadOperation.Uri ?? "";
        var mime = args.DownloadOperation.MimeType ?? "";
        if (!uri.Contains("waste-calendar", StringComparison.OrdinalIgnoreCase) && !mime.Contains("calendar", StringComparison.OrdinalIgnoreCase))
            return;

        var uprnMatch = CalendarUrlRegex().Match(uri);
        var uprn = uprnMatch.Success ? uprnMatch.Groups[1].Value : _uprn ?? Services.Settings.Uprn;
        if (uprn is null) return;

        var path = Path.Combine(Path.GetTempPath(), $"sotonbincal-{Guid.NewGuid():N}.ics");
        args.ResultFilePath = path;
        args.Handled = true; // hide Edge's download UI
        var op = args.DownloadOperation;
        op.StateChanged += (_, _) =>
        {
            if (op.State == CoreWebView2DownloadState.InProgress) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    if (op.State == CoreWebView2DownloadState.Completed)
                    {
                        if (uprn != Services.Settings.Uprn) Services.SetAddress(uprn, _label, _postcode);
                        Services.ImportIcs(File.ReadAllText(path), uprn);
                        OnImported();
                    }
                    else
                    {
                        ShowStatus(InfoBarSeverity.Error, "Download failed", "Please try clicking Download again.");
                    }
                }
                catch (Exception ex)
                {
                    ShowStatus(InfoBarSeverity.Error, "Couldn't read the calendar", ex.Message);
                }
                finally
                {
                    try { File.Delete(path); } catch (IOException) { }
                }
            });
        };
    }

    private void OnImported()
    {
        _imported = true;
        var count = Services.Days.Count;
        ShowStatus(InfoBarSeverity.Success, "All set",
            $"{count} collection days loaded for {Services.Settings.AddressLabel ?? "UPRN " + Services.Settings.Uprn}.");
        DoneButton.Visibility = Visibility.Visible;
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Title = title;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }

    private void Done_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateHome();

    private void Cancel_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateHome();
}
