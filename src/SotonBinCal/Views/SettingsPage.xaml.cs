using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SotonBinCal.Core;
using SotonBinCal.Services;

namespace SotonBinCal.Views;

public sealed partial class SettingsPage : Page
{
    private AppServices Services => App.Current.Services;
    private bool _loading;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Load();
    }

    private void Load()
    {
        _loading = true;
        var s = Services.Settings;
        AddressText.Text = s.AddressLabel ?? (s.Uprn is null ? "No address set" : "Address not named");
        UprnText.Text = s.Uprn is null ? "" : $"UPRN {s.Uprn}";
        EveningToggle.IsOn = s.Reminders.EveningEnabled;
        EveningTime.Time = s.Reminders.EveningTime.ToTimeSpan();
        MorningToggle.IsOn = s.Reminders.MorningEnabled;
        MorningTime.Time = s.Reminders.MorningTime.ToTimeSpan();
        StartupToggle.IsOn = s.StartWithWindows;
        RefreshHours.Value = s.RefreshIntervalHours;
        DataFolderText.Text = Services.Store.Folder;
        UpdateEnabled();
        _loading = false;
    }

    private void UpdateEnabled()
    {
        EveningTime.IsEnabled = EveningToggle.IsOn;
        MorningTime.IsEnabled = MorningToggle.IsOn;
    }

    private void Setting_Changed(object sender, object e)
    {
        if (_loading) return;
        var s = Services.Settings;
        var newEvening = TimeOnly.FromTimeSpan(EveningTime.Time);
        var newMorning = TimeOnly.FromTimeSpan(MorningTime.Time);

        // Changing a reminder time re-arms it for the upcoming collection.
        if (newEvening != s.Reminders.EveningTime) Services.State.EveningSentFor = null;
        if (newMorning != s.Reminders.MorningTime) Services.State.MorningSentFor = null;

        s.Reminders.EveningEnabled = EveningToggle.IsOn;
        s.Reminders.EveningTime = newEvening;
        s.Reminders.MorningEnabled = MorningToggle.IsOn;
        s.Reminders.MorningTime = newMorning;
        s.StartWithWindows = StartupToggle.IsOn;
        UpdateEnabled();
        Services.Store.SaveState(Services.State);
        Services.SaveSettings();
    }

    private void RefreshHours_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || double.IsNaN(args.NewValue)) return;
        Services.Settings.RefreshIntervalHours = (int)Math.Clamp(args.NewValue, 1, 168);
        Services.SaveSettings();
    }

    private void ChangeAddress_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateToSetup();

    private void TestNotification_Click(object sender, RoutedEventArgs e)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var day = Schedule.Next(Services.Days, today)
                  ?? new CollectionDay(today.AddDays(1), (BinType[])[BinType.Household, BinType.Food]);
        Services.Notifications.Show(day, ReminderKind.Evening);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Services.Store.Folder}\"") { UseShellExecute = true });
}
