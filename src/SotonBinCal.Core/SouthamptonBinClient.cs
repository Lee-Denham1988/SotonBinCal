using System.Net;
using System.Net.Http.Headers;

namespace SotonBinCal.Core;

public sealed class BinFetchException(string message, bool blockedByChallenge = false, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>The site served a bot-protection challenge instead of the page; a browser refresh is needed.</summary>
    public bool BlockedByChallenge { get; } = blockedByChallenge;
}

/// <summary>
/// Talks to southampton.gov.uk the same way the browser does:
///  1. GET  /whereilive/waste-calendar?UPRN=…  → HTML containing an antiforgery token + "ufprt" (Umbraco form route)
///  2. POST the same URL (multipart) with those tokens → text/calendar (bins.ics)
/// (Address/UPRN lookup is done by the user in an embedded WebView2, not scraped.)
/// A fresh cookie jar is used per operation so tokens and cookies always match.
/// </summary>
public sealed class SouthamptonBinClient
{
    private const string BaseUrl = "https://www.southampton.gov.uk";
    private const string UserAgent = "SotonBinCal/1.0 (desktop bin reminder)";

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        var client = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,text/calendar;q=0.9,*/*;q=0.8");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-GB,en;q=0.8");
        return client;
    }

    public static string CalendarPath(string uprn) => $"/whereilive/waste-calendar?UPRN={Uri.EscapeDataString(uprn.Trim())}";

    /// <summary>Downloads the raw ICS text for a property.</summary>
    public async Task<string> DownloadIcsAsync(string uprn, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uprn) || !uprn.Trim().All(char.IsDigit))
            throw new ArgumentException("UPRN must be numeric.", nameof(uprn));

        using var client = CreateClient();
        var path = CalendarPath(uprn);

        var html = await GetHtmlAsync(client, path, ct).ConfigureAwait(false);
        var form = HtmlForms.Parse(html).FirstOrDefault(f => f.Action.Contains("waste-calendar", StringComparison.OrdinalIgnoreCase))
            ?? throw new BinFetchException("The council calendar page did not contain the iCal download form (the site may have changed, or blocked the request).");

        using var content = new MultipartFormDataContent();
        foreach (var (name, value) in form.HiddenFields)
            AddField(content, name, value);
        if (!form.HiddenFields.ContainsKey("BlockStartDate")) AddField(content, "BlockStartDate", "");
        AddField(content, "ddlReminder", "0"); // we do our own reminders

        using var request = new HttpRequestMessage(HttpMethod.Post, form.Action) { Content = content };
        request.Headers.Referrer = new Uri(BaseUrl + path);
        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new BinFetchException($"Calendar download failed: HTTP {(int)response.StatusCode}.");
        if (!body.TrimStart().StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            throw new BinFetchException("The council site returned something other than a calendar file.");
        return body;
    }

    private static async Task<string> GetHtmlAsync(HttpClient client, string path, CancellationToken ct)
    {
        using var response = await client.GetAsync(path, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new BinFetchException($"Council site returned HTTP {(int)response.StatusCode} for {path}.");
        var html = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (html.Contains("_Incapsula_Resource", StringComparison.OrdinalIgnoreCase))
            throw new BinFetchException("The council site asked for a browser check. Use \"Refresh via council page\" in the app.", blockedByChallenge: true);
        return html;
    }

    private static void AddField(MultipartFormDataContent content, string name, string value)
    {
        var part = new StringContent(value);
        part.Headers.ContentType = null; // browsers send plain form-data parts with no content type
        part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = $"\"{name}\"" };
        content.Add(part);
    }
}
