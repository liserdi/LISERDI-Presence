# LISERDI Presence

Windows companion application for AION 2. It detects the active game session locally and publishes a configurable Discord Rich Presence.

## Current build

- Windows 10/11 x64, compact .NET 10 framework-dependent executable.
- AION 2 Global session detection through passive Npcap capture.
- Read-only enrichment from NCSOFT's public character website.
- Ukrainian Discord Rich Presence with a stable session timestamp.
- System tray, optional Windows startup, and opt-in SHA-256-verified in-app updates.
- Settings are stored locally under %LOCALAPPDATA%\LISERDI\Presence.
- Source code is published at https://github.com/liserdi/LISERDI-Presence. Public release binaries are published separately in the LISERDI-Presence-Releases repository.

## Installation

1. Install the **.NET 10 Desktop Runtime x64** from the [official Microsoft download page](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Choose **.NET Desktop Runtime**, Windows x64 — not only the base .NET Runtime.
2. Install Npcap separately from https://npcap.com/#download.
3. Download `LISERDI-Presence-Net10.exe` from https://github.com/liserdi/LISERDI-Presence-Releases/releases.
4. Run the EXE. It is about 1 MB and uses the .NET Desktop Runtime installed in step 1.
5. Keep Discord Desktop open. Discord Rich Presence is preconfigured; no per-player Discord application or Application ID entry is required.

.NET Desktop Runtime and Npcap are not bundled with the application. During Npcap installation, keep the WinPcap API-compatible option enabled for the current SharpPcap integration. If Npcap is restricted to administrators, Windows may request elevation when opening a capture device.

## Main window

The application has four tabs:

- Головна — live connection status, Discord activity preview, visible-field settings, Windows startup and app updates.
- Промокоди — confirmed active AION 2 Global coupon codes, rewards, expiry, official source links and one-click copy.
- Twitch Drops — currently active and claimable AION 2 campaigns, watch-time reward tracks, deadlines and official source links.
- Діагностика — technical capture/API details and optional Developer Mode.

Coupon and Twitch Drops data are monitored independently by scheduled GitHub Actions, not by ChatGPT or by the user's PC. The coupon monitor checks every 30 minutes; the Twitch Drops monitor checks hourly. They read official AION 2 / Steam announcements, rebuild the public JSON feeds in the releases repository, and publish confirmed changes automatically. Independent community trackers are used only to flag possible missing information; they cannot publish unconfirmed entries into the client feeds. A coupon without an explicit official validity boundary remains a review candidate rather than being shown as confirmed active.

While the app is running, it checks both feeds on startup and every 15 minutes. Each feed also carries a separate hourly server-check timestamp, so the app can distinguish "last checked" from "last data change" when no new offers are found. These feed changes do not require a new app release. A validated local cache is used when the feeds are temporarily unavailable. New coupons and new Twitch Drops campaigns trigger a Windows notification; clicking it opens the matching tab.

The status indicators confirm the AION 2 process and the Discord IPC connection only after each has remained stable for several seconds. Technical capture/API details stay in the separate Diagnostics tab.

Closing the window hides the application in the notification area. Use Exit from the tray menu to stop capture and clear Discord Presence.

## Settings currently supported

- Character name — detected from the local AION 2 session.
- Server — server name from the public NCSOFT character profile; not sent if unavailable.
- Region — Global service region derived from the detected server ID.
- Character level — profile level from the NCSOFT public character info response.
- Location (map ID) — the current map/dungeon identifier decoded from the game session. It is not yet a verified localized place name.
- Combat Power — from the NCSOFT public character profile.
- Item Level — from the NCSOFT profile, with a party-roster Gear Score fallback only when the row matches the active character.
- Faction — from the NCSOFT public character profile, localized to Ukrainian.
- Party size — the actual member count and five-slot capacity from the live-party record (00 92). Group Finder room capacity (02 97) is not treated as a live party count. Force/raid membership remains unsupported and unverified.
- Current activity — recognized gathering and the local character's own crafting events. Gathering remains visible for up to five minutes after a result; crafting clears on its end record and otherwise expires after one minute.
- Class emblem — can be shown or hidden. Only verified official class artwork is used.
- Session timer — can be shown or hidden. When enabled, elapsed time is based on the detected session start.

The game name and detected class are always included. The duplicate "Грає в AION 2" line is omitted because Discord already displays the application name; the details line is reserved for a positively detected activity such as gathering or crafting. Optional values and visual elements are controlled independently; missing or unconfirmed values are omitted.

## Data-source limits

Npcap provides access to network packets from selected local interfaces, packet filters and capture statistics. It does not expose arbitrary game variables by itself. LISERDI Presence decodes only supported AION 2 message formats and keeps packet payloads in memory; raw capture files are not recorded.

The NCSOFT website endpoints used by this version are reverse-engineered, read-only website endpoints, not a documented or guaranteed stable developer API. Only typed fields needed for Presence are retained.

The gathering/crafting parser is covered by synthetic packet tests but still needs confirmation in a live Global EU session. It reports only the activity category; recipe names, gathered items and quantities are deliberately not retained. Individual party member details, Force/raid membership, live character coordinates, equipment inventory, skill lists, TW/KR packet decoding, and manual client/region selection are not yet supported or validated.

## First launch and developer diagnostics

- On first launch, a short setup window explains the separate Npcap prerequisite, Discord Desktop connection and AION 2 startup.
- Advanced capture/API/session diagnostics are hidden from the ordinary interface.
- The optional Developer Mode switch reveals technical counters and a manually copied diagnostic report. The report excludes the character name, server id and raw packet contents; it is never uploaded automatically.
- When an update is available, its release notes are shown before the user approves downloading the executable.

## Privacy and safety

- Capture is passive. The app does not send, inject, replay or modify game packets.
- No process-memory reading, injection, hooks, game-file modification, gameplay automation or anti-cheat bypass.
- Raw game packets and decoded character identity are not uploaded.
- Discord communication uses local IPC and the shared application's fixed public Application ID. No Discord account token, OAuth token, Client Secret or password is requested.
- Update checks contact the public GitHub Releases API over HTTPS. The app asks before downloading; only after confirmation does it download and verify the EXE, close, replace itself, and restart. Declining does not start a download.
- NCSOFT has not explicitly endorsed this tool. Passive capture use is not a guarantee against account sanctions.

## Build

Requirements: Windows 10/11 x64 and .NET 10 SDK.

Run Restore, Build, Test and scripts/publish-win.ps1 from PowerShell. The release EXE requires the .NET 10 Desktop Runtime x64 and is currently unsigned. Windows SmartScreen may show an unknown-publisher warning.