# Technical direction

## Product target

The current development target is LISERDI Presence 0.4.0: a local-first Windows x64 companion that automatically detects the active AION 2 character and publishes a configurable Ukrainian Discord Rich Presence. The accepted product goals are in docs/PRODUCT_SCOPE.md.

## Layers

- Liserdi.Presence.Core must remain game-agnostic. It must not depend on WPF, Discord, Npcap or a specific game protocol.
- Liserdi.Presence.Aion2 owns AION 2-specific passive capture, TCP flow tracking, frame/protocol decoding and NCSOFT public website API access.
- Liserdi.Presence.App owns Windows/WPF lifecycle, local settings, presentation and Discord IPC.
- Discord consumes normalized snapshots only; it does not parse game packets or call NCSOFT endpoints directly.

## Npcap capture

The user selected a passive Npcap prototype on 2026-12-11 after reviewing current AION 2 community tools that use it. This is user approval to pursue the engineering approach, not authorization from NCSOFT and not a guarantee of zero ban risk. NCSOFT's reviewed policy does not name passive Npcap explicitly but contains broader prohibitions for unauthorized tools that interfere with or circumvent protections.

Implementation:
- Npcap is installed separately; its driver is not bundled with the app.
- The current SharpPcap/libpcap integration uses the WinPcap-compatible wpcap.dll loading path. During installation, keep "Install Npcap in WinPcap API-compatible Mode" enabled. Current Npcap releases default this option to enabled.
- Capture opens adapters in non-promiscuous mode and initially filters TCP. Until the game flow is identified, payload inspection is transient and bounded in memory. After heartbeat-based detection, the BPF filter is narrowed to the identified server endpoint; it widens again after a quiet period to catch reconnects.
- Raw pcap recording is not implemented or enabled. Nothing is written to disk or uploaded.
- AION 2 self-character, map-load and party-roster records are parsed in the AION 2 adapter only. The decoded snapshot contains active character name/class/server, map ID, party size and the active character's Gear Score when a party-roster entry matches exact name, server ID and class.
- Do not send, inject, replay or modify packets. Do not inspect process memory, inject code, use hooks, read/modify game files, automate gameplay or bypass anti-cheat.

Official installation reference: https://npcap.com/guide/npcap-users-guide.html

## NCSOFT public API

Use only public website endpoints with no login/token:
- Character search by name/region.
- Character info and equipment endpoints for exact character ID + server ID + region.
- Daevanion detail endpoint for a board ID, loaded sequentially on demand.

These are reverse-engineered website endpoints, not a guaranteed stable public developer API. The active character must first be identified locally by the game session. Only then may profile lookup enrich that exact identity. The API client uses exact character-name/server matching, bounded response size, in-memory cache, per-host pacing, cancellation on character switch and limited retry handling for 429/503.

Preserve full raw info/equipment JSON in memory so this version does not discard unmodelled API fields. Keep those raw responses in the app's local data views. Do not send entire API responses to Discord.

## Presence model

- Npcap adapter emits validated normalized values; missing/stale values are omitted.
- NCSOFT API enriches profile, stats, titles, rankings, equipment, skills, pet/wings and Daevanion information.
- Current live fields: identity name/class/server, map ID, party size. Public profile fields include faction and Combat Power when provided.
- Item Level is read from the NCSOFT `stat.statList[]` entry with `type == "ItemLevel"`. If absent, Gear Score can be read from a matched active-character party entry; it is omitted when the roster lacks the active character or the field is invalid. Gathering/crafting activities and verified Ukrainian map-name resolution are not implemented yet. Do not infer them from incomplete values.
- All descriptive values must pass through explicit Ukrainian localization before Discord publication; never pass English source strings through as fallback.
- Default Discord presence contains AION 2, detected class and verified class emblem. Optional supported fields are controlled by independent checkboxes.
- Do not publish session timestamps, duration, PID, process state or character level.

## Stability

- Bound candidate-flow buffers, number of tracked TCP flows, TCP reassembly queues, frame/bundle sizes and decompression depth.
- Catch malformed packets at the capture callback boundary so an invalid frame cannot take the capture thread down.
- Clear stale character presence when the AION2 process closes; clear Discord IPC activity on app exit.
- Preserve API cancellation and identity matching so a delayed profile from a previous alt cannot overwrite the currently active character.
- Automated tests should use synthetic frames and mocked HTTP responses; never require live Npcap or NCSOFT credentials in CI.
- A successful CI build verifies compilation/tests/publishing only. Live Global EU behavior and Discord Desktop image rendering still require manual validation.

