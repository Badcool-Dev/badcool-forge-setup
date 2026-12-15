# Decisions

Why Badcool Forge Setup is the way it is. One entry per choice, newest at the bottom. Add the next D-number in the same commit as the change it explains.

### D-001 · Fresh code, nothing copied (2026-12-05)
- **Decision:** everything in this repo is written new for Badcool Forge. No code or text comes from the owner's earlier work tool (built for an employer, whose permission is not in hand) or from other projects such as Chris Titus Tech's WinUtil (MIT). Other tools are used only as ideas: what people need, not how they did it.
- **Why:** clean ownership. Ideas can't be owned; code and wording can. Copying nothing also means no third-party notices are needed.
- **How to keep it:** when a feature is inspired by another tool, write it from Microsoft's documentation and our own tests, without the other code open.

### D-002 · Licence: FSL-1.1-ALv2 (2026-12-05)
- **Decision:** the Functional Source License 1.1 with Apache 2.0 as the future licence. The code is public and free to use, except to build a competing product; each version becomes Apache 2.0 two years after its release.
- **Why:** the owner wants the repo public (so people can see how long Forge has existed) and wants to earn a living from Forge later. MIT can't be taken back once released; FSL keeps the door open to paid team features while staying readable and honest about it.
- **Revisit when:** contributors ask for a different licence, or the paid edition's shape is clear.

### D-003 · C# on .NET 10 with WPF (2026-12-05)
- **Decision:** C#, .NET 10 (long-term support until November 2028), WPF window. Logic lives in `Forge.Core` (no Windows-only code), the window and Windows-only parts in `Forge.Setup`.
- **Why:** C# is Microsoft's own language for Windows apps: native windows, direct registry and process access, and the official winget library later if needed. Rust's Windows desktop windows are immature and it is much harder to learn; Java needs its own runtime and looks foreign on Windows. .NET 8 was not used because its support ended in November 2026.
- **Consequence:** the app needs the .NET 10 Desktop Runtime (free, via winget). A self-contained build is possible later at about 150 MB.

