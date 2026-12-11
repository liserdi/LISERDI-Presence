# LISERDI Presence — project log

## Current baseline

- Repository: liserdi/LISERDI-Voice, private, primary branch main.
- Product version: 0.4.0 development build.
- Latest documented main commit at 2026-12-11 20:21 Kyiv time: 43cfac445772ba0be36b16dc2c6a044a7894d44b.
- Latest fully verified release: Windows build run #42 (commit 9495c2c), success for every step (restore, build, tests, self-contained x64 publish, artifact upload and release publication). Release: https://github.com/liserdi/LISERDI-Voice/releases/tag/build-42. Run #43 failed due to duplicated test members; the duplicate block was removed in commit f92431a. CI #45 is validating that correction; do not distribute a build from #43.
- Release: https://github.com/liserdi/LISERDI-Voice/releases/tag/build-34
- EXE is self-contained and not code-signed. Npcap is a separate prerequisite and is not bundled.
- CI proves compile/tests/publish only. Live Global EU capture, live NCSOFT API behavior on the user's PC and actual Discord image rendering remain manual validation items.

## Product requirements

- Automatically detect the character currently active in AION 2, including switching between mains/alts.
- Show AION 2 and the actual class in Ukrainian, with a verified official class emblem as the primary Rich Presence image.
- No manual class selector; no session timer/timestamp, PID, process state or level in Discord.
- Optional independent Discord fields: character name, server/region, location/dungeon, Combat Power, Item Level, faction, party size, gathering, crafting and group activity.
- Defaults remain minimal. Missing or unverified values are omitted, never guessed or English-passed-through.
- Full profile/API data remains available in the app, not automatically exposed through Discord.
- Settings remain local and persistent.

## Implemented architecture

### AION 2 adapter

Project: src/Liserdi.Presence.Aion2.

- Separate adapter project; Core remains game-agnostic.
- Npcap through SharpPcap, PacketDotNet and LZ4.
- Bounded TCP flow tracking and frame decoder with heartbeat synchronization and nested LZ4 bundle handling.
- Current supported decoded session fields:
  - Own character name, class and server ID from the self-character identity record.
  - Region from the validated Global server-ID convention.
  - Map ID from the map-load message. The UI currently labels known dungeon-ID range versus other map ID; it does not guess an English or Ukrainian map name.
  - Party size from the validated party-roster header.
  - Gear Score for the active character only when the party roster contains an exact match on character name, server ID and class. If the match or value is absent, Item Level is left empty.
- Npcap starts with a broad TCP BPF filter while identifying the game flow, inspects packet payloads transiently in bounded memory, then narrows to the identified endpoint. When the stream is quiet it widens the filter again to find reconnects.
- No raw pcap recording, no packet uploads, and no game-bound network writes.

### NCSOFT public API

- Read-only public website endpoints: character search, character info, equipment and Daevanion board detail.
- Exact character-name + server ID matching after Npcap establishes the active identity.
- In-memory cache, per-host request pacing, bounded response sizes, retry only on 429/503, and cancellation when the character changes.
- Full raw info/equipment JSON is retained for current character and available in UI tabs. Typed accessors expose current profile values such as character name, class, server, faction, Combat Power and level.
- Equipment includes equipment/skin lists, pet/wings and skills. Daevanion summaries are in profile response; full boards load sequentially on demand.
- API is reverse-engineered from public website endpoints, not a documented/stable developer API.

### WPF / Discord

- UI tabs: Overview, Profile & stats, Equipment & skills, Daevanion, Full API JSON and Settings.
- Manual class selection removed. No session timer in UI.
- Settings include Application ID and independent optional-field checkboxes.
- Discord IPC remains local. Activity sends Ukrainian class/details plus selected values currently supported (character name, server, Combat Power, Gear Score when matched, faction, map ID, party size/group activity).
- Discord presence clears when the AION2 process closes or LISERDI Presence exits.
- Existing official class emblems are used where their asset URLs are verified. Brawler emblem URL remains unverified.

## Npcap installation

