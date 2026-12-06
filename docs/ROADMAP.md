# Roadmap

What comes next, in order, one or two steps at a time. Each step ships as its own commits, passes the Windows self-check, and is ticked here. A step is talked through before it starts if it's bigger than planned.

Built from the competitor comparison of 2026-12-06 (Ninite, UniGetUI, O&O ShutUp10++, Win11Debloat, winstall, WinUtil, ImmyBot/PDQ/Intune): take what users love, make it our own, keep what nobody else has (exact undo, business vs personal, licence flags, local only, public self-check).

## 0.3
- [x] **1. More apps, including the Microsoft Store.** Game launchers (Battle.net, Rockstar, Amazon Games, Roblox, Riot games by region, CurseForge, Playnite, Heroic, FACEIT, Medal), gaming gear (Logitech G HUB, Razer Synapse, Corsair iCUE, SteelSeries GG, MSI Afterburner), uninstallers (Revo Uninstaller, Bulk Crap Uninstaller), creative (Blender, paint.net), and Store-only apps through winget's `msstore` source (WhatsApp, Xbox, Netflix, iCloud, Messenger, Instagram, TikTok, Prime Video, Disney+).
- [x] **2. Setting ratings and AI controls.** Every Windows setting gets a rating (safe, use with care, expert) with a reason, like O&O ShutUp10++'s traffic lights. New: remove Recall, no Recall snapshots, Paint's AI features off, no automatic device companion apps.
- [x] **2b. Developer and AI apps.** Go, Rust, Java, Bun, Deno, PHP, Ruby, CMake, LLVM, GitHub CLI, WSL, Visual Studio, IntelliJ, PyCharm, Cursor, Windsurf, Zed, Neovim, Sublime, Android Studio, Unity, Godot, HeidiSQL, Bruno, Podman Desktop; a new AI group: ChatGPT, Claude, Claude Code, Codex CLI, Ollama, LM Studio, Jan, GPT4All, Perplexity Comet. 148 apps.
- [x] **3. Keep my settings.** At start, show which Forge settings Windows has put back (big updates do that) and re-apply them in one click. No background service.
- [x] **4. Remove built-in apps** (personal PCs only): Copilot app, Clipchamp, news, solitaire, maker apps. Undo = reinstall from the Store or winget.
- [x] **5. Updates list and search all of winget.** What's out of date, update the picked ones, skip a version (UniGetUI-style); search the whole winget list, not only the catalog.
- [x] **6. Copy as winget script.** (The offline Forge kit moved to 0.4: winget only installs from local files after a setting change, which needs its own design with undo.)
- [ ] **6b. Offline Forge kit (now 0.5):** read each winget manifest and run the saved installer with its silent switches, because winget install downloads again. A loadout as a PowerShell script for IT people (winstall-style); a folder of downloaded installers to set up many PCs fast (Ninite Pro-style).

## 0.4: Clean uninstall (our own, Revo-style) - done on `dev`, release after the hand test
Written from scratch (D-001). Revo Uninstaller's licence forbids reverse engineering, so its code is never opened or copied; we learn from what it *does*, from public Windows documentation, and from Bulk Crap Uninstaller's open-source code (Apache 2.0, legal to read).
- [x] **Pick an installed program** from Windows' own uninstall list (machine and user, 64- and 32-bit) and winget's list.
- [x] **Uninstall** with the program's own quiet uninstaller or winget; restore point first if asked.
- [x] **Leftover scan**, every find rated like the settings (safe, care, expert, with a reason): its install folder, matching folders in Program Files, ProgramData and AppData, Start menu and desktop shortcuts, its registry keys under Software\<publisher>, services and scheduled tasks it left. Only safe finds are pre-ticked.
- [x] **14-day rollback (owner's idea):** files move to `C:\ProgramData\BadcoolForge\Quarantine\<date> <program>`, registry keys are exported to a .reg file before they're removed. One click puts everything back. On day 15, the next Forge start deletes the quarantine for good. Before that the app shows the date and the space held, and offers **Delete now**. No hidden background task.
- [x] **Hard safety rules:** never Windows, System32, WinSxS, shared Microsoft or Common Files folders, other programs' folders, files in use, or network paths. Reinstall stays possible through winget.

## Also next
- [ ] **Quiet apps, ad-free:** turn off apps' own ads, update nags and promos (Adobe Reader, Java, Office and others) through their documented policies or settings files (Ninite Pro-style). Asked first, with undo.
- [ ] **Ad-blocking DNS (personal PCs only):** pick a public filtering DNS (for example AdGuard DNS or Mullvad's ad-block DNS), set as encrypted DNS (DNS over HTTPS) on every network adapter, with undo. Refused on domain-joined PCs and in business mode, because company networks need their own DNS. Shows what it can't block (YouTube and in-app ads served from the same servers as the content).
- [ ] **Ad blocker in browsers:** offer uBlock Origin (Firefox) and uBlock Origin Lite (Chrome, Edge) through the browsers' official extension policies, so the person can still turn it off.
- [ ] **Browser AI and promos off:** Edge and Chrome AI features and sidebars through their documented policies (Win11Debloat-style).
- [ ] **Start clean-up:** unpin promoted apps and hide Start recommendations, with undo.
- [x] **Resume after reboot:** if an installer restarts the PC, Forge opens again and carries on.
- [ ] **GitHub apps (Obtainium-style, expert):** add an app by its GitHub or Codeberg repository; Forge checks its releases, picks the right file (.msi, .exe or portable .zip) and installs it, then tracks updates. Rated red, never reviewed by Forge, each new repository confirmed by the person. Needs its own decision entry because it widens D-026. Komi Store (in the catalog since 0.5) already does the basic version, so Forge's own must be the safer one. Checks before install: GitHub's file fingerprint, GitHub's build attestation when the project publishes one, and the Windows signature (each shown, none faked as passed). Ideas from Obtainium's forks (ideas only, no code, D-001): a **Needs attention** list for apps whose updates broke (renamed repository, file no longer matches), **skip this version** without turning updates off, and **find the source** of apps already on the PC. Left out: download sites nobody vouches for (APKPure-style mirrors).
- [ ] **Expert sources:** Scoop and Chocolatey for developer loadouts only, rated red like expert settings (UniGetUI-style). npm and pip stay out: they're for code libraries, and their open registries see frequent malware.
- [ ] **Loadout gallery** on a Forge website: share a loadout by link (winstall-style).
- [ ] **Ledger:** see every PC Forge set up (with the owner's OK for any server; Septona-free).
- [x] **Unattended mode for IT (0.5, D-024):** `BadcoolForgeSetup.exe --loadout office.forge.json --run --yes` sets up a PC with no clicks and writes a report.
- [x] **Hand-over report (0.5, D-025)** for business PCs (what was installed, what was changed, what still needs a person).
- [ ] **Ctrl+K command bar.**
- [x] **No winget on the PC?** Offer to install it (Microsoft's App Installer) instead of stopping.
- [ ] **Greek and other languages**, light theme, screen-reader labels.
- [ ] **Code signing** (owner's decision and cost; removes the SmartScreen warning, protects updates).
- [ ] **A run by hand on Windows 11** before `main`.
- [ ] **Doctor** (its own app, from the ClientSetup plan D-029): diagnose and repair, sharing Forge's look and undo journal.
