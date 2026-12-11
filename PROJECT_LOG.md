# LISERDI Presence — project log

## Current state

- Version: 0.2.0.
- Repository: liserdi/LISERDI-Voice (existing private repository repurposed for this app).
- Platform: Windows 10/11 x64, .NET 10, WPF.
- Implemented: AION 2 process detection, local session timer, basic Discord Rich Presence over local IPC, and local Application ID settings.
- Validation: v0.1.0 Windows build, tests, and publish passed in GitHub Actions. v0.2.0 must pass the new Actions run; Rich Presence still requires a manual test with the user's Discord client and Application ID.

## Product rules

- This repository is dedicated to LISERDI Presence. The previous voice-processing application is removed from the current main tree.
- Keep the core game-agnostic; add games through adapters.
- Local-first. No telemetry, accounts, or gameplay uploads.
- No game-memory reading, injection, hooks, game-file modification, automation, packet sending, or anti-cheat bypass.
- Do not assume passive packet inspection is permitted by NCSOFT. Review the rules before considering it.
- Use this single shared log. Do not create separate assistant changelogs.

## Implemented

- .NET 10 / WPF solution and core library.
- Process-name detection for AION2 (Windows process queries omit .exe).
- Local game session timer and status window.
- Discord IPC client: Windows named-pipe discovery, RPC handshake, basic SET_ACTIVITY, and clear activity.
- Discord Application ID saved locally in %LOCALAPPDATA%/LISERDI/Presence/settings.json.
- Discord reconnect attempts when the desktop client is unavailable.
- GitHub Actions workflow: restore, build, test, self-contained Windows x64 publish, artifact upload, and prerelease on pushes to main.

## Not implemented / not yet verified

1. Rich Presence behavior has not yet been manually verified against the user's Discord desktop client.
2. Uploaded Discord artwork / custom assets.
3. System-tray behavior and additional user settings.
4. Detailed game location/activity data. Data sources require a separate compliance and privacy review.
5. Confirmed runtime behavior on the user's PC for the current 0.2.0 build.

## Delivery

- Output: artifacts/publish/LISERDI-Presence.exe.
- Self-contained; no separate .NET runtime is needed.
- Not code-signed; SmartScreen may show an unknown-publisher warning.
- A successful push to main should create a downloadable prerelease with the EXE and SHA-256 checksum.

## Handoff

Read this file before work. Update the same file after meaningful changes. Mark tasks complete only after tests/build or a documented manual check. Always distinguish implemented, tested, and unverified work.

## Repository transition

The user explicitly authorized replacing the root tree of liserdi/LISERDI-Voice with LISERDI Presence. The old voice source, workflows, vendor code, runtime scripts, and third-party notices are not to remain on main. The pre-transition commit is retained in Git history and the backup branch archive/voice-app-before-presence-2026-12-11.
