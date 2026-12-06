# Badcool Forge Setup

Set up a Windows PC the fast way: pick who it's for, tick the apps, run. One window, keyboard first, and every Windows setting it changes can be undone exactly.

Part of **Badcool Forge**, a family of tools for people who set up and look after Windows PCs.

> **Status: 0.1.0 preview.** Built and self-tested on 2026-12-05. The window has **not run on a real Windows PC yet**. Use Test mode first, and only on a PC you can reset.

## What it does

1. **Who is this PC for?**
   - **Business PC:** business apps, with a warning on every app a company must pay for (for example TeamViewer, which is free only at home). Windows settings, OneDrive and Microsoft 365 stay the way IT set them. No debloat on company PCs.
   - **Personal PC:** personal apps and games, plus privacy and cleanup settings.
2. **Apps:** 420 apps in 17 groups (every ID checked against winget's own list), plus a search of all of winget, installed with Microsoft's own package manager, winget. Search with `/`, tick with `Space`. Apps already on the PC are marked.
3. **Windows settings** (personal PCs only): turn off the advertising ID, web results in Start, suggested-app installs and more. Each one shows whether it is a documented Microsoft policy or the same switch Windows Settings uses.
4. **Review and run:** see the exact list, then run it, or run it in **Test mode**, which installs nothing and changes nothing.
5. **Done:** a summary you can copy, and a log file.

## Why it's different

- **Exact undo.** Before Forge changes a setting it saves the old value. Undo puts back exactly what was there, even values that didn't exist before. Undo one setting or all of them, any time later.
- **A checked catalog.** Every app ID is checked against Microsoft's winget index (`tools/check_catalog.py`). Every app has a licence flag: free, free at home only, paid, or free tier with limits.
- **Business means business.** Company PCs never get debloat or privacy tweaks: they follow their IT's policies and keep OneDrive and Microsoft 365.
- **Only safe registry areas.** A setting can only write to Microsoft policy keys and a few known Explorer and Start keys. A catalog that tries anything else is refused before the window opens.
- **Never halfway.** Stop takes effect between items, never in the middle of an install. A failed setting rolls back what it already wrote.
- **Updates itself, on your click.** At start it asks GitHub's public release list whether a newer version exists (one HTTPS request; nothing about your PC is sent). Only main and minor versions (`vX.Y`) are offered; test builds (`vX.Y.Z`, Z > 0) never are. The download is checked against its SHA-256 before it replaces the app.
- **Loadouts.** Save your picks as a small `.forge.json` file and load them on the next PC, or start with `BadcoolForgeSetup.exe --loadout my-setup.forge.json`.
- **My apps.** Search all of winget (Ctrl+Enter) and press **+ My apps** to keep any app in your list. Loadouts carry them.
- **Unattended mode for IT.** `BadcoolForgeSetup.exe --loadout office.forge.json --run` starts by itself after a 10-second countdown anyone can stop with Esc. Add `--yes` to skip the countdown, `--test` for Test mode, `--exit` to close when done (exit code 0 ok, 1 something failed, 2 refused, 3 crash).
- **Hand-over report.** Every run writes a printable report: what was installed and changed, and what still needs a person. Open it from the Done page.
- **Extras on the run step:** a restore point before anything changes (personal PCs), and an optional "update every other app" (`winget upgrade --all`).
- **Local only.** Logs and the undo journal live in `C:\ProgramData\BadcoolForge\Setup`. Forge never writes to a network folder.

## Keyboard

| Key | Does |
|---|---|
| `Enter` | Next step (or Run) |
| `Alt+Left` | Back |
| `/` or `Ctrl+F` | Search apps |
| `Space` | Tick or untick the selected row |
| `B` / `P` | Business or Personal on the first screen |
| `Esc` | Clear the search |

## Requirements

- Windows 10 or 11, 64-bit, and an administrator account (it asks for admin when it starts).
- **winget** (Microsoft's App Installer, already on current Windows).
- Nothing else: the exe is one file (about 60 MB) with .NET and the app catalog built in. Put a `catalog` folder next to it to use your own lists instead.

## Build from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). It builds on Windows, Linux or macOS; it runs on Windows.

```
dotnet run --project tests/Forge.Tests        # self-tests, change nothing
dotnet publish src/Forge.Setup -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/portable
```

On Windows, `Run-Tests.cmd` and `Build.cmd` do the same. The app is `dist\portable\BadcoolForgeSetup.exe`, one file that runs on any Windows 10/11 PC.

Check the catalog against winget (Python 3, no extra packages):

```
curl -L -o source.msix https://cdn.winget.microsoft.com/cache/source.msix
python3 -I tools/check_catalog.py source.msix catalog/apps.json
```

## Project layout

| Folder | What's in it |
|---|---|
| `catalog/` | `apps.json` (the apps) and `tweaks.json` (the Windows settings). Plain JSON anyone can read. |
| `src/Forge.Core/` | The logic: catalog, winget, settings with undo, the run order. No Windows-only code, so it's tested on any OS. |
| `src/Forge.Setup/` | The WPF window and the Windows-only parts (registry, starting winget). |
| `tests/Forge.Tests/` | Self-tests with their own `Check` function. |
| `tools/` | `check_catalog.py`. |
| `docs/DECISIONS.md` | Why things are the way they are. |

## Licence

[Functional Source License 1.1, Apache 2.0 future licence](LICENSE.md) (FSL-1.1-ALv2). In short: you may read, use, change and share this code for any purpose **except** offering a product or service that competes with Badcool Forge. Two years after each version is released, that version also becomes available under the Apache License 2.0. The licence text is what counts, not this summary.

Copyright 2026 Badcool Forge.