### D-004 · Business or Personal first; settings only on personal PCs (2026-12-05)
- **Decision:** the first screen asks who the PC is for. Business mode shows business apps with licence warnings and never changes Windows settings. Personal mode adds personal apps, games and the Windows settings step.
- **Why:** the owner's point: company PCs live in Microsoft's world (OneDrive, Microsoft 365, IT's policies), so debloat and tracker tweaks are of no use there and can break support. Home users are the ones who want them.
- **Enforced:** the tweak catalog is refused if any tweak lists business mode (self-test).

### D-005 · Our own catalog, checked against winget, with a licence flag (2026-12-05)
- **Decision:** `catalog/apps.json` is written by us: our own one-line descriptions, categories, recommended sets per mode, and a licence flag (free, personal-only, paid, depends). Every winget ID is checked against Microsoft's winget index with `tools/check_catalog.py` before release. Apps not in the winget community source (RustDesk, FortiClient VPN, NVIDIA app on 2026-12-05) are left out rather than guessed.
- **Why:** a wrong ID installs the wrong thing or nothing. The licence flag is something businesses need and other free tools don't show.

### D-006 · Every setting can be undone exactly; only safe registry areas (2026-12-05)
- **Decision:** before a setting is written, the old value (or its absence) is saved in `undo-journal.json`. Undo restores exactly that, and the first saved state wins if a setting is applied twice. A failed write rolls back what was already written. Values of an unexpected type are never touched. Tweaks may only write under `SOFTWARE\Policies\Microsoft\...` (documented policies, machine or user) and a short list of known Explorer, Start and language keys for the current user.
- **Why:** tools that "debloat" with no way back are the main reason people fear them. Exact undo is a feature competitors don't offer.
- **Known limit:** per-user settings go to the account running Forge Setup. If a standard user elevates with a different admin account, those settings land on the admin account; the window shows which account it is.

### D-007 · Local only (2026-12-05)
- **Decision:** Forge writes only to local disks: logs and the journal in `C:\ProgramData\BadcoolForge\Setup`. Every file write goes through `LocalPath.Require`, which refuses network and relative paths and any drive that isn't fixed or removable.
- **Why:** carried over as a principle from the owner's earlier tool: a setup tool should never be able to damage a server.

### D-008 · Public commits use the Badcool-Dev name (2026-12-05)
- **Decision:** commits in this public repo are authored as `Badcool-Dev` with GitHub's noreply email, not the owner's real name.
- **Why:** privacy. The owner can change this before any push if they want their name on it.

### D-009 · Stop never kills an installer (2026-12-05)
- **Decision:** Stop takes effect between items. A running winget install always finishes.
- **Why:** killing an installer halfway can leave an app broken and hard to remove.

### D-010 · One self-contained exe, catalog built in (2026-12-05, replaces the runtime part of D-003)
- **Decision:** the release is one `BadcoolForgeSetup.exe` (about 60 MB, compressed) with .NET 10 and both catalog files built in. A `catalog` folder next to the exe overrides the built-in lists.
- **Why:** the owner wanted a simple, quick app that comes with everything. A technician copies one file and runs it; no runtime download on a fresh PC. The override keeps lists updatable without a rebuild.
- **Cost:** about 60 MB instead of 0.3 MB.

### D-011 · Real tests on GitHub's free Windows machines (2026-12-05)
- **Decision:** `.github/workflows/selfcheck.yml` runs on every push to `dev` and `main`: self-tests, the one-file build, winget installed with Microsoft's `Repair-WinGetPackageManager`, then `--selfcheck`, which really installs 7-Zip, Notepad++ and VLC, applies 3 settings, checks them, and undoes the settings. Screenshots, report and log are kept for 14 days.
- **Why:** the owner has no spare RAM for a local VM, and paid cloud trials need a card and can leave a bill. Standard GitHub runners are free and unlimited for public repos, and each run is a clean, throwaway PC, so real installs are safe.
- **Limits:** the runner is Windows Server 2025, not Windows 11 (Widgets, taskbar alignment and some consumer features differ), and nobody sees the window live, only screenshots. A Windows 11 run by hand is still needed before `main`.
- **Never** run `--selfcheck` on a real PC: it installs and changes things without asking.

### D-012 · Versions are MAJOR.MINOR.PATCH; the updater only looks at MAJOR.MINOR (2026-12-06)
- **Decision (owner):** MAJOR = a main release, MINOR = fixes and improvements, PATCH = test builds and tiny updates. Tags are `vX.Y.Z`. The in-app updater compares only MAJOR.MINOR, so 0.2.7 is never offered to someone on 0.2.0, but 0.3.0 is.
- **Belt and braces:** PATCH builds (Z > 0) are published as GitHub **pre-releases**, and the updater also ignores pre-releases, drafts and releases without `BadcoolForgeSetup.exe`.
- **How it updates:** on start it asks GitHub's release list (one HTTPS request to api.github.com, nothing about the PC is sent). If there's a newer feature release, a chip offers it. Clicking downloads the exe from the GitHub release, checks its SHA-256 against GitHub's own digest (or the release's SHA256SUMS.txt), swaps the file and restarts. Nothing downloads without a click.
- **Limit:** both the exe and its checksum come from the same GitHub account, so the check catches broken or tampered downloads, not a stolen account. Code signing would close that gap (not done yet).

### D-013 · Loadouts: picks saved as a small readable file (2026-12-06)
- **Decision:** `*.forge.json` holds a name, the mode, app IDs and setting IDs. Save and Load buttons on the apps step, or `BadcoolForgeSetup.exe --loadout file.forge.json`. Unknown IDs are skipped and listed; a business loadout can never carry Windows settings.
- **Why:** set up the tenth PC like the first in seconds, and share setups. It's the base for paid team kits later.

### D-016 · Optional restore point and "update every other app" (2026-12-06)
- **Decision:** two ticks on the run step. **Restore point** (personal mode, when settings are picked; on by default) asks Windows for one before anything changes; if Windows can't (System Restore off, one already made today), the run goes on, because every Forge setting has its own exact undo. **Update every other app** (off by default) runs `winget upgrade --all` after the installs.

