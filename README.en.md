# RDR2 Mod Manager

[简体中文](README.md) | English

![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)

A lightweight mod manager for *Red Dead Redemption 2*, supporting both LML and ASI mods. Mods are organized on a category board, and the board layout *is* the LML load order. Saving writes `mods.xml`, toggles ASI state, and deploys mods from your custom library into the game folder.

A single portable exe with the .NET runtime bundled — no installer, and no changes outside the files you'd expect a mod manager to touch.

![Screenshot](imgs/screenshot.png)

## Features

- **Category board**: one column per category. Drag mods between columns or reorder them, and drag whole columns to rearrange categories. Categories support custom colors, renaming, and deletion (deleting a category sends its mods back to "Uncategorized").
- **Load order = board order**: left to right, top to bottom determines the LML load order, written to `mods.xml` on save. The order is stored in the manager config, so it is identical after a restart.
- **Automatic backups and rollback**: `mods.xml` and any existing game files are backed up to `backups/` before being overwritten; disabling or uninstalling a mod rolls back the files it deployed.
- **Custom mod library**: point the mods folder at a library outside the game (e.g. `F:\Games\ModLibrary`). Enabled mods are deployed into the game's `lml` directory, keeping the game installation clean.
- **ASI management**: detects `.asi` files in the game root and ASI directories and toggles them by renaming `.asi` ↔ `.asi.disabled`. A mod folder containing both LML and ASI content is merged into a single "LML+ASI" entry with one checkbox.
- **Profiles**: save the current enabled set as a profile, then apply, overwrite, rename, or delete profiles at any time. Mods themselves are untouched.
- **Prerequisite checking**: namespace dependencies in the mod folders are detected automatically (e.g. PNA's `-1907-` folder maps to "Project New Austin: 1907"), and you can still mark prerequisites manually; a mod with a missing or disabled prerequisite is highlighted in red on the board with the missing item listed, so you don't find out in-game.
- **Optional components**: when a mod ships optional parts (quality presets, compatibility patches, etc.), tick them individually in the details panel; selections are remembered.
- **Conflict detection**: checks whether enabled mods contain files with the same path. The conflict count is shown on each mod, and "Check conflicts" lists the groups.
- **Search and sort**: search by name, author, or folder; re-sort the current category A–Z by name.
- **Light / dark themes and two languages**: switch themes instantly; the UI is available in English and Simplified Chinese.
- **Safe uninstall**: uninstalling a mod moves its files to a `trash/` folder next to the exe instead of deleting them, and rolls back what was deployed.

## How it works

1. **Scan**: reads the game folder (must contain `RDR2.exe`), the game's `lml` folder, and optionally a separate mod library. A folder containing `lml/install.xml` is treated as one LML mod; a `.asi` file is treated as an ASI mod.
2. **Arrange**: a mod's position on the category board determines its order. Categories are stored only in the manager config and are never written into game files.
3. **Save**: normalizes the order from the board, writes the LML load order to `lml/mods.xml` (aborting with an error if the write fails), renames ASI files according to their checkboxes, and copies enabled library mods into the game's `lml/<mod name>/`, recording them in `deploy_manifest.json` for later rollback.
4. **Protect**: backs up the original `mods.xml` and target files before every overwrite; if the game is running, warns you to quit first, since LML may rewrite `mods.xml` on exit and clobber what you just saved.

## Quick start

1. Download `RDR2 Mod Manager.exe` from Releases (a single self-contained file) and run it from any folder — for example, a dedicated manager folder outside the game directory.
2. Select the **game folder** (the one containing `RDR2.exe`). The app tries to locate an installed copy automatically.
3. Select the **mods folder**:
   - By default this is the game's `lml` folder;
   - or choose a separate mod library folder for centralized management and reuse across playthroughs.
   - For safety, the mods folder cannot be the game root or the `lml` folder directly under it.
4. On the board, tick mods to enable them, drag to organize categories and order.
5. Click **Save changes**. Once you see "Saved mods.xml and ASI state", it's live — launch the game.

> Prerequisites: Lenny's Mod Loader (LML) must be installed in the game, and ASI mods additionally require an ASI loader (e.g. ScriptHookRDR2 / dinput8). This tool only manages mods; it neither bundles nor installs these dependencies.

## Data and safety

All manager data lives next to the exe, so you can back it up or migrate it as a whole:

| File / folder | Purpose |
| --- | --- |
| `manager_config.json` | Folder settings, categories, profiles, ordering, theme, language |
| `backups/` | Backups of `mods.xml` and deployed files taken before overwriting |
| `deploy_manifest.json` | Records files deployed into the game folder, used for rollback on disable/uninstall |
| `trash/` | Staging area for uninstalled mods; safe to clear manually |

- Your mod source files are never deleted; uninstalling only moves them to `trash/`.
- Game files are backed up before modification and can be restored from `backups/`.
- Quit the game before saving; if it's running, the app asks for confirmation first.

## Building from source

Requirements: Windows 10/11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
# Regular build
dotnet build -c Release

# Package as a single self-contained exe (recommended)
dotnet publish Rdr2ModManager.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -o out
```

The output is `out/Rdr2ModManager.exe`, ready to rename and distribute. `rdr2-mod-manager/scripts/publish.sh` in this repo is a one-step publish script that copies the build over `RDR2 Mod Manager.exe` in the project root.

## Project structure

```
Rdr2ModManager.csproj        Project file (WPF / net10.0-windows)
App.xaml(.cs)                App entry point and theme setup
MainWindow.xaml(.cs)         Main UI: board, drag & drop, context menus
Theme.xaml                   Light and dark theme resources
DialogWindow.*               Shared styled dialogs
PrerequisitePickerWindow.cs  Prerequisite picker
Models/                      Data models (mods, categories, config)
ViewModels/                  Main view model and commands
Services/
  GameModService.cs          Scanning, mods.xml saving, ASI toggles, conflict checks
  DeploymentService.cs       Custom-library deployment, backups, rollback
  ConfigService.cs           Config read/write (manager_config.json next to the exe)
  ThemeService.cs            Theme switching
  Localization.cs            UI strings
Localization/                Strings.zh.xaml / Strings.en.xaml
Assets/app.ico               Application icon
imgs/screenshot.png          README screenshot
rdr2-mod-manager/            Developer skill docs (architecture, UI testing, publish script)
```

## FAQ

**No mods detected?**
Make sure the game folder contains `RDR2.exe`; an LML mod should live at `<mods folder>/<mod name>/lml/install.xml`; ASI mods go in the game root or an ASI directory. Both the game's `lml` content and a custom library are scanned.

**Saved, but nothing changed in-game?**
Confirm Lenny's Mod Loader is installed; ASI mods need an ASI loader; restart the game after saving. Some mods also require ScriptHook or extra prerequisites — check the mod's own description.

**Closing the window still prompts about unsaved changes?**
Changing the board layout counts as an unsaved change. After a successful "Save changes" the dot disappears, and closing no longer prompts.

**Where do uninstalled mods go?**
To the `trash/` folder next to the exe, grouped by timestamp. Delete it yourself once you're sure.

**Moving to a new PC or reinstalling?**
Copy the exe and `manager_config.json` to keep your settings; also copy `backups/` and `deploy_manifest.json` if you want to keep backups and rollback records.

**Why can't the mods folder be the game root?**
To prevent the whole game install from being scanned, deployed into, or uninstalled as if it were a mod library. Pick a separate folder, or use the default game `lml`.

## Disclaimer

This is an unofficial tool, not affiliated with Rockstar Games, Take-Two Interactive, or the developers of Lenny's Mod Loader. The repository contains no game or mod files. You need a legally owned copy of *Red Dead Redemption 2* to use it. Mods remain subject to their authors' terms; evaluate the risk to your saves and game yourself.

## License

Released under the [MIT License](LICENSE). Use, modify, and distribute freely (including commercially), as long as the copyright notice is kept.

## Acknowledgements

Thanks to Lenny's Mod Loader, ScriptHookRDR2, and all the authors in the RDR2 modding community who make this game so endlessly extensible.
