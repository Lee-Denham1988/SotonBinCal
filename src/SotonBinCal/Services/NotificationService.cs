using System.Globalization;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using SotonBinCal.Core;

namespace SotonBinCal.Services;

public sealed class NotificationService
{
    public event Action<AppNotificationActivatedEventArgs>? Invoked;

    public void Register()
    {
        var manager = AppNotificationManager.Default;
        manager.NotificationInvoked += (_, e) => Invoked?.Invoke(e);
        try
        {
            // Unpackaged apps supply their own display name + icon for the toast header.
            manager.Register("Soton Bin Calendar", new Uri(App.AssetPath("AppIcon.png")));
        }
        catch (Exception ex)
        {
            Log.Write($"Notification register (named) failed, falling back: {ex.Message}");
            try { manager.Register(); } catch (Exception ex2) { Log.Write($"Notification register failed: {ex2}"); }
        }
    }

    public void Unregister()
    {
        try { AppNotificationManager.Default.Unregister(); } catch (Exception ex) { Log.Write($"Unregister: {ex.Message}"); }
    }

    public bool Show(ReminderDue due) => Show(due.Day, due.Kind);

    /// <summary>Shows the toast. Returns false if Windows rejected it.</summary>
    public bool Show(CollectionDay day, ReminderKind kind)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var title = (day.Date.DayNumber - today.DayNumber) switch
        {
            0 => "Bin day today",
            1 => "Bins out tonight",
            _ => $"Bin collection {day.RelativeLabel(today)}",
        };
        var bins = string.Join("   ", day.Bins.Select(b => $"{b.Emoji()} {b.DisplayName()}"));
        var date = day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var builder = new AppNotificationBuilder()
            .AddArgument("action", "open")
            .AddArgument("date", date)
            .SetScenario(AppNotificationScenario.Reminder) // stays on screen until dealt with
            .SetAppLogoOverride(new Uri(App.AssetPath("AppIcon.png")), AppNotificationImageCrop.Default)
            .AddText(title)
            .AddText(bins)
            .AddText($"Collection: {day.Date.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}")
            .AddButton(new AppNotificationButton("Done, bins are out")
                .AddArgument("action", "done").AddArgument("date", date))
            .AddButton(new AppNotificationButton("Remind me in 1 hour")
                .AddArgument("action", "snooze").AddArgument("date", date));

        try
        {
            AppNotificationManager.Default.Show(builder.BuildNotification());
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"Show notification failed ({kind}): {ex}");
            return false;
        }
    }

    public static (string? Action, DateOnly? Date) ParseArguments(IDictionary<string, string> args)
    {
        args.TryGetValue("action", out var action);
        DateOnly? date = args.TryGetValue("date", out var d)
            && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed : null;
        return (action, date);
    }
}
