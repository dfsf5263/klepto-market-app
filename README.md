# KleptoMarket app

A Windows app that shows auction house deals for WoW Forever. It is the window onto a private server called the Collector, which does all the calculating. Without the address and token of a Collector, the app has nothing to show.

It is made to sit on a second monitor and never sends Windows notifications. The window tells you things with color:

- **Blue:** new data is arriving
- **Gold:** a deal was found, until you click the top of the window
- **Grey:** the connection or the data needs attention

Opportunities lists the deals, best first, with the reason and any warnings for each. Monitor shows whether the Collector is healthy.

Closing the window keeps the app in the tray, by the clock. To quit, right-click its icon there.

The item box beside a deal comes from Wowhead's own embed script. It can be turned off in Settings.

## Build

Needs the .NET 10 SDK on Windows.

```
dotnet build KleptoMarket.App.slnx
dotnet test --solution KleptoMarket.App.slnx
```

Settings are kept in `%APPDATA%\KleptoMarket`. The token is encrypted by Windows for your account on that PC. Set `KLEPTOMARKET_SETTINGS` to another folder to try things without touching your own settings.

KleptoMarket is not connected to or endorsed by Blizzard Entertainment.
