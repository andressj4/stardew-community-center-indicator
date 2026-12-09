# Community Center Indicator

A [SMAPI](https://smapi.io/) mod for Stardew Valley that marks the items you can still donate to the Community Center.

Download it from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/56224).

![Icon styles](nexus/images/9-icon-styles.png)

## Features

- An icon on every item a bundle still needs, in the toolbar, inventory, chests and shops. It respects quality and quantity, and hides what you already donated.
- Three icon styles: the Junimo note, the icon of the bundle that needs the item (in its color), or your own PNG.
- A tiny purple star in the corner of the icon when your inventory has everything to complete that bundle.
- A popup under the item's tooltip with every slot of the bundle: delivered, ready or missing. It cycles when several bundles need the item.
- In the Community Center's bundle menu, bundles you can give something to glow, and bundles you can complete get gold lines. Each room's Junimo note does the same.
- Works with remixed and modded bundles and in multiplayer.
- Every option is in [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098), translated into the game's 12 languages.

![Bundle menu](nexus/images/10-bundle-menu.png)

## Building

You need the .NET 6 SDK and Stardew Valley 1.6.15 with SMAPI 4.1.10 or later. The project builds offline against the game's own DLLs, with no NuGet packages.

```powershell
dotnet build -c Release -p:GamePath="C:\path\to\Stardew Valley"
```

- `dotnet build -t:Install` also copies the mod into the game's `Mods` folder.
- `empaquetar.ps1` builds the release ZIP into `nexus/`.

## Code layout

| File | What it does |
|---|---|
| `ModEntry.cs` | Harmony patches, events and the Generic Mod Config Menu page |
| `BundleTracker.cs` | Reads the open bundles from the save and works out what you can deliver or complete |
| `BundlePopup.cs` | The bundle popup under the item tooltip |
| `Highlights.cs` | Glow and gold lines in the bundle menu and on the Junimo notes |
| `i18n/` | Translations |

Each patch is set up on its own: if a game version (for example Android) lacks a method, only that feature turns off.

## Reporting a problem

Report it in the Bugs or Posts tab of the [Nexus page](https://www.nexusmods.com/stardewvalley/mods/56224), with:

- A link to your SMAPI log, uploaded at [smapi.io/log](https://smapi.io/log). If part of the mod can't start on your platform, the log has a warning saying which part.
- Your platform (Windows, Linux, macOS or Android) and your Stardew Valley, SMAPI and mod versions.
- What you did, what you expected, and what happened instead.

## AI disclosure

This mod, its translations and this README were written with Claude (Anthropic), following my requests, and tested in game.

## License

MIT. See [LICENSE](LICENSE).
