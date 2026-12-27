# KleptoMarket app

A Windows app that shows auction house deals for WoW Forever. It is the companion to a members-only website, [ah.crowland.us](https://ah.crowland.us), whose server does all the calculating. Without a key from an account there, the app has nothing to show.

It is made to sit on a second monitor and never sends Windows notifications. The window tells you things with color:

- **Blue:** new data is arriving
- **Gold:** a deal was found or a favorite reached your price, until you click the top of the window
- **Grey:** the connection or the data needs attention

- **Opportunities** lists the deals, best first, with the reason and any warnings for each. Hover over a type to see what it means.
- **Items** finds anything listed and shows its price history, its daily sales and what is listed at each price.
- **Favorites** is for the items you want to watch. Star any item to add it, set the prices to be told about, and choose which deals turn the window gold.
- **Trades** shows your real profit for today, 7 days and 30 days, and everything you bought, listed and sold. Things you buy to use never count as a loss. An item's page lists your own trades of it.
- **Monitor** shows whether the server is healthy.

Favorites scroll across the top of the window with their market prices, green when the price went up with the newest data and red when it went down. Your favorites and rules belong to your account, so the website shows the same ones. The app keeps a copy: without a connection you can still change them, and the changes are saved to your account later.

Closing the window keeps the app in the tray, by the clock. To quit, right-click its icon there.

The item box comes from Wowhead's own embed script. It can be turned off in Settings.

## Install

Download `KleptoMarket-win-Setup.exe` from the [newest release](https://github.com/dfsf5263/klepto-market-app/releases/latest) and run it. Windows warns that the publisher is unknown, because the app isn't signed: choose **More info**, then **Run anyway**.

The app then takes you through the rest:

1. Click **Connect with Discord**. Your browser opens the website, where you sign in.
2. Check that the page shows the same number as the app, and click **Allow**. New members also have to be let in by an administrator, and the app connects by itself once they are.
3. Click **Install the addon**, or skip it. You can also do that later in **Settings**.

An account has one app key, so connecting a second PC disconnects the first. Instead of connecting, you can make a key on the website, under **Settings**, and paste it into **Settings** in the app.

The app looks for a new version at startup and once a day. When one is ready, a button appears at the top of the window. It never restarts by itself.

## Uninstall

Uninstall **KleptoMarket** in Windows Settings, under **Apps**. That also removes the app's settings with your key, and the addon from the game. What the addon saved in the game's `WTF` folder stays, because it can hold trades that haven't been sent yet. Your favorites and trades stay in your account.

## In the game

The app finds WoW Forever by itself. If it can't, use **Browse** in **Settings**, or start the game. **Settings** can install the [KleptoMarket addon](https://github.com/dfsf5263/klepto-market-addon) and keep it updated. If something else updates it for you, turn off **Keep the addon updated from this app**. Whenever the addon is installed, the app saves your favorites and the newest deals and prices for it in `Interface\AddOns\KleptoMarket_Data`. The addon also records your auction house trades. The app sends them to your account, where the server works out your profit, and then tells the addon which ones arrived. They go nowhere else.

The app writes nothing else in the game's folder, and reads only what the addon saved, the game's own list of item names (`Cache\ADB`), which has the newest items, and the small file that says which WoW it is.

## Build

Needs the .NET 10 SDK on Windows.

```
dotnet build KleptoMarket.App.slnx
dotnet test --solution KleptoMarket.App.slnx
```

Settings are kept in `%APPDATA%\KleptoMarket`. The key is encrypted by Windows for your account on that PC. Set `KLEPTOMARKET_SETTINGS` to another folder to try things without touching your own settings, and `KLEPTOMARKET_ADDRESS` to use another server. To test installing and uninstalling, build with `-p:OwnName=` and package it under that name too, so your own copy stays as it is.

To release, raise the version in `Directory.Build.props`, push it, then push a tag such as `v0.1.0`. GitHub tests, packages and publishes it.

KleptoMarket is not connected to or endorsed by Blizzard Entertainment.
