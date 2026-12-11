# LISERDI Presence

A local-first Windows companion for AION 2. It combines passive local session observation through Npcap with read-only public character data from NCSOFT's website. The app does not automate gameplay.

## Current development build: 0.4.0

- Automatically detects the local AION 2 character name, class and server identity from the game's server-to-client session stream.
- Reads the current map identifier and party size from supported session messages.
- Uses the detected class to select an existing official AION 2 class emblem for Discord Rich Presence where an emblem URL has been verified.
- Uses NCSOFT's public character website endpoints to retrieve profile, stats, titles, rankings, equipment, skins, pets/wings, skills and Daevanion board data.
- Keeps the complete character-info and equipment JSON responses available in the app's Full API Data tab. Individual Daevanion boards can be loaded on demand.
- Shows a Ukrainian WPF dashboard with separate sections for the character, profile, equipment, skills, Daevanion and raw API JSON.
- Replaces the old manual class selector and session timer with automatic session data.
- Clears the Discord activity when the AION 2 process closes or the app exits.

**Validation status:** CI build, tests and self-contained Windows x64 publishing pass. The packet parser has synthetic tests; automatic detection still requires validation on a live AION 2 Global EU session. Treat this as a development build, not a guarantee that every optional field is available on every game update.

## Installation

### 1. Install Npcap separately

Npcap is a separate Windows driver and is not bundled with LISERDI Presence.

1. Download Npcap from the [official Npcap download page](https://npcap.com/#download).
2. During installation, keep **Install Npcap in WinPcap API-compatible Mode** enabled. This is the compatibility mode used by the capture library. In current Npcap versions it is normally enabled by default.
3. Complete the installer. Restart Windows if the installer asks you to.
4. If you selected **Restrict Npcap driver's access to Administrators only**, Windows may request elevation when an application opens a capture interface. Approve the Npcap helper's UAC prompt when shown.

Npcap is required for automatic AION 2 session detection. If it is missing, LISERDI Presence shows a Ukrainian diagnostic message instead of silently switching to manual class selection.

### 2. Configure Discord

1. Open the [Discord Developer Portal](https://discord.com/developers/applications).
2. Create an application and set its name to **AION 2**. Discord uses this application name as the activity title.
3. Copy the **Application ID** from General Information.
4. Paste the ID into LISERDI Presence and save the settings.
5. Keep Discord Desktop running, then launch AION 2.

Only the public Application ID and Rich Presence display preferences are stored locally in the Windows user profile under %LOCALAPPDATA%/LISERDI/Presence/settings.json. Do not enter a Client Secret, access token, Discord token or password.

## Data sources and current field coverage

**Npcap session stream**
- Active character name, class and server ID.
- Region inferred from the validated Global server-ID format.
- Current map ID and whether it falls in the known instanced-dungeon ID range.
- Current party size when a validated party-roster message is received.
- The active character's Gear Score from the roster only when character name, server ID and class all match the current identity.

**NCSOFT public character endpoints**
- Character profile, class, faction, server, level, Combat Power and public stats.
- Titles, rankings and Daevanion board summaries.
- Equipment, skins, pets/wings and skill data.
- Full raw JSON is preserved in memory for the current character and shown in the app. Daevanion detail boards are requested sequentially on demand.

The public NCSOFT endpoints are reverse-engineered website endpoints, not a guaranteed stable public developer API. The profile is a public snapshot and can be delayed; it is not used to determine which character is active. The active identity comes from the local game session.

**Not yet decoded or published:** a verified Ukrainian location name (only the numeric map ID is currently shown), gathering and crafting state. Item Level is read primarily from the NCSOFT stat list. The roster Gear Score is only a fallback when an exact name + server + class match for the active character is present; otherwise the fallback is omitted. Their checkboxes are reserved in settings; unavailable values are omitted rather than guessed. Brawler's class emblem URL is also not yet verified.

## Discord presence

The default presence includes AION 2, the detected Ukrainian class name and the matching verified class emblem. Each optional field is controlled by an independent checkbox. Currently supported optional values include character name, server, Combat Power, Item Level (NCSOFT stat list, with matched roster Gear Score fallback), faction, map ID and party size. Descriptive values without a verified Ukrainian label are not sent.

Discord communication uses its local IPC interface. No OAuth permissions, Discord tokens, messages, friends, servers or account details are requested. No session duration, timestamp, PID or character level is sent to Discord.

## Privacy and safety

- Npcap capture is passive and read-only. LISERDI Presence does not send, inject, replay or modify game packets.
- Raw packet capture files are not recorded or saved.
- Captured traffic and decoded character data are not uploaded by LISERDI Presence.
- No process-memory inspection, client injection, hooks, game-file modification, gameplay automation or anti-cheat bypass is used.
- API responses are fetched directly from public NCSOFT website endpoints and kept locally in memory for the current app session.
- NCSOFT has not explicitly endorsed this passive-capture use. Existing community tools using Npcap do not prove official permission or guarantee that no account will be sanctioned. Use it with that uncertainty understood.

## Build locally

Requirements: Windows 10/11 x64 and .NET 10 SDK.

Run these commands in PowerShell:

    dotnet restore LISERDI.Presence.sln
    dotnet build LISERDI.Presence.sln --configuration Release
    dotnet test LISERDI.Presence.sln --configuration Release
    ./scripts/publish-win.ps1

The release executable is self-contained and does not require a separately installed .NET runtime. It is not code-signed, so Windows SmartScreen may show an unknown-publisher warning.

## Project structure

- src/Liserdi.Presence.Core — game-agnostic models and services.
- src/Liserdi.Presence.Aion2 — isolated AION 2 Npcap capture, protocol decoder and public API client.
- src/Liserdi.Presence.App — Windows WPF application, local settings and Discord IPC.
- tests/Liserdi.Presence.Core.Tests — Core unit tests.
- tests/Liserdi.Presence.Aion2.Tests — protocol and API tests.
- scripts/publish-win.ps1 — self-contained Windows x64 publishing.
- PROJECT_LOG.md — single shared project status and handoff log.
