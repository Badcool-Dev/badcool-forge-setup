# Changelog

## 0.5.0 (in progress, on `dev`)
- A new profile picker, collapsible activity log, clearer step navigation and higher contrast. Filter to selected apps, clear empty searches and review the live count before running.
- [#1](https://github.com/Badcool-Dev/badcool-forge-setup/issues/1) checks required WinGet sources before setup and offers one optional refresh for missing or unreadable source data. Source failures now stop further installations and upgrades. Failed inventory exports have separate log entries.
- Review shows the step count and active task. Successful steps advance the progress bar. Stopped runs no longer count as clean completions, and the presence of an older version cannot hide a failed upgrade.
- **Fixes from the first real runs on Windows 11** (D-027): an App Installer (winget) update now runs after every other app, and when Windows can't start winget Forge waits and tries again (3 s, then 10 s), so the app after winget's own update no longer fails. A setting Windows protects (like Widgets on current Windows 11) now says so and where to change it by hand, instead of "unauthorized operation". Update rows no longer show the old version in the name ("Linkus Desktop Client 1.17.4"). Hand-over reports have seconds in their file name, so two runs in the same minute no longer share one report file.
- **420 apps in 17 groups** (was 148): 272 more, every winget ID checked against a fresh winget index. New groups **Networking** (Tailscale, ZeroTier, Advanced IP Scanner, Nmap, Cyberduck, OpenVPN) and **Education** (Anki, GeoGebra, Stellarium, Scratch, Kiwix). More browsers (Floorp, Zen, Mullvad, Tor, Opera GX), Discord clients (Vesktop, marked "use at your own risk": Discord's terms forbid modified clients), JetBrains IDEs, databases, cloud CLIs, terminals, password managers and VPNs, Minecraft launchers, emulators (bring your own games), mod managers, RGB and peripheral apps, more runtimes. Not in winget, so left out: RustDesk, FileZilla, DaVinci Resolve, VMware Workstation, NVIDIA App, Samsung Magician.
- **My apps** (D-026): **+ My apps** on any winget search result keeps it in your list on every start (marked Not reviewed by Forge); **Remove** takes it off. Loadouts carry your apps to other PCs. No raw download links: winget's checked installers only.
- **Unattended mode for IT** (D-024): `BadcoolForgeSetup.exe --loadout office.forge.json --run` starts by itself after a 10-second countdown (Esc stops it); `--yes` skips the countdown, `--test` runs in Test mode, `--exit` closes when done with exit code 0 (ok), 1 (something failed), 2 (refused) or 3 (crash). Wrong options are refused, never guessed.
- **Komi Store** in the catalog (Utilities, personal only): an open-source store for apps published on GitHub and Codeberg, marked as not reviewing what it installs.
- **Hand-over report** (D-025): every run writes a printable HTML report (every item, its result, and a "Still needs a person" list) to `C:\ProgramData\BadcoolForge\Setup\Reports`; **Open report** on the Done page.
- The Windows self-check now also runs an unattended Test-mode run and a refused one, and saves the reports with the screenshots.

## 0.4.0 - 2026-12-06 (on `dev`, not released yet: waiting for the hand test in docs/TESTING-ON-WINDOWS.md)
- **Clean uninstall** (D-022): uninstall any program, then rated leftovers (folders, shortcuts, registry keys) move to a **14-day quarantine** with Restore; deleted for good on the first start after day 14, or with Delete now. Hard blocks keep Windows, Microsoft, Common Files and profiles safe.
- **Resume after restart** (D-023): an unfinished run comes back on the run step at the next sign-in and carries on by itself after a 10-second countdown (Esc or a click stops it).
- **Install winget** chip when winget is missing (from aka.ms/getwinget, after you confirm).
- Empty quarantine and "nothing left behind" now show a finished page (shield badge and a short explanation) instead of a blank list.
- `docs/TESTING-ON-WINDOWS.md`: the hand-test checklist for a real Windows 11 PC, block by block.
- Releases now include **screenshots of every page** from the release build's own Windows self-check (`ForgeSetup-<version>-screenshots.zip`), and the release stops if that self-check fails.

## 0.3.0 - 2026-12-06
- **113 apps** (was 82): Battle.net, Rockstar, Amazon Games, Roblox, VALORANT and League of Legends (EU), CurseForge, Playnite, Heroic, FACEIT, Medal; gaming gear (Logitech G HUB, Razer Synapse 4, Corsair iCUE 5, SteelSeries GG, MSI Afterburner); Revo Uninstaller and Bulk Crap Uninstaller; Blender, paint.net, iTunes; Parsec under Remote help.
- **Developer and AI apps:** 26 developer languages and tools (Go, Rust, Java, Bun, Deno, PHP, Ruby, Visual Studio, IntelliJ, PyCharm, Cursor, Zed, Android Studio, Unity, Godot...) and a new AI group (ChatGPT, Claude, Claude Code, Codex CLI, Ollama, LM Studio, Jan, GPT4All, Perplexity Comet). 148 apps in 15 groups.
- **Microsoft Store apps** through winget (D-017): WhatsApp, Xbox, Netflix, iCloud, Messenger, Instagram, TikTok, Prime Video, Disney+. They carry a Store badge.
- **Ratings on every Windows setting** (D-018): safe, use with care, or expert, with the reason shown for anything not safe; Recommended only picks safe ones.
- **AI controls:** no Recall snapshots, remove Recall, Paint's AI features off; plus no automatic device companion apps. 18 settings in all.
- **Keep my settings** (D-019): a yellow chip when settings Forge applied were changed back (for example by a big Windows update); one click ticks just those, Forge it puts them back.
- **Remove built-in apps** (D-020, personal PCs): Clipchamp, News, Weather, Solitaire, To Do, Feedback Hub, Power Automate, the Copilot app, Get Help, new Outlook; only those found on the PC, rated, with Reinstall from the Store as undo. New "Built-in apps" tab on the Windows settings step.
- **Search all of winget** (Ctrl+Enter), results marked Not reviewed by Forge; **Check for updates** with per-version **Skip**; **Copy as script** for the ticked apps (D-021).
- Apps page tidied: search, Check for updates and a More menu (tick recommended, untick all, copy as script, loadouts) on one row; categories on one scrolling line.
- `docs/ROADMAP.md`: the step list from the competitor comparison.

## 0.2.0 - 2026-12-06 (on `dev`)
- **In-app updates** (D-012): checks GitHub's releases at start, offers only newer MAJOR.MINOR versions (never test builds or pre-releases), downloads on your click, checks SHA-256, swaps and restarts.
- **Loadouts** (D-013): Save and Load on the apps step, `--loadout file.forge.json` at start.
- **Forged look and feel** (D-014): run rows heat up (cold steel, glowing, forged, red), finished items throw sparks, screens slide in, ticks squeeze when pressed, a clean run stamps the medallion with your time and personal best plus a short anvil note (switch in the bottom bar), steel initial tiles for apps, shortcut hints fade once learned, ember window border on Windows 11. All motion follows Windows' "Show animations".
- **Run extras** (D-016): restore point first (personal PCs with settings picked), optional `winget upgrade --all`.

## 0.1.0 - 2026-12-05 (preview, on `dev`)
First public version. **Built and self-tested on Linux; the window has not run on Windows yet.**
- Five-step wizard: who the PC is for (Business or Personal), apps, Windows settings, review and run, done. PC strip on top, activity log on the right, Forge dark theme with an ember accent, dark title bar.
- 82 apps in 13 groups, every winget ID checked against Microsoft's winget index; licence flag on every app; recommended sets per mode; already-installed apps detected with one `winget export`.
- 14 Windows settings for personal PCs (privacy, Start and search, File Explorer, taskbar), each with exact undo, one at a time or all at once.
- Test mode: shows what would happen, installs and changes nothing.
- Keyboard: Enter, Alt+Left, `/` or Ctrl+F, Space, B and P, Esc.
- Logs and undo journal in `C:\ProgramData\BadcoolForge\Setup`, local only.
- 65 self-tests (`tests/Forge.Tests`), `tools/check_catalog.py`.
- Licence FSL-1.1-ALv2. Decisions D-001 to D-010.
- Self-check: `BadcoolForgeSetup.exe --selfcheck <folder>` drives the real window, screenshots every screen in both modes, does a real run (3 apps, 3 settings), checks them, undoes the settings and writes report.md. GitHub Actions runs it on a fresh Windows Server 2025 machine on every push (D-011).
- Forged look: molten-metal accent (gradient buttons, ticks, progress bar, current step), anvil mark, BADCOOL FORGE label, molten line under the PC strip, faint forge glow, icons on the mode cards, a finish medallion. Wording: Run is now Forge it, the run step says Forging..., a clean finish says Forged.
- Fixed: the app count under Choose apps no longer wraps under the Recommended and None buttons (they moved next to the search box).
- Fixed: after a test run the rail kept showing the old Done result on the review screen; long setting names cut off their App/Setting label.
- Fixed: the test-run finish title was cut off; Recommended and Undo all squeezed the Windows settings title; long app and setting names ran under their badges.
- One-file build: about 60 MB, .NET and the catalog built in, nothing to install first (D-010).
