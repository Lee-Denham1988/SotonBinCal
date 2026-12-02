using System.Globalization;

namespace SotonBinCal.Core;

public sealed record Collection(DateOnly Date, BinType Type, string RawName);

public sealed record CollectionDay(DateOnly Date, IReadOnlyList<BinType> Bins)
{
    public string BinsText => string.Join(", ", Bins.Select(b => b.DisplayName()));

    /// <summary>"Today", "Tomorrow", "Wednesday" (within a week) or "Wed 9 Dec".</summary>
    public string RelativeLabel(DateOnly today)
    {
        var diff = Date.DayNumber - today.DayNumber;
        return diff switch
        {
            0 => "Today",
            1 => "Tomorrow",
            > 1 and < 7 => Date.ToString("dddd", CultureInfo.CurrentCulture),
            _ => Date.ToString("ddd d MMM", CultureInfo.CurrentCulture),
        };
    }
}

public sealed record CollectionWeek(DateOnly WeekStart, IReadOnlyList<CollectionDay> Days);

public static class Schedule
{
    public static DateOnly WeekStart(DateOnly date)
    {
        // Monday-based weeks, as used on the council calendar.
        var offset = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(-offset);
    }

    public static IReadOnlyList<CollectionDay> GroupByDay(IEnumerable<Collection> collections) =>
        collections
            .GroupBy(c => c.Date)
            .OrderBy(g => g.Key)
            .Select(g => new CollectionDay(
                g.Key,
                g.Select(c => c.Type).Distinct().OrderBy(t => t.SortOrder()).ToList()))
            .ToList();

    public static IReadOnlyList<CollectionWeek> GroupByWeek(IEnumerable<CollectionDay> days) =>
        days
            .GroupBy(d => WeekStart(d.Date))
            .OrderBy(g => g.Key)
            .Select(g => new CollectionWeek(g.Key, g.OrderBy(d => d.Date).ToList()))
            .ToList();

    /// <summary>The first collection on or after <paramref name="today"/>.</summary>
    public static CollectionDay? Next(IEnumerable<CollectionDay> days, DateOnly today) =>
        days.Where(d => d.Date >= today).OrderBy(d => d.Date).FirstOrDefault();

    /// <summary>All collections in the Monday–Sunday week containing <paramref name="today"/>.</summary>
    public static IReadOnlyList<CollectionDay> ThisWeek(IEnumerable<CollectionDay> days, DateOnly today)
    {
        var start = WeekStart(today);
        var end = start.AddDays(7);
        return days.Where(d => d.Date >= start && d.Date < end).OrderBy(d => d.Date).ToList();
    }
}
