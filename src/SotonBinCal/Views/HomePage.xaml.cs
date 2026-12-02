using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SotonBinCal.Core;
using SotonBinCal.Services;

namespace SotonBinCal.Views;

public sealed partial class HomePage : Page
{
    private const int UpcomingWeeks = 8;
    private AppServices Services => App.Current.Services;

    public HomePage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Services.Changed += OnChanged; Render(); };
        Unloaded += (_, _) => Services.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => Render();

    private void Render()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Services.Days;
        var hasData = days.Count > 0;

        SetupCard.Visibility = Services.HasAddress ? Visibility.Collapsed : Visibility.Visible;
        HeroCard.Visibility = ThisWeekSection.Visibility = UpcomingSection.Visibility =
            hasData ? Visibility.Visible : Visibility.Collapsed;

        // Error banner
        ErrorBar.IsOpen = Services.LastError is not null;
        ErrorBar.Message = Services.LastError ?? "";
        BrowserRefreshButton.Visibility = Services.LastErrorNeedsBrowser ? Visibility.Visible : Visibility.Collapsed;

        // Refresh button / status
        RefreshButton.IsEnabled = Services.HasAddress && !Services.IsRefreshing;
        RefreshRing.IsActive = Services.IsRefreshing;
        RefreshRing.Visibility = Services.IsRefreshing ? Visibility.Visible : Visibility.Collapsed;
        RefreshIcon.Visibility = Services.IsRefreshing ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Text = BuildStatus();

        if (!hasData) return;

        // Hero
        var next = Schedule.Next(days, today);
        if (next is null)
        {
            HeroCard.Visibility = Visibility.Collapsed;
        }
        else
        {
            var diff = next.Date.DayNumber - today.DayNumber;
            HeroCaption.Text = diff == 0 ? "COLLECTION TODAY" : "NEXT COLLECTION";
            HeroDay.Text = next.RelativeLabel(today);
            HeroDate.Text = next.Date.ToString(diff < 7 ? "d MMMM" : "dddd d MMMM", CultureInfo.CurrentCulture);
            HeroBins.ItemsSource = next.Bins.Select(b => new BinChipVm(b)).ToList();
            HeroCard.Background = HeroBrush(next.Bins.FirstOrDefault());
            HeroReminder.Text = ReminderText(next, today);
        }

        // This week (Mon–Sun), past days dimmed
        var thisWeek = Schedule.ThisWeek(days, today);
        ThisWeekList.ItemsSource = thisWeek.Select(d => new DayRowVm(d, today)).ToList();
        ThisWeekEmpty.Visibility = thisWeek.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Following weeks
        var nextWeekStart = Schedule.WeekStart(today).AddDays(7);
        WeeksList.ItemsSource = Schedule.GroupByWeek(days.Where(d => d.Date >= nextWeekStart))
            .Take(UpcomingWeeks)
            .Select(w => new WeekVm(w, today))
            .ToList();
    }

    private string ReminderText(CollectionDay next, DateOnly today)
    {
        var r = Services.Settings.Reminders;
        var state = Services.State;
        if (state.AcknowledgedFor == next.Date) return "Marked as done – no more reminders for this one";
        if (!r.EveningEnabled && !r.MorningEnabled) return "Reminders are off";
        var parts = new List<string>();
        if (r.EveningEnabled)
        {
            var eve = next.Date.AddDays(-1);
            var dayWord = eve == today ? "tonight"
                : eve < today ? "last night"
                : eve.ToDateTime(r.EveningTime).ToString("dddd", CultureInfo.CurrentCulture);
            parts.Add(state.EveningSentFor == next.Date
                ? $"Reminder sent {dayWord}"
                : $"Reminder {dayWord} at {FormatTime(r.EveningTime)}");
        }
        if (r.MorningEnabled)
            parts.Add($"morning reminder at {FormatTime(r.MorningTime)}");
        return string.Join(", ", parts);
    }

    private static string FormatTime(TimeOnly t) => t.ToString("h:mm tt", CultureInfo.CurrentCulture).ToLowerInvariant();

    private string BuildStatus()
    {
        var s = Services.Settings;
        var address = s.AddressLabel ?? (s.Uprn is null ? null : $"UPRN {s.Uprn}");
        if (Services.IsRefreshing) return "Updating from southampton.gov.uk…";
        if (Services.LastFetchUtc is not { } fetched) return address ?? "";
        var ago = DateTime.UtcNow - fetched;
        var agoText = ago.TotalMinutes < 1 ? "just now"
            : ago.TotalHours < 1 ? $"{(int)ago.TotalMinutes} min ago"
            : ago.TotalDays < 1 ? $"{(int)ago.TotalHours} h ago"
            : fetched.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentCulture);
        var until = Services.Days.Count > 0 ? $" · calendar runs to {Services.Days[^1].Date.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : "";
        return $"{address}\nUpdated {agoText}{until}";
    }

    private static Brush HeroBrush(BinType primary)
    {
        var c = Colors2.FromHex(primary.ColorHex());
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = c, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Colors2.Darken(c, 0.6), Offset = 1 });
        return brush;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await Services.RefreshAsync(force: true);

    private void Setup_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateToSetup();

    private void BrowserRefresh_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateToSetup("refresh");
}
