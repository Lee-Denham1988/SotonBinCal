using Microsoft.UI.Dispatching;
using SotonBinCal.Core;

namespace SotonBinCal.Services;

/// <summary>
/// App-wide state: settings, cached calendar, background refresh and the reminder clock.
/// Everything here runs on the UI thread (DispatcherQueue), so no locking is needed.
/// </summary>
public sealed class AppServices
{
    private static readonly TimeSpan FailureRetry = TimeSpan.FromHours(1);

    private readonly DispatcherQueue _dispatcher;
    private readonly SouthamptonBinClient _client = new();
    private DispatcherQueueTimer? _timer;
    private DateOnly _lastTickDate;
    private DateTime _lastAttemptUtc = DateTime.MinValue;

    public AppServices(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        Store = new AppStore();
        Settings = Store.LoadSettings();
        State = Store.LoadState();

        var cache = Store.LoadCache();
        if (cache is not null && cache.Uprn == Settings.Uprn && !string.IsNullOrEmpty(cache.Ics))
        {
            Days = Schedule.GroupByDay(IcsParser.Parse(cache.Ics));
            LastFetchUtc = cache.FetchedUtc;
        }
    }

    public AppStore Store { get; }
    public AppSettings Settings { get; }
    public ReminderState State { get; }
    public NotificationService Notifications { get; } = new();

    public IReadOnlyList<CollectionDay> Days { get; private set; } = [];
    public DateTime? LastFetchUtc { get; private set; }
    public string? LastError { get; private set; }
    /// <summary>The last automatic refresh hit the site's bot check — the user can refresh via the embedded page.</summary>
    public bool LastErrorNeedsBrowser { get; private set; }
    public bool IsRefreshing { get; private set; }
    public bool HasAddress => !string.IsNullOrWhiteSpace(Settings.Uprn);

    /// <summary>Raised (on the UI thread) whenever data, status or the date changes.</summary>
    public event EventHandler? Changed;

    public void Start()
    {
        StartupService.Apply(Settings.StartWithWindows);
        _lastTickDate = DateOnly.FromDateTime(DateTime.Now);
        _timer = _dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(30);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    public void Stop()
    {
        _timer?.Stop();
        Notifications.Unregister();
    }

    private void Tick()
    {
        var now = DateTime.Now;

        // Midnight rollover → UI labels like "Tomorrow" must update.
        var today = DateOnly.FromDateTime(now);
        if (today != _lastTickDate)
        {
            _lastTickDate = today;
            RaiseChanged();
        }

        if (Days.Count > 0)
        {
            var due = ReminderPlanner.GetDue(Days, now, Settings.Reminders, State);
            if (due is not null)
            {
                Log.Write($"Reminder {due.Kind} for {due.Day.Date}: {due.Day.BinsText}");
                if (Notifications.Show(due))
                {
                    ReminderPlanner.MarkSent(State, due);
                    Store.SaveState(State);
                }
            }
        }

        if (HasAddress && !IsRefreshing && IsRefreshDue(DateTime.UtcNow))
            _ = RefreshAsync();
    }

    private bool IsRefreshDue(DateTime utcNow)
    {
        if (LastError is not null && utcNow - _lastAttemptUtc < FailureRetry) return false;
        if (LastFetchUtc is null || Days.Count == 0) return utcNow - _lastAttemptUtc > TimeSpan.FromMinutes(5);
        var interval = TimeSpan.FromHours(Math.Clamp(Settings.RefreshIntervalHours, 1, 24 * 7));
        // Also refresh early if the cached calendar is running out.
        var runningOut = Days[^1].Date < DateOnly.FromDateTime(DateTime.Now).AddDays(21);
        return utcNow - LastFetchUtc.Value > interval || (runningOut && utcNow - LastFetchUtc.Value > TimeSpan.FromHours(6));
    }

    /// <summary>Downloads the calendar via HTTP. Returns true on success.</summary>
    public async Task<bool> RefreshAsync(bool force = false)
    {
        if (!HasAddress || IsRefreshing) return false;
        if (!force && !IsRefreshDue(DateTime.UtcNow)) return false;

        IsRefreshing = true;
        _lastAttemptUtc = DateTime.UtcNow;
        RaiseChanged();
        try
        {
            var uprn = Settings.Uprn!;
            var ics = await _client.DownloadIcsAsync(uprn);
            ImportIcs(ics, uprn);
            return true;
        }
        catch (BinFetchException ex)
        {
            SetError(ex.Message, ex.BlockedByChallenge);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            SetError($"Couldn't reach southampton.gov.uk ({ex.Message}). Showing saved collections.", false);
        }
        catch (Exception ex)
        {
            SetError($"Refresh failed: {ex.Message}", false);
        }
        finally
        {
            IsRefreshing = false;
            RaiseChanged();
        }
        return false;
    }

    /// <summary>Stores a freshly downloaded ICS (from HTTP or from the embedded browser's download).</summary>
    public void ImportIcs(string ics, string uprn)
    {
        var items = IcsParser.Parse(ics);
        if (items.Count == 0) throw new BinFetchException("The calendar file contained no collections.");

        Store.SaveCache(new CachedCalendar { Uprn = uprn, FetchedUtc = DateTime.UtcNow, Ics = ics });
        Days = Schedule.GroupByDay(items);
        LastFetchUtc = DateTime.UtcNow;
        LastError = null;
        LastErrorNeedsBrowser = false;
        Log.Write($"Imported {items.Count} collections for {uprn}");
        RaiseChanged();
    }

    public void SetAddress(string uprn, string? label, string? postcode)
    {
        uprn = uprn.Trim();
        if (uprn != Settings.Uprn)
        {
            Days = [];
            LastFetchUtc = null;
            State.AcknowledgedFor = State.EveningSentFor = State.MorningSentFor = State.SnoozedFor = null;
            State.SnoozedUntil = null;
            Store.SaveState(State);
        }
        Settings.Uprn = uprn;
        if (!string.IsNullOrWhiteSpace(label)) Settings.AddressLabel = label;
        if (!string.IsNullOrWhiteSpace(postcode)) Settings.Postcode = postcode;
        SaveSettings();
    }

    public void SaveSettings()
    {
        Store.SaveSettings(Settings);
        StartupService.Apply(Settings.StartWithWindows);
        RaiseChanged();
    }

    public void Acknowledge(DateOnly date)
    {
        ReminderPlanner.Acknowledge(State, date);
        Store.SaveState(State);
        RaiseChanged();
    }

    public void Snooze(DateOnly date, TimeSpan by)
    {
        ReminderPlanner.Snooze(State, date, DateTime.Now + by);
        Store.SaveState(State);
    }

    private void SetError(string message, bool needsBrowser)
    {
        LastError = message;
        LastErrorNeedsBrowser = needsBrowser;
        Log.Write($"Refresh error: {message}");
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