### D-014 · Delight, never manipulation (2026-12-06)
- **Decision:** Forge feels good the way the best Apple apps do: every action answers right away, motion follows one rhythm, finished work is rewarded. Its own language is **metal heat**: run rows are billets, cold steel while waiting, glowing while working, forged (molten dot, ember edge) when done, red when failed. Finished items throw sparks; a clean real run stamps a molten medallion, says how long it took against your personal best, and rings a short anvil note (made in code, own switch in the bottom bar). Apps get steel tiles with their initials instead of third-party logos. Shortcut hints fade once you've used each one three times.
- **Rules:** all motion follows Windows' "Show animations" setting; three speeds only (140, 220, 380 ms) and one ease-out curve. **No dark patterns:** no nags, no fake urgency, no streaks, no hidden costs, no tracking. Personal bests and shortcut counts stay in `stats.json` on the PC.
- **Why:** the owner wants an app people love to use and come back to. Earned delight builds that; manipulation burns trust, which a tool that changes people's PCs can't afford.

### D-015 · No Mica or custom title bar yet (2026-12-06)
- **Decision:** keep Windows' own title bar, coloured to match (dark, caption #0E0F11, ember window border and light title text on Windows 11). No Mica backdrop and no hand-drawn title bar for now.
- **Why:** with Forge's near-black theme, Mica barely shows. A hand-drawn title bar loses Windows 11's snap-layout menu and window behaviours unless a lot of window code is rewritten. Not worth it before 1.0.
- **Revisit when:** a light theme arrives, or the window chrome becomes the next most visible gap.

### D-017 · Microsoft Store apps through winget's msstore source (2026-12-06)
- **Decision:** a catalog app can say `"source": "msstore"` with a Store product ID (12 capitals and digits, like `9NKSQGP7F2NH`). Forge installs it with `winget install --id <ID> --exact --source msstore ...`. Installed-app detection reads every source. Store IDs are checked by hand on `apps.microsoft.com/detail/<ID>` before they go in; `check_catalog.py` checks their shape.
- **Why:** many apps people want are only in the Store (WhatsApp, Xbox, Netflix, iCloud, Instagram, TikTok, Prime Video, Disney+). winget installs them without the Store window.
- **Limits:** Windows Server and some LTSC/education images have no Store, so these installs fail there (the row says why). The official Minecraft Launcher was left out: its old Store ID now points to Game Pass.
- **Riot games:** winget has one package per game per region, so the catalog carries VALORANT (Europe) and League of Legends (EU West); other regions are separate packages.

### D-018 · Every Windows setting carries a rating; AI controls only through documented policies (2026-12-06)
- **Decision:** each setting is **safe** (green), **use with care** (amber) or **expert** (red). Anything not safe must say why, in the list, in plain words, and can't be pre-ticked by Recommended. New settings: no Recall snapshots (`DisableAIDataAnalysis`, safe, recommended), remove Recall (`AllowRecallEnablement = 0`, care: needs a restart, deletes snapshots), Paint's AI features off (`DisableCocreator`, `DisableGenerativeFill`, `DisableImageCreator`), no automatic device companion apps (`PreventDeviceMetadataFromNetwork`, care: devices may show plain icons). Windows' own policy tree `Software\Microsoft\Windows\CurrentVersion\Policies\` joins the allowed registry areas (Paint's policies live there); everything else stays blocked.
- **Why:** O&O ShutUp10++ users love the traffic lights; ours also explain the side effect. Microsoft's old "Turn off Windows Copilot" policy is deprecated and doesn't touch the new Copilot app, so Forge doesn't offer it; removing the Copilot app is roadmap step 4.

### D-019 · Keep my settings: noticed at start, put back only on your click (2026-12-06)
- **Decision:** at start (and after every run or undo) Forge compares each setting in its undo journal with the registry. If one isn't set any more, a yellow chip says "N settings changed back". Clicking it switches to personal mode, ticks just those settings, marks them "Changed since Forge set it", and goes to the settings step; Forge it puts them back. Re-applying keeps the very first saved value, so Undo still returns to how the PC was before Forge.
- **Why:** big Windows updates reset privacy settings (O&O ShutUp10++ charges for automatic re-applying). Forge doesn't run in the background (D-014), and it never re-applies silently: Windows, IT or the person may have had a reason.

