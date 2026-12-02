# Soton Bin Calendar

A Windows 11 tray app (WinUI 3, .NET 11) that shows your Southampton City Council bin collections and reminds you to put the bins out.

## What it does

- **Collections window**: shows the next collection as a large colour-coded card, then this week, then the next 8 weeks.
- **Tray icon**: hover over it to see the next collection, or left-click it to open the window. Closing the window hides it to the tray. Use **Exit** in the tray menu to quit.
- **Toast reminders**: sent the evening before (default 7 pm), with an optional morning reminder.
  - **Done, bins are out** stops further reminders for that collection.
  - **Remind me in 1 hour** snoozes the reminder.
  - If your PC was asleep, a missed evening reminder still appears until 7 am on collection day.
- **Starts with Windows**: runs minimised to the tray, using a per-user Run key.

## How the data is fetched

This is the same flow the council website uses (it was worked out from a HAR capture):

1. `GET /whereilive/waste-calendar?UPRN=…` returns the antiforgery token and the `ufprt` form field.
2. `POST` to the same URL (multipart) with those fields returns `text/calendar` (`bins.ics`).

The site is behind Imperva bot protection. The app does **not** try to get around it:

- **Address setup** happens in an embedded WebView2 showing the council's own page. You search your postcode as normal, and the app reads the UPRN from the URL it lands on.
- **Background refreshes** (every 12 h by default) use a plain HTTP client. If the site challenges it, the app keeps the cached calendar, which covers about 6 months. You can then use **Refresh via council page**, click the site's **Download** button, and the app captures that file.

## Build and run

```powershell
dotnet build src/SotonBinCal -p:Platform=x64
.\src\SotonBinCal\bin\x64\Debug\net11.0-windows10.0.19041.0\win-x64\SotonBinCal.exe
```

The app is unpackaged and self-contained (Windows App SDK 2.7), so it needs no MSIX or installer. Command-line switches:

- `--tray` starts hidden.
- `--test-toast` shows a sample reminder at startup.

To publish a standalone folder:

```powershell
dotnet publish src/SotonBinCal -c Release -p:Platform=x64
```

## Tests

```powershell
dotnet test tests/SotonBinCal.Core.Tests
$env:SOTONBINCAL_UPRN='<your UPRN>'; dotnet test tests/SotonBinCal.Core.Tests   # also hits the live site
```

## Data

Settings, the cached calendar, reminder state, the log and the WebView2 profile are stored in `%LOCALAPPDATA%\SotonBinCal`.

## Layout

- `src/SotonBinCal.Core`: the council client, ICS parser, schedule grouping, reminder planner (pure and unit-tested) and JSON store.
- `src/SotonBinCal`: the WinUI 3 app (tray, window, pages, toasts).
- `tests/SotonBinCal.Core.Tests`: xUnit tests.
