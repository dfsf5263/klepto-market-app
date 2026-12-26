# KleptoMarket app

A Windows app that shows auction house deals for WoW Forever. It is the window onto a private server called the Collector, which does all the calculating. Without the address and token of a Collector, the app has nothing to show.

It is made to sit on a second monitor and never sends Windows notifications. The window tells you things with color:

- **Blue:** new data is arriving
- **Gold:** a deal was found or a favorite reached your price, until you click the top of the window
- **Grey:** the connection or the data needs attention

- **Opportunities** lists the deals, best first, with the reason and any warnings for each. Hover over a type to see what it means.
- **Items** finds anything listed and shows its price history, its daily sales and what is listed at each price.
- **Favorites** is for the items you want to watch. Star any item to add it, set the prices to be told about, and choose which deals turn the window gold.
- **Trades** shows your real profit for today, 7 days and 30 days, and everything you bought, listed and sold. Things you buy to use never count as a loss. An item's page lists your own trades of it.
- **Monitor** shows whether the Collector is healthy.

Favorites scroll across the top of the window with their market prices, green when the price went up with the newest data and red when it went down. Favorites are kept on your PC.

Closing the window keeps the app in the tray, by the clock. To quit, right-click its icon there.

The item box comes from Wowhead's own embed script. It can be turned off in Settings.

## Install

Download `KleptoMarket-win-Setup.exe` from the [newest release](https://github.com/dfsf5263/klepto-market-app/releases/latest) and run it. Windows warns that the publisher is unknown, because the app isn't signed: choose **More info**, then **Run anyway**.

The app looks for a new version at startup and once a day. When one is ready, a button appears at the top of the window. It never restarts by itself.

## In the game

The app finds WoW Forever by itself. If it can't, use **Browse** in **Settings**, or start the game. **Settings** can install the [KleptoMarket addon](https://github.com/dfsf5263/klepto-market-addon) and keep it updated. If something else updates it for you, turn off **Keep the addon updated from this app**. Whenever the addon is installed, the app saves your favorites and the newest deals and prices for it in `Interface\AddOns\KleptoMarket_Data`. The addon also records your auction house trades. The app sends them to your Collector, which works out your profit, and then tells the addon which ones arrived. They go nowhere else.

The app writes nothing else in the game's folder, and reads only what the addon saved, the game's own list of item names (`Cache\ADB`), which has the newest items, and the small file that says which WoW it is.

## Build

Needs the .NET 10 SDK on Windows.

```
dotnet build KleptoMarket.App.slnx
dotnet test --solution KleptoMarket.App.slnx
```

Settings are kept in `%APPDATA%\KleptoMarket`. The token is encrypted by Windows for your account on that PC. Set `KLEPTOMARKET_SETTINGS` to another folder to try things without touching your own settings.

To release, raise the version in `Directory.Build.props`, push it, then push a tag such as `v0.1.0`. GitHub tests, packages and publishes it.

KleptoMarket is not connected to or endorsed by Blizzard Entertainment.
