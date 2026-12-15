# Testing on Windows: the checklist

Run this by hand on **your own Windows 11 PC** (not a company laptop) before every release that goes to `main` or to users. Go top to bottom; each block builds on the one before. Tick a box only when you saw it happen. Write down anything odd (a screenshot is best) and the time, so the log can be matched.

Logs are in `C:\ProgramData\BadcoolForge\Setup\Logs`. Send the newest log with any problem.

**Time:** about 60-90 minutes for the whole list. Blocks A-D alone take about 20 minutes.

## A. Start (5 min)
- [ ] A1. Download `BadcoolForgeSetup.exe` and the `SHA256SUMS` file from the release page. Optional: `Get-FileHash .\BadcoolForgeSetup.exe` matches the sum.
- [ ] A2. Double-click it. SmartScreen warns (no code signing yet): More info, Run anyway. Note how scary it looks.
- [ ] A3. Windows asks for admin: Yes. The window opens in under 5 seconds, dark title bar, ember border.
- [ ] A4. The top strip shows your PC name, Windows version, your user, the winget version and free disk space.
- [ ] A5. If a newer version exists on GitHub, an update chip shows (only for a newer MAJOR.MINOR).

## B. Business mode, Test mode only (10 min)
- [ ] B1. Pick **Business**. The Apps step shows no games and no AI toys; the Windows settings step says it changes nothing on business PCs.
- [ ] B2. Recommended ticks a sensible office set. Each app shows its licence (free, personal only, paid, depends).
- [ ] B3. Type `/` and search "chrome": the list filters. Esc clears it.
- [ ] B4. On Review and run, tick **Test mode**, press Forge it. Every row says what it *would* do. Afterwards check Apps & features: nothing new is installed.

## C. Personal mode, Test mode (10 min)
- [ ] C1. Back to the first step, pick **Personal**. Games, Developer and AI groups appear.
- [ ] C2. Windows settings: every setting shows a rating (safe, care, expert) and the reason for anything not safe. Recommended only ticks safe ones.
- [ ] C3. Built-in apps tab: only apps really on your PC are listed (Clipchamp, News, Copilot...), each rated.
- [ ] C4. Test mode run again: nothing installed, nothing changed, nothing removed.

## D. A real run (15 min)
- [ ] D1. Untick Test mode. Pick 3 small apps you don't have (for example 7-Zip, VLC, Notepad++), 3 safe settings, and **Make a restore point first**.
- [ ] D2. Forge it. Rows heat up one by one, sparks on each finished item. Stop is only possible between items.
- [ ] D3. Done page: the medallion with your time. The anvil sound plays (switch at the bottom).
- [ ] D4. The 3 apps are in the Start menu and open. The 3 settings really changed (for example file name extensions show in Explorer).
- [ ] D5. System Restore (`rstrui`) shows a restore point made by Forge.
- [ ] D6. **Undo all**: the 3 settings go back exactly as they were.

## E. Keep my settings (5 min)
- [ ] E1. Apply one setting with Forge again, then change it back by hand in Windows Settings.
- [ ] E2. Close and reopen Forge: a yellow chip says a setting was changed back. One click ticks it; Forge it puts it back.

## F. Apps tools (10 min)
- [ ] F1. Ctrl+Enter in search: results from all of winget, marked "Not reviewed by Forge".
- [ ] F2. **Check for updates**: lists outdated apps. Skip one version: it stays hidden on the next check.
- [ ] F3. More menu, **Copy as script**: paste into Notepad, it's a readable winget script.
- [ ] F4. Save a loadout, untick everything, Load it: the same ticks come back.
- [ ] F5. One Microsoft Store app (for example WhatsApp) installs and shows the Store badge.

## G. Remove a built-in app (5 min, personal PC)
- [ ] G1. Remove one you don't use (for example Solitaire). It's gone from Start.
- [ ] G2. Reinstall it from the Store with Forge's undo. It's back.

