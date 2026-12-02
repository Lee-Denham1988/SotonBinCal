namespace SotonBinCal.Core;

public enum ReminderKind { Evening, Morning, Snoozed }

public sealed record ReminderDue(ReminderKind Kind, CollectionDay Day);

public sealed class ReminderOptions
{
    public bool EveningEnabled { get; set; } = true;
    /// <summary>Time on the evening before collection.</summary>
    public TimeOnly EveningTime { get; set; } = new(19, 0);
    /// <summary>An evening reminder missed (PC asleep) is still shown until this time on collection day.</summary>
    public TimeOnly EveningCutoff { get; set; } = new(7, 0);

    public bool MorningEnabled { get; set; }
    public TimeOnly MorningTime { get; set; } = new(6, 30);
    public TimeSpan MorningWindow { get; set; } = TimeSpan.FromHours(3);
}

/// <summary>Persisted so reminders aren't repeated across restarts.</summary>
public sealed class ReminderState
{
    public DateOnly? EveningSentFor { get; set; }
    public DateOnly? MorningSentFor { get; set; }
    /// <summary>User clicked "Done" — no more reminders for this collection.</summary>
    public DateOnly? AcknowledgedFor { get; set; }
    public DateOnly? SnoozedFor { get; set; }
    public DateTime? SnoozedUntil { get; set; }
}

public static class ReminderPlanner
{
    /// <summary>
    /// Decides whether a toast should be shown right now. Pure function: the caller records the
    /// result in <see cref="ReminderState"/> via <see cref="MarkSent"/>.
    /// </summary>
    public static ReminderDue? GetDue(IReadOnlyList<CollectionDay> days, DateTime nowLocal, ReminderOptions options, ReminderState state)
    {
        var today = DateOnly.FromDateTime(nowLocal);
        // Collections today or tomorrow are the only ones we ever remind about.
        foreach (var day in days.Where(d => d.Date >= today && d.Date <= today.AddDays(1)).OrderBy(d => d.Date))
        {
            if (state.AcknowledgedFor == day.Date) continue;

            if (state.SnoozedFor == day.Date && state.SnoozedUntil is { } until)
            {
                if (nowLocal < until) continue;
                if (nowLocal < day.Date.ToDateTime(options.EveningCutoff).AddHours(3))
                    return new ReminderDue(ReminderKind.Snoozed, day);
                continue;
            }

            if (options.EveningEnabled && state.EveningSentFor != day.Date)
            {
                var start = day.Date.AddDays(-1).ToDateTime(options.EveningTime);
                var end = day.Date.ToDateTime(options.EveningCutoff);
                if (nowLocal >= start && nowLocal < end)
                    return new ReminderDue(ReminderKind.Evening, day);
            }

            if (options.MorningEnabled && state.MorningSentFor != day.Date)
            {
                var start = day.Date.ToDateTime(options.MorningTime);
                var end = start + options.MorningWindow;
                if (nowLocal >= start && nowLocal < end)
                    return new ReminderDue(ReminderKind.Morning, day);
            }
        }
        return null;
    }

    public static void MarkSent(ReminderState state, ReminderDue due)
    {
        switch (due.Kind)
        {
            case ReminderKind.Evening: state.EveningSentFor = due.Day.Date; break;
            case ReminderKind.Morning: state.MorningSentFor = due.Day.Date; break;
            case ReminderKind.Snoozed:
                state.SnoozedFor = null;
                state.SnoozedUntil = null;
                break;
        }
    }

    public static void Snooze(ReminderState state, DateOnly collection, DateTime until)
    {
        state.SnoozedFor = collection;
        state.SnoozedUntil = until;
    }

    public static void Acknowledge(ReminderState state, DateOnly collection)
    {
        state.AcknowledgedFor = collection;
        state.SnoozedFor = null;
        state.SnoozedUntil = null;
    }
}
