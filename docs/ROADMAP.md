# Roadmap

What comes next, in order, one or two steps at a time. Each step ships as its own commits, passes the Windows self-check, and is ticked here. A step is talked through before it starts if it's bigger than planned.

Built from the competitor comparison of 2026-12-06 (Ninite, UniGetUI, O&O ShutUp10++, Win11Debloat, winstall, WinUtil, ImmyBot/PDQ/Intune): take what users love, make it our own, keep what nobody else has (exact undo, business vs personal, licence flags, local only, public self-check).

## 0.3
- [x] **1. More apps, including the Microsoft Store.** Game launchers (Battle.net, Rockstar, Amazon Games, Roblox, Riot games by region, CurseForge, Playnite, Heroic, FACEIT, Medal), gaming gear (Logitech G HUB, Razer Synapse, Corsair iCUE, SteelSeries GG, MSI Afterburner), uninstallers (Revo Uninstaller, Bulk Crap Uninstaller), creative (Blender, paint.net), and Store-only apps through winget's `msstore` source (WhatsApp, Xbox, Netflix, iCloud, Messenger, Instagram, TikTok, Prime Video, Disney+).
- [x] **2. Setting ratings and AI controls.** Every Windows setting gets a rating (safe, use with care, expert) with a reason, like O&O ShutUp10++'s traffic lights. New: remove Recall, no Recall snapshots, Paint's AI features off, no automatic device companion apps.
- [ ] **3. Keep my settings.** At start, show which Forge settings Windows has put back (big updates do that) and re-apply them in one click. No background service.
- [ ] **4. Remove built-in apps** (personal PCs only): Copilot app, Clipchamp, news, solitaire, maker apps. Undo = reinstall from the Store or winget.
- [ ] **5. Updates page and search all of winget.** What's out of date, update the picked ones, skip a version (UniGetUI-style); search the whole winget list, not only the catalog.
- [ ] **6. Copy as winget script, and an offline Forge kit.** A loadout as a PowerShell script for IT people (winstall-style); a folder of downloaded installers to set up many PCs fast (Ninite Pro-style).

## 0.4 and later
- [ ] **Clean uninstall** (Revo Uninstaller-style, our own): uninstall with winget, then find leftovers (folders, registry keys, shortcuts) and move them to a quarantine folder instead of deleting them, so even this has an undo. Revo itself stays available in the catalog; its code can't be part of Forge.
- [ ] **Hand-over report** for business PCs.
- [ ] **Ctrl+K command bar.**
- [ ] **Code signing** (owner's decision and cost).
- [ ] **A run by hand on Windows 11** before `main`.