## H. Clean uninstall and quarantine (10 min)
- [ ] H1. Clean uninstall: the list shows your programs (machine and user, 64 and 32 bit).
- [ ] H2. Uninstall Notepad++ from step D. Its own uninstaller runs quietly.
- [ ] H3. Leftovers are listed and rated; only safe ones are ticked. **Nothing from Windows, Microsoft or another program is in the list.** (Report anything that is.)
- [ ] H4. Move to quarantine. The Quarantine tab shows it with the date it will be deleted (14 days) and the space used.
- [ ] H5. Restore: the folder is back where it was. Quarantine shows the empty page.
- [ ] H6. Optional: quarantine something again and use **Delete now**.

## I. Resume after a restart (10 min) - the most important one for 0.4
- [ ] I1. Tick 4-5 apps (some bigger ones, so there's time). Forge it, real run.
- [ ] I2. While the 2nd or 3rd app installs, **restart Windows** (Start, Power, Restart).
- [ ] I3. Sign in. Forge opens by itself (admin prompt first), on Review and run, with the "Resumed after restart" chip and only the unfinished items.
- [ ] I4. "Carrying on in 10 s" counts down and the run starts by itself. Finished items are not installed twice.
- [ ] I5. Repeat, but press **Esc** during the countdown: it stops and waits for Forge it.
- [ ] I6. After a run that ends normally, restart again: Forge does **not** open by itself.

## J. No winget (only if you have a spare PC or VM)
- [ ] J1. On a PC without winget, the "Install winget" chip shows; it asks first, then installs App Installer.

## WinGet source checks for issue #1

Use a disposable Windows 11 VM. Select only 7-Zip, leave **Also update every other app** off and start with a clean snapshot. Never damage or reset a working source to induce a failure.

- [ ] Preview the plan in Test mode. Verify the run contains no new source probe or refresh.
- [ ] Run with working WinGet. The source check precedes the install and the counter reaches 1 / 1. Check the report.
- [ ] On a VM with the reported missing data or failed source open, check the exact source, code and command in the dialog. Press Enter to verify the default is No. Verify one failed check, a skipped app and no new restore point, changes or resume registration.
- [ ] Repeat and accept one refresh. Check for a second lookup before any installer. A failed refresh or recheck must block setup without a second prompt.
- [ ] Press Stop during a slow check. Verify no installer starts, the report records the stop and the app does not celebrate success.
- [ ] On the affected VM, run a one-app loadout with `--run --yes --exit`. Verify exit code 1, no prompt or source update, and the same problem in the activity log and report.
- [ ] Save the results separately for each run. Mark any unavailable VM condition as untested.

## K. General feel (5 min)
- [ ] K1. Keyboard only: Enter next, Alt+Left back, Space ticks, `/` search, Esc.
- [ ] K2. Resize the window small and large; nothing is cut off. Try 125% and 150% Windows scaling.
- [ ] K3. Turn off Windows' "Animation effects": Forge stops animating.
- [ ] K4. Write down the 3 things that felt slow, ugly or confusing. That list drives the redesign.

## What GitHub's Windows self-check already covers (every push)
The self-check runs the real window on a fresh Windows Server 2025 machine and saves a screenshot of every page. It checks: start and catalog, winget, update check, business and personal pages, loadout save and load, search all of winget, update list, built-in apps list, Test mode changes nothing, restore point handled, a real run of 3 apps and 3 settings, the undo journal, Keep my settings, Undo all, the installed programs list, a real uninstall with leftovers and quarantine and Restore, and the resume countdown and its cancel.

**What only you can check** (the self-check can't): SmartScreen and the admin prompt, Windows 11-only parts (Recall, Copilot, most built-in apps, Store apps), a real restore point (Server has no System Restore), a real restart and resume, the in-app update download and swap, sound, how it looks and feels, scaling, and how a real PC with years of programs behaves.
