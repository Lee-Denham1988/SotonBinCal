using System.Net;
using System.Text.RegularExpressions;

namespace SotonBinCal.Core;

internal sealed record HtmlForm(string Action, IReadOnlyDictionary<string, string> HiddenFields, IReadOnlySet<string> FieldNames);

/// <summary>Just enough HTML form scraping to replay the council's Umbraco forms.</summary>
internal static partial class HtmlForms
{
    public static IReadOnlyList<HtmlForm> Parse(string html)
    {
        var forms = new List<HtmlForm>();
        foreach (Match f in FormRegex().Matches(html))
        {
            var action = WebUtility.HtmlDecode(Attr(f.Groups["attrs"].Value, "action") ?? "");
            var hidden = new Dictionary<string, string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var body = f.Groups["body"].Value;

            foreach (Match input in InputRegex().Matches(body))
            {
                var tag = input.Value;
                var name = Attr(tag, "name");
                if (name is null) continue;
                names.Add(name);
                if (string.Equals(Attr(tag, "type"), "hidden", StringComparison.OrdinalIgnoreCase))
                    hidden[name] = WebUtility.HtmlDecode(Attr(tag, "value") ?? "");
            }
            foreach (Match select in SelectRegex().Matches(body))
            {
                if (Attr(select.Value, "name") is { } n) names.Add(n);
            }
            forms.Add(new HtmlForm(action, hidden, names));
        }
        return forms;
    }

    private static string? Attr(string tag, string name)
    {
        var m = Regex.Match(tag, $"""\b{Regex.Escape(name)}\s*=\s*(?:"(?<v>[^"]*)"|'(?<v>[^']*)'|(?<v>[^\s>]+))""", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["v"].Value : null;
    }

    [GeneratedRegex("""<form\b(?<attrs>[^>]*)>(?<body>.*?)</form>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FormRegex();

    [GeneratedRegex("""<input\b[^>]*>""", RegexOptions.IgnoreCase)]
    private static partial Regex InputRegex();

    [GeneratedRegex("""<select\b[^>]*>""", RegexOptions.IgnoreCase)]
    private static partial Regex SelectRegex();
}
