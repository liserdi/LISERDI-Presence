# LISERDI Presence

A lightweight, local-first Windows companion. The first supported game is AION 2.

## Version 0.1.0

- Detects the `AION2` process.
- Shows whether the game is running and the current local session duration.
- Does not read game memory, capture packets, inject code, modify game files, or collect personal/gameplay data.
- Discord Rich Presence and detailed in-game activity are not implemented yet.

## Download

A successful push to `main` runs the Windows GitHub Actions workflow. It builds a self-contained Windows x64 executable and publishes it as a prerelease. Open **Releases** and download `LISERDI-Presence.exe` from the newest `build-*` release. Verify it with `SHA256SUMS.txt`.

The EXE includes the .NET runtime. It is not code-signed, so Windows SmartScreen may show an unknown-publisher warning.

## Build locally

Requirements: Windows 10/11 x64 and .NET 10 SDK.

```powershell
dotnet restore LISERDI.Presence.sln
dotnet build LISERDI.Presence.sln --configuration Release
dotnet test LISERDI.Presence.sln --configuration Release
./scripts/publish-win.ps1
```

## Safety and privacy

The initial version only checks the process name and tracks a local timer. No Discord tokens, passwords, game memory, or game network traffic are read. No gameplay data is sent to a server.

NCSOFT rules prohibit third-party tools that interfere with the game or provide unfair advantage. Do not add packet inspection or other gameplay-data integrations unless their compliance has been reviewed.

## Project structure

- `src/Liserdi.Presence.Core` — game-agnostic models and services.
- `src/Liserdi.Presence.App` — Windows WPF application.
- `tests/Liserdi.Presence.Core.Tests` — unit tests.
- `scripts/publish-win.ps1` — self-contained Windows x64 publishing.
- `PROJECT_LOG.md` — single shared project status and handoff log.