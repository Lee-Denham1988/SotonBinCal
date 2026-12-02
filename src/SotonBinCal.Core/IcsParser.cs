using System.Globalization;
using System.Text;

namespace SotonBinCal.Core;

/// <summary>
/// Minimal RFC 5545 reader for the council feed: we only need SUMMARY + DTSTART of each VEVENT.
/// Kept dependency-free because the feed is tiny and regular.
/// </summary>
public static class IcsParser
{
    public static IReadOnlyList<Collection> Parse(string ics)
    {
        var results = new List<Collection>();
        string? summary = null;
        DateOnly? start = null;
        var inEvent = false;
        var depth = 0; // nested components inside VEVENT (e.g. VALARM)

        foreach (var line in Unfold(ics))
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inEvent = true; depth = 0; summary = null; start = null;
                continue;
            }
            if (!inEvent) continue;

            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { depth++; continue; }
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (summary is not null && start is { } d)
                    results.Add(new Collection(d, BinTypeInfo.FromSummary(summary), summary));
                inEvent = false;
                continue;
            }
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { depth--; continue; }
            if (depth > 0) continue; // ignore properties of VALARM etc.

            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var nameAndParams = line[..colon];
            var value = line[(colon + 1)..];
            var name = nameAndParams.Split(';')[0].ToUpperInvariant();

            switch (name)
            {
                case "SUMMARY":
                    summary = Unescape(value);
                    break;
                case "DTSTART":
                    start = ParseDate(value);
                    break;
            }
        }

        return results.OrderBy(c => c.Date).ThenBy(c => c.Type.SortOrder()).ToList();
    }

    private static DateOnly? ParseDate(string value)
    {
        // Either DATE (20261202) or DATE-TIME (20261202T000000[Z]); we only care about the day.
        var datePart = value.Length >= 8 ? value[..8] : value;
        return DateOnly.TryParseExact(datePart, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
    }

    private static string Unescape(string v) =>
        v.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim();

    private static IEnumerable<string> Unfold(string ics)
    {
        var sb = new StringBuilder();
        using var reader = new StringReader(ics);
        string? raw;
        var first = true;
        while ((raw = reader.ReadLine()) is not null)
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t'))
            {
                sb.Append(raw, 1, raw.Length - 1);
                continue;
            }
            if (!first) yield return sb.ToString().Trim();
            sb.Clear().Append(raw);
            first = false;
        }
        if (!first) yield return sb.ToString().Trim();
    }
}
