# LISERDI Presence

A lightweight, local-first Windows companion. The first supported game is AION 2.

## Version 0.2.0

- Detects the AION2 process and shows the local session duration.
- Publishes basic AION 2 Rich Presence to the Discord desktop client through local IPC.
- Lets you save the Discord Application ID in the app window.
- Clears the Discord presence when the game closes or LISERDI Presence exits.
- Does not read game memory, capture packets, inject code, modify game files, or collect personal/gameplay data.

## Discord setup

1. Open the [Discord Developer Portal](https://discord.com/developers/applications).
2. Create an application and set its name to **AION 2**. Discord uses this application name as the activity title.
3. Copy **Application ID** from **General Information**.
4. Paste it into LISERDI Presence and select **Зберегти**.
5. Keep the Discord desktop client running. Start AION 2.

Only the public Application ID is stored locally in `%LOCALAPPDATA%/LISERDI/Presence/settings.json`. Do not enter a Client Secret, access token, or password. The app does not ask for them.

The current Discord integration only sends the game name and local session start time. It does not request OAuth permissions or read messages, friends, servers, or account details.

## Download

A successful push to main runs the Windows GitHub Actions workflow. It builds a self-contained Windows x64 executable and publishes it as a prerelease. Open **Releases** and download **LISERDI-Presence.exe** from the newest build release. Verify it with **SHA256SUMS.txt**.

The EXE includes the .NET runtime. It is not code-signed, so Windows SmartScreen may show an unknown-publisher warning.

## Build locally

Requirements: Windows 10/11 x64 and .NET 10 SDK.

Run these commands in PowerShell:

    dotnet restore LISERDI.Presence.sln
    dotnet build LISERDI.Presence.sln --configuration Release
    dotnet test LISERDI.Presence.sln --configuration Release
    ./scripts/publish-win.ps1

## Safety and privacy

The app checks only the game process name and tracks a local timer. Discord Rich Presence communicates only with the Discord desktop IPC endpoint on the same PC. No Discord tokens, passwords, game memory, or game network traffic are read. No gameplay data is sent to a server.

NCSOFT rules prohibit third-party tools that interfere with the game or provide unfair advantage. Do not add packet inspection or other gameplay-data integrations unless their compliance has been reviewed.

## Project structure

- src/Liserdi.Presence.Core — game-agnostic models and services.
- src/Liserdi.Presence.App — Windows WPF application, settings, and Discord IPC.
- tests/Liserdi.Presence.Core.Tests — unit tests.
- scripts/publish-win.ps1 — self-contained Windows x64 publishing.
- PROJECT_LOG.md — single shared project status and handoff log.