- Install Npcap separately from https://npcap.com/#download.
- Keep "Install Npcap in WinPcap API-compatible Mode" enabled; this is the expected DLL compatibility mode for the current SharpPcap/libpcap integration and is enabled by default in current Npcap versions.
- Npcap is not bundled with LISERDI Presence.
- If the installer option "Restrict Npcap driver's access to Administrators only" is selected, a UAC elevation may be required when opening capture devices.
- The app detects the dedicated Windows System32/Npcap/wpcap.dll installation path and reports a clear error when Npcap is absent.
- Capture opens interfaces in non-promiscuous mode. It does not write capture files.

## Current limitations / not yet verified

1. Live Global EU validation of character detection and switching between alts.
2. Live validation of map/party-size decoding against current game packets.
3. Verify actual current Discord large-image class emblem rendering in Discord Desktop. Brawler asset remains unverified.
4. Gear Score extraction is implemented from the active member's party-roster entry but requires live Global EU confirmation; outside a roster update the value is absent.
5. Gathering/crafting activity parsing is not implemented.
6. Verified Ukrainian map-name dictionary is not implemented; current output is map/dungeon ID only.
7. Optional fields whose data is not available remain omitted even when their checkbox is enabled.
8. NCSOFT API is a reverse-engineered website backend; schema/rate limits may change.
9. Npcap passive capture is not explicitly endorsed by NCSOFT. Do not claim zero-ban risk.
10. Runtime stability/performance still requires testing on the user's actual PC and network adapter configuration.

## Safety and privacy boundary

- User selected a passive Npcap prototype on 2026-12-11 after reviewing existing AION 2 community tools.
- This is user authorization for this project, not NCSOFT approval and not a guarantee of zero account risk.
- Read-only/passive capture only. No packets are sent, injected, replayed or modified.
- No memory reads, injection, hooks, client/game-file modification, gameplay automation or anti-cheat bypass.
- Raw packet files stay disabled. No game traffic or decoded identity data is uploaded.
- Npcap driver remains separately installed; do not bundle it into the EXE.
- Do not copy GPL-3.0 DPS Meter implementation code into this repository without an explicit licensing decision. The parser here is independently implemented.

## Engineering and delivery rules

- Keep AION 2 protocol/capture isolated in its adapter; keep Core game-agnostic.
- Keep the app local-first: no telemetry, accounts or gameplay uploads.
- Never read Discord tokens, browser storage, OAuth credentials or passwords.
- Keep official game assets only; no generated replacement artwork.
- Use this file as the single shared project log; do not create another changelog.
- Commit to main unless the user asks otherwise.
- Mark tasks complete only after CI or a manual check supports the claim.
- Release artifact: LISERDI-Presence.exe, self-contained Windows x64.


## Latest work in progress — 2026-12-11

- Added active-character Gear Score propagation from the AION 2 party roster into the runtime snapshot, dashboard and optional Discord Item Level field.
- Gear Score is accepted only when roster character name, server ID and class match the locally detected active character. Other party members' values must never be exposed as the user's Item Level.
- Added synthetic decoder tests for exact active-character match and rejection of a different name/server. The latest test commit is 9256e483ca64b63771b9557537e15c4fd35727cc.
- CI run #42 passed build and tests; publish was still running at the time of this log update. CI run #43 failed at Build before tests. Do not distribute an artifact from #43. Diagnose the build failure before proceeding.
- The latest verified downloadable release is build-42. A newer release must complete every publish/release step before replacing it.

### CI failure diagnosis and correction

- Run #43 failed because the active-character Gear Score test block had been inserted twice in `Aion2IdentityParserTests.cs`, causing seven CS0111 duplicate-member compile errors. The application projects themselves compiled successfully.
- Removed the second duplicate block in commit f92431abcf7e21750ab52b5223da41175bb357cb. A new CI run is expected; verify its build, tests and publish before calling this fixed or distributing a new EXE.
- Run #42 completed successfully, including self-contained publish, artifact upload and release publication. Its verified EXE is available as build-42.
