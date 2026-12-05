# Changelog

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
- One-file build: about 60 MB, .NET and the catalog built in, nothing to install first (D-010).
