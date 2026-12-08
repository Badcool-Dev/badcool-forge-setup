# Badcool Forge Setup: rules for Claude

Public Windows setup app (C#, .NET 10, WPF). First app of the Badcool Forge family. Owner: Badcool-Dev. Read `README.md`, then `docs/DECISIONS.md`, then the code.

## How the owner wants you to work
- **Talk first, then build.** For anything bigger than a small fix, explain the plan and wait for "go".
- **Stay in scope.** No surprise features, no rewrites of working parts.
- **Never invent results.** Say exactly what you ran and where. "Built on Linux, not run on Windows" is a valid status.
- **Be direct and simple.** English is the working language; the owner is early in his career.

## Every change
1. Work on `dev`. `main` only gets `dev` after a Windows test passes and the owner says OK.
2. One logical change = one commit, message format:
   ```
   <Area>: <what changed, short>

   Problem: what was wrong or missing.
   Fix: what changed (files, functions) and why this way.
   Tests: what was added in tests/Forge.Tests, or why none.
   Verified: exactly what was run and where.
   ```
3. A choice between ways of doing something gets a `docs/DECISIONS.md` entry (next D-number) in the same commit.
4. A line in `CHANGELOG.md` under the current version.
5. Push after every commit: `git push origin dev`. Never force-push, never rewrite pushed history.

## Rules (non-negotiable)
- **This repo is public.** No secrets, tokens, passwords, internal server names, company names or employer data, ever. Nothing from the owner's work tool (D-001).
- **Nothing copied** from other projects (D-001). Ideas only; write from Microsoft's docs.
- `Forge.Core` has no Windows-only code and is fully tested; Windows-only parts stay in `Forge.Setup`.
- Every file write goes through `LocalPath.Require` (D-007). Every registry write goes through `TweakEngine` with the undo journal (D-006).
- Test mode never changes the PC.
- Tweaks are personal-mode only and only in the allowed registry areas (D-004, D-006).
- No new NuGet packages without a decision entry. `TreatWarningsAsErrors` stays on.
- Catalog changes: run `tools/check_catalog.py` against a fresh winget index before committing.
- `dotnet run --project tests/Forge.Tests` must be all PASS before any commit that touches code.

## Current state
- 2026-12-05: 0.1.0 preview on `dev`. Builds on Linux, 65/65 self-tests pass, Windows exe publishes. **The window has never run on Windows.**
- 2026-12-06: pre-release `v0.1.0-preview` on GitHub (exe from 20e5545, SHA-256 e6387748...6f42, unsigned, so SmartScreen warns). Tested 18/18 on Windows Server 2025 via CI, not yet on Windows 11.
- 2026-12-06: release **v0.2.0** (tag on 1e3d99b, published by `.github/workflows/release.yml`, exe SHA-256 031f059b...d540). First release the in-app updater can offer; 23/23 Windows self-check. Releases: push a `vX.Y.Z` tag matching `<Version>`; Z > 0 becomes a pre-release (D-012).
- 2026-12-06: release **v0.3.0** (tag on 58cc843, exe SHA-256 6faa39b2...e569, 28/28 Windows self-check). 0.3 = roadmap steps 1-6; next is 0.4 (docs/ROADMAP.md). A redesign is planned, so keep layout work light until then.
- 2026-12-06: **0.4.0 finished on `dev`** (not tagged): clean uninstall with 14-day quarantine (D-022), resume after restart with a 10 s countdown and Install winget (D-023), empty states, screenshots in releases. 37/37 Windows self-check. Owner's order: 0.4, then 0.5 (unattended mode, hand-over report, offline kit), then 0.6 (redesign), then release the exe. Hand-test list: `docs/TESTING-ON-WINDOWS.md`.
- 2026-12-06: **0.5 in progress on `dev`**: unattended mode (`--loadout x --run [--yes] [--test] [--exit]`, D-024) and the hand-over report (D-025) done, 38/38 Windows self-check plus the CI unattended step (exit 0 with report, exit 2 when refused). Left in 0.5: the offline kit (talk first). Version still says 0.4.0 until 0.5 is finished.
- 2026-12-08: **first real runs on Windows 11** (Pro 25H2, build 26200; its Personal-mode settings were undone afterwards with the undo journal). Fixed from their logs (D-027): winget's own update runs last and a failed winget start is retried; protected settings (Widgets, blocked by Windows' UCPD driver) say so with a by-hand hint; update names lose the old version. Checked by the self-tests in CI; the retry and the Widgets message are not yet seen on a real PC.
- Every push runs `.github/workflows/selfcheck.yml` (D-011): real installs on a free throwaway Windows Server 2025 machine; check its report and screenshots.
- Next: run it on a Windows PC the owner owns (not a work PC), Test mode first, fix what breaks, then a real run on a PC that can be reset.
- Ideas parked for later (talk first): Ctrl+K command bar, removing built-in Store apps with undo, restore point before changes, hand-over report, kits/loadouts, Windows Update step.
