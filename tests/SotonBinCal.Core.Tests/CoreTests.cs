using SotonBinCal.Core;

namespace SotonBinCal.Core.Tests;

public class IcsParserTests
{
    private static string Sample => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample.ics"));

    [Fact]
    public void Parses_council_feed()
    {
        var items = IcsParser.Parse(Sample);
        Assert.NotEmpty(items);
        Assert.DoesNotContain(items, i => i.Type == BinType.Unknown);

        var first = Schedule.GroupByDay(items)[0];
        Assert.Equal(new DateOnly(2026, 12, 2), first.Date);
        Assert.Equal([BinType.Recycling, BinType.Glass, BinType.Food], first.Bins);
    }

    [Fact]
    public void Ignores_valarm_and_handles_folding()
    {
        const string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nSUMMARY:GAR\r\n DEN\r\nDTSTART;VALUE=DATE:20270101\r\nBEGIN:VALARM\r\nDESCRIPTION:Reminder\r\nSUMMARY:FOOD\r\nEND:VALARM\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var c = Assert.Single(IcsParser.Parse(ics));
        Assert.Equal(BinType.Garden, c.Type);
        Assert.Equal(new DateOnly(2027, 1, 1), c.Date);
    }
}

public class ScheduleTests
{
    [Fact]
    public void Week_starts_monday()
    {
        Assert.Equal(new DateOnly(2026, 11, 30), Schedule.WeekStart(new DateOnly(2026, 12, 2)));
        Assert.Equal(new DateOnly(2026, 11, 30), Schedule.WeekStart(new DateOnly(2026, 12, 6)));
        Assert.Equal(new DateOnly(2026, 12, 7), Schedule.WeekStart(new DateOnly(2026, 12, 7)));
    }
}

public class ReminderPlannerTests
{
    private static readonly IReadOnlyList<CollectionDay> Days =
    [
        new(new DateOnly(2026, 12, 9), [BinType.Household, BinType.Food]),
        new(new DateOnly(2026, 12, 16), [BinType.Recycling]),
    ];

    private static ReminderOptions Opts => new() { EveningTime = new(19, 0), EveningCutoff = new(7, 0) };

    [Fact]
    public void Nothing_before_evening_time()
        => Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 18, 59, 0), Opts, new()));

    [Fact]
    public void Evening_reminder_fires_once()
    {
        var state = new ReminderState();
        var due = ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 19, 0, 0), Opts, state);
        Assert.NotNull(due);
        Assert.Equal(ReminderKind.Evening, due.Kind);
        ReminderPlanner.MarkSent(state, due);
        Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 21, 0, 0), Opts, state));
    }

    [Fact]
    public void Missed_evening_reminder_shown_on_wake_before_cutoff()
    {
        Assert.NotNull(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 9, 6, 30, 0), Opts, new()));
        Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 9, 7, 30, 0), Opts, new()));
    }

    [Fact]
    public void Snooze_then_refire()
    {
        var state = new ReminderState { EveningSentFor = new DateOnly(2026, 12, 9) };
        ReminderPlanner.Snooze(state, new DateOnly(2026, 12, 9), new DateTime(2026, 12, 8, 20, 0, 0));
        Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 19, 45, 0), Opts, state));
        Assert.Equal(ReminderKind.Snoozed, ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 20, 0, 0), Opts, state)?.Kind);
    }

    [Fact]
    public void Acknowledged_suppresses_everything()
    {
        var state = new ReminderState();
        ReminderPlanner.Acknowledge(state, new DateOnly(2026, 12, 9));
        var opts = Opts;
        opts.MorningEnabled = true;
        Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 8, 19, 0, 0), opts, state));
        Assert.Null(ReminderPlanner.GetDue(Days, new DateTime(2026, 12, 9, 6, 45, 0), opts, state));
    }
}

/// <summary>
/// Hits the real council site. Set SOTONBINCAL_UPRN to a Southampton property's UPRN, then:
/// dotnet test --filter Category=Live
/// </summary>
[Trait("Category", "Live")]
public class LiveTests
{
    [Fact]
    public async Task Downloads_real_calendar()
    {
        var uprn = Environment.GetEnvironmentVariable("SOTONBINCAL_UPRN");
        if (string.IsNullOrWhiteSpace(uprn)) return;
        var ics = await new SouthamptonBinClient().DownloadIcsAsync(uprn);
        Assert.NotEmpty(IcsParser.Parse(ics));
    }
}