### D-020 · Remove built-in apps: only what's on the PC, only for this account, Reinstall as undo (2026-12-06)
- **Decision:** `catalog/bloat.json` lists 10 built-in apps (Clipchamp, News, Weather, Solitaire, To Do, Feedback Hub, Power Automate, the Copilot app, Get Help, the new Outlook), each with its package name, a Store ID for reinstalling (checked on apps.microsoft.com), and a safe or care rating. Personal PCs only. Forge lists what `Get-AppxPackage` finds and only shows those, removes them with `Remove-AppxPackage` for the current account, records each in the undo journal, and offers **Reinstall** (winget from the Store) afterwards.
- **Why:** Win11Debloat-style clean-up, but with an undo and without guesses: a wrong package name simply never shows up. Package names are checked (letters, digits and dots only) before they reach PowerShell, so no wildcard or command can slip in.
- **Not done:** removing apps for every user or from the Windows image (`Remove-AppxProvisionedPackage`). That can't be undone the same way; revisit with unattended mode.

### D-021 · Search all of winget, an Updates list with Skip, Copy as script (2026-12-06)
- **Decision:** on the apps step, **Search all of winget** (button under the search box, or Ctrl+Enter) runs `winget search` and adds up to 40 results not already listed, marked **Not reviewed by Forge** (no licence check). **Check for updates** runs `winget upgrade` and lists apps with a newer version; ticked ones are updated with `winget upgrade --id`, and **Skip** hides that exact version (kept in stats.json; a newer one shows again). **Copy as script** puts the ticked apps on the clipboard as a PowerShell script; settings appear only as comments, because their exact undo lives in Forge.
- **How the output is read:** winget only prints text tables, so Forge reads the header's column positions and drops any row whose ID winget cut short (ends in …) instead of guessing. IDs are validated before they're used or written into a script.
- **Not reviewed means not reviewed:** search results never get a licence badge they haven't earned, and loadouts only save catalog apps.

