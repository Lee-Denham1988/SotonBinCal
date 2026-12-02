using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using SotonBinCal.Core;
using Windows.UI;

namespace SotonBinCal.Views;

public sealed class BinChipVm(BinType type)
{
    public string Emoji { get; } = type.Emoji();
    public string Name { get; } = type.DisplayName();
    public SolidColorBrush Brush { get; } = new(Colors2.FromHex(type.ColorHex()));
}

public sealed class DayRowVm
{
    public DayRowVm(CollectionDay day, DateOnly today)
    {
        Title = day.RelativeLabel(today);
        var diff = day.Date.DayNumber - today.DayNumber;
        Subtitle = diff is >= 0 and < 7
            ? $"{day.Date.ToString("ddd d MMM", CultureInfo.CurrentCulture)} · {day.BinsText}"
            : day.BinsText;
        DayNumber = day.Date.Day.ToString(CultureInfo.CurrentCulture);
        Month = day.Date.ToString("MMM", CultureInfo.CurrentCulture).ToUpperInvariant();
        Chips = day.Bins.Select(b => new BinChipVm(b)).ToList();
        Opacity = day.Date < today ? 0.5 : 1.0;
        BadgeBrush = new SolidColorBrush(Colors2.FromHex(day.Bins.FirstOrDefault().ColorHex()));
    }

    public string Title { get; }
    public string Subtitle { get; }
    public string DayNumber { get; }
    public string Month { get; }
    public IReadOnlyList<BinChipVm> Chips { get; }
    public double Opacity { get; }
    public SolidColorBrush BadgeBrush { get; }
}

public sealed class WeekVm(CollectionWeek week, DateOnly today)
{
    public string Header { get; } = $"Week of {week.WeekStart.ToString("d MMMM", CultureInfo.CurrentCulture)}";
    public IReadOnlyList<DayRowVm> Days { get; } = week.Days.Select(d => new DayRowVm(d, today)).ToList();
}

internal static class Colors2
{
    public static Color FromHex(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromArgb(255,
            Convert.ToByte(hex[..2], 16),
            Convert.ToByte(hex[2..4], 16),
            Convert.ToByte(hex[4..6], 16));
    }

    public static Color Darken(Color c, double factor) =>
        Color.FromArgb(c.A, (byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    public static Color Transparent => Colors.Transparent;
}
