# KleptoMarket app

The Windows app for the private KleptoMarket Collector. This repo is public.

- Build: `dotnet build KleptoMarket.App.slnx`
- Test: `dotnet test --solution KleptoMarket.App.slnx`

## Rules

- Never put a home network address, a key, trades or how the Collector works anything out in this repo. The website's address, `ah.crowland.us`, is fine.
- Favorites and deal rules belong to the account. The app keeps a copy, and changes wait there until they are sent.
- Uninstalling removes only what the app made (`Leftovers.cs`), never another addon or what the addon saved.
- The Collector calculates. The app shows its results and never works out a price, profit or confidence.
- No Windows notifications or sounds. Alerts are colors inside the window.
- `Compatibility.BuiltFor` is the Collector release this app is tested against. When it changes, copy that release's `samples/` here.
- In the game's folder, write only `KleptoMarket` (after the user asks to install it) and `KleptoMarket_Data`. A trial copy with `KLEPTOMARKET_SETTINGS` never looks for the real game.
- `samples/Data.lua` is the file written for the addon. Copy it to the addon's repo when it changes, and raise `AddonData.Format` there too when older addons could not read it.
- Money is a whole number of copper (`long`), per unit.
- Library versions go in `Directory.Packages.props`.
- Docs and comments describe only the current state. Git is the history.
- Commit messages follow Conventional Commits. Releases are `chore(release): <version>`.
- Finished, tested work may be pushed to `main`. Ask before publishing a release.