### D-022 · Clean uninstall with a 14-day quarantine (2026-12-06)
- **Decision:** a Clean uninstall tool (rail, bottom) lists Windows' own installed programs, runs the quiet uninstaller (or `msiexec /x {code} /qn` for MSI, or the program's own uninstaller), waits until Windows no longer lists it, then finds leftovers: its install folder, matching folders in Program Files, ProgramData and AppData, Start menu and desktop shortcuts, registry keys under Software\<name> or Software\<publisher>\<name>, and its own uninstall entry. Program files and shortcuts are rated safe (ticked); personal data and registry settings are rated care (not ticked).
- **14-day rollback (owner's idea):** picked leftovers move to `C:\ProgramData\BadcoolForge\Quarantine\<date> <program>`; registry keys are exported with `reg.exe` before deletion. Restore puts everything back. The first start after 14 days deletes the batch for good; "Delete now" earlier, after a confirmation.
- **Hard blocks:** drive roots, the Windows folder, Program Files and ProgramData themselves, Common Files, anything named Microsoft*, WindowsApps, WinSxS, whole user profiles, network paths, folder links. Folder names need 4+ letters and can't be general words (Google, Intel, Temp...). These rules run again at move time, whatever the scan said.
- **Our own:** written from scratch. Revo Uninstaller's licence forbids reverse engineering, so its code was never opened (D-001).

### D-023 · Resume after restart (carries on after a 10 s countdown), and installing winget when it's missing (2026-12-06)
- **Resume:** during a real run Forge saves what's left to `resume.json` after every item and adds itself to Windows' RunOnce list (HKLM, `"<exe>" --resume`). If an installer restarts the PC or the power goes, Forge opens at the next sign-in on the run step with exactly the unfinished items ticked and a "Resumed after restart" chip. **It carries on by itself after a 10-second countdown** ("Carrying on in 10 s. Esc or a click stops it."), the owner's choice on 2026-12-06: an installer restart in the middle of an unattended setup should not leave the PC waiting for someone to press a button. Esc, any click on the run page, Back, a step in the rail or ticking Test mode stops the countdown; then Forge it is pressed by hand. The self-check shows the countdown but never lets it fire. Finished, failed and skipped items are never retried; runs older than 3 days are dropped. A run that ends normally (or is stopped) clears both the file and the RunOnce entry. Test mode and the self-check never set it.
- **Install winget:** when winget doesn't work, an "Install winget" chip downloads Microsoft's App Installer from `aka.ms/getwinget` (after a confirmation) and installs it with `Add-AppxPackage`; if that fails it opens the Store page for App Installer.
- **Offline kit moved again (to 0.5):** `winget download` saves installers, but `winget install` downloads again; a real offline kit has to read each manifest and run the saved installer with its silent switches itself.

### D-024 · Unattended mode: `--loadout x --run`, with a countdown unless `--yes` (2026-12-06)
- **What:** `BadcoolForgeSetup.exe --loadout office.forge.json --run [--yes] [--test] [--exit]`. The window still opens, so a technician can watch; it goes to the run step and starts by itself.
- **Countdown by default, `--yes` to skip it:** the same 10-second countdown as resume (D-023), so anyone at the PC can stop it with Esc or a click; then the window stays open for them and `--exit` no longer closes it. `--yes` starts at once, for scripts.
- **Only from a loadout:** `--run` without `--loadout` is refused. A loadout is a file someone reviewed; the command line never picks apps by itself.
- **Wrong options are refused, not ignored:** an unknown option (a typo like `--yse`) stops the unattended run. Guessing could install the wrong thing on many PCs.
- **Exit codes with `--exit`:** 0 everything ran, 1 at least one item failed, 2 refused (bad option, unreadable loadout, nothing to run), 3 Forge crashed. A crash in unattended mode closes with 3 instead of a pop-up nobody will click.
- **Not chosen:** a hidden window (people need to see a PC is being set up, and Windows installers sometimes show their own windows), and a separate console exe (one exe is simpler to ship; maybe later).

### D-025 · Hand-over report: one HTML file per run, on this PC (2026-12-06)
- **What:** after every run (real or Test mode) Forge writes `C:\ProgramData\BadcoolForge\Setup\Reports\Forge report <PC> <date>.html`, and the Done page gets **Open report**. It lists the PC, Windows, account, mode, time, every item with its result and detail, a **Still needs a person** list (failed, skipped or unfinished items, no admin rights, winget missing, sign-out needed) and lines to sign.
- **HTML, not PDF or Word:** opens on every PC, prints to PDF from the browser, needs no new library (no new NuGet package). It's self-contained: a Content-Security-Policy of `default-src 'none'`, no scripts, no links out, and every name is HTML-escaped (app names come from winget and could hold markup).
- **Local only (D-007):** written through `LocalPath.Require`. Forge never sends or uploads it; copying it to a share is the person's choice. The Ledger (later) is where a central list would come from, with the owner's OK.
- **Test runs get a report too,** marked "Test run: nothing was installed or changed" and "(test)" in the file name, so an IT person can show a customer the plan before doing it.

### D-026 · My apps: keep winget search results, no raw download links (2026-12-06)
- **What:** a winget search result gets a **+ My apps** button. It's saved in `C:\ProgramData\BadcoolForge\Setup\my-apps.json` and shows on every start in a **My apps** group, marked "Not reviewed by Forge", in both modes. **Remove** takes it off the list (it never uninstalls). Loadouts carry your apps (winget ID and name), so a shared or unattended loadout works on another PC; loading one adds them to that PC's My apps.
- **Why not "paste any download link":** winget checks every installer against a SHA-256 hash in its reviewed manifest and knows each app's silent install switches. A raw link has neither: no silent install, no fingerprint, and a link that can be swapped for malware, on every PC an IT person sets up. Almost every app people ask for (Brave, Vesktop...) is already in winget.
- **Only package IDs are stored:** a strict pattern (letters, digits, `.`, `-`, `_`, `+`, no `..`, not starting with `-`, max 128). Anything else in the file or a loadout is dropped or refused, so a hand-edited file can't pass options to winget. Sources limited to `winget` and `msstore`. At most 500 apps.
- **Later, maybe:** GitHub releases as an expert source (rated red) for apps that aren't in winget, only from the app's official repository.

### D-027 · Fixes from the first real runs on Windows 11: winget updating itself, protected settings, update names (2026-12-08)
Found in the activity logs of two real runs on a Windows 11 Pro 25H2 PC (build 26200), the first runs outside CI.
- **winget updating itself.** The run updated App Installer (`Microsoft.AppInstaller`, which *is* winget) and the very next app failed with "winget couldn't start ... The file cannot be accessed by the system" (Win32 error 1920); the app after that worked again. While App Installer updates, Windows swaps `winget.exe` out for a moment.
  - **Fix 1, order:** winget's own update always runs after every other app (`Winget.WingetItselfLast`, used by both `SetupRunner.Plan` and `RunAsync`; the run list on screen shows the same order). Everything else keeps the order it had.
  - **Fix 2, try again:** when Windows can't start `winget.exe` at all (`Win32Exception`), Forge waits 3 s, then 10 s, and tries again (`SetupRunner.StartRetryWaits`), then reports Failed as before. Only a failed *start* is retried: the program never ran, so nothing can be installed twice. Any other error is reported at once. "Update every other app" uses the same retry.
  - **Not chosen:** skipping App Installer updates (people need them), or running App Installer first (then every later app would hit the swap).
- **Protected settings.** "Turn off Widgets" (`HKLM\SOFTWARE\Policies\Microsoft\Dsh\AllowNewsAndInterests`) failed with "Attempted to perform an unauthorized operation" although Forge ran as administrator and the other policy values in the same run were written. On current Windows 11 a Windows driver (UCPD, User Choice Protection Driver) blocks apps from writing some taskbar and Widgets values, and a company can lock values too. Forge already rolled back and kept nothing; the message was the problem.
  - **Fix:** an access-denied error now reads "Windows won't let apps change this setting on this PC (it's protected, or managed by an organisation), so nothing was kept." plus, when the catalog has one, where to change it by hand: new optional `byHand` field in `catalog/tweaks.json` (set for Widgets). Other errors keep the old message.
  - **Not chosen:** working around the protection (stopping the driver or editing as another process). Forge never fights Windows' own protections.
  - **Known, small:** Windows creates the empty `Dsh` key before the value write is refused, and the rollback restores values, not keys. An empty policy key changes nothing.
- **Update names.** winget's upgrade list often ends a name with the installed version ("Linkus Desktop Client 1.17.4: Updated to 1.28.3"). `Winget.NameWithoutVersion` cuts a trailing `1.2.3`, `- 1.2.3` or `v1.2.3` only when it matches the installed version (or one is a longer form of the other, like `14.50.35719` and `14.50.35719.0`). A version in the middle of a name, or a number that isn't the installed version ("Office 2016", "Python 3.12"), stays.
- **Reports in the same minute.** The report file name had the time to the minute, so two runs in one minute (the Windows self-check and the unattended CI run, 2 s apart) wrote the same file and the second replaced the first. The name now has seconds: `Forge report <PC> yyyy-MM-dd HH-mm-ss.html`.
- **Not a bug:** `stats.json` keeps `"Runs": 0` after runs with a failure. By design only clean runs count toward runs and the personal best (`ForgeStats.RecordRun`).

## D-028 · Verify WinGet catalogs before a live plan
A successful version check cannot establish catalog readiness. Probe one selected ID per required source before arming resume, creating a restore point or changing the PC. A package miss establishes a response. Only missing data and open failures can offer one named refresh per plan, defaulting to No. Automatic runs never consent. Limit each source command to 45 seconds and pass cancellation through. Never retry a launched installer. Keep Test mode free of new probes and preserve pending resume data.

## D-029 · Keep app selection visible on smaller displays
The activity column collapses below 1150 device-independent pixels and can be reopened from the bottom bar. The step rail yields to the work area on narrow windows. Filtering uses the same live app collection as the plan, so clearing a search or changing categories preserves selections. The first screen uses native vector illustrations and the existing keyboard shortcuts.
