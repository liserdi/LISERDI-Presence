# AION 2 active-character data source research

**Research date:** 2026-12-11  
**Target client:** AION 2 Global / Steam EU (the user's current environment)  
**Decision status:** A passive Npcap implementation and read-only NCSOFT public API client are now present in the 0.4.0 development build. NCSOFT has not been found to explicitly approve passive capture; this is not a guarantee of no-ban risk. Live Global EU validation is still pending.

## Findings

### 1. NCSOFT public character profile

The public Global character search/profile endpoints can return profile data such as character name, class, race/faction, server, Combat Power and other published profile fields. Community-maintained API documentation describes the observed endpoints:

- Character search: `https://api-search.plaync.com/aion2global/search/v2/character`
- Character profile: `https://aion2.plaync.com/api/character/info`
- Character equipment: `https://aion2.plaync.com/api/character/equipment`

These endpoints are observed/reverse-engineered from the official website, not a documented, guaranteed-stable developer API. The profile lookup requires a character identity and server/region. It does not tell a local companion which of several characters is currently logged into the running game. Therefore it cannot independently satisfy automatic active-character detection.

Reference: https://github.com/axsddlr/aion2_api/blob/main/docs/API.md  
Official public character page: https://aion2.plaync.com/en-us/characters/index

### 2. Public profile fields do not identify an active session

The community-maintained API reference lists the documented character profile fields as name, level, class, race, server, Combat Power, title and profile image. It does not document an online flag or a field identifying the character currently connected from a local client. This does not prove that no undocumented field exists, but there is no verified field that would allow LISERDI Presence to poll a saved alt roster and select the active character safely.

Reference: https://github.com/axsddlr/aion2_api/blob/main/docs/API.md

### 3. Local breadcrumb log

An independent AION 2 status guide documents the path `%LOCALAPPDATA%\\NCSOFT\\NccrData\\com.ncsoft.aion2global` and describes `*.breadcrumb.log` entries such as `Flow.Teleport` and `Flow.LoginToLoginServer` for diagnosing connection transitions. The cited example does not establish that the log contains character identity or class data.

More importantly, reading game files/logs is outside the approved implementation boundary for this project. Do not add a breadcrumb-log reader as a workaround.

Reference: https://aion2status.com/en/lag-disconnects/

### 4. Existing third-party Rich Presence implementation

A public AION 2 Rich Presence project reports automatic character/class/location detection on Global Steam EU, but explicitly lists Npcap as a prerequisite for Global automatic character data detection. Its README explains that character identity and other fields are received from game-session messages. It reports a different, limited window-title approach for Taiwan; that is not evidence that the Global client title exposes the active character.

This establishes that a technically working community approach exists, but it relies on network capture. It does not establish NCSOFT authorization or make that approach suitable for this project.

Reference: https://github.com/KaiiZzeR971/AION-2-Discord-Rich-Presence

### 5. Passive Npcap capture used by existing AION 2 tools

Multiple current Global AION 2 community tools publicly require or use Npcap:
- A2Tools states that it requires Npcap and describes its method as passive parsing of unencrypted packets sent by the game server, without memory scanning or game-file modification.
- The open-source AION2 DPS Meter for Global EU/NA labels its capture passive, requires Npcap, and says it does not read game memory or send data to the game.
- A separate AION 2 Discord Rich Presence project lists Npcap as a requirement for automatic character-data detection on Global.

This is strong evidence that Npcap-based passive observation is a real and commonly used technical approach in the AION 2 community. It is not proof that NCSOFT has approved it or that no users have ever been sanctioned. One DPS Meter's own FAQ explicitly tells users that third-party tools may violate the terms and are used at their own risk.

References:
- A2Tools: https://www.a2tools.app/?lang=en
- AION2 DPS Meter: https://github.com/cyberbadger6969/aion2-dps-meter
- AION 2 Discord Rich Presence: https://github.com/KaiiZzeR971/AION-2-Discord-Rich-Presence

### 6. Character identity event and implementation constraints

The public AION2 DPS Meter source identifies a server-to-client self-character record (opcode `33 36` / `0x3336`) and emits a normalized event containing the local character's name, server ID, and class. Its protocol parser is part of a GPL-3.0 project. LISERDI Presence may use published protocol observations to guide independent implementation, but must not copy or port GPL implementation code unless a separate licensing decision is made.

The user selected the Npcap route for a passive-capture prototype on 2026-12-11, understanding that this is not an official NCSOFT endorsement and cannot guarantee zero account risk. The implementation must:
- Read only the AION 2 server-to-client flow, with the narrowest reliable capture filter.
- Never send, inject, replay, or modify game packets.
- Never inspect process memory, inject code, hook the client, change game files, or automate gameplay.
- Keep raw packet recording disabled and do not upload packet data or decoded identity.
- Publish only the minimum verified character name/class/server fields that are enabled by product settings.
- Keep Npcap as a separately installed prerequisite; do not bundle the driver with the app.
- Surface missing-driver and capture errors clearly in Ukrainian.

### 7. NCSOFT policy

NCSOFT's AION 2 Code of Conduct prohibits third-party programs/devices used to interfere with its games/services or gain an unfair advantage, with examples including macros/botting and modifying client/server programs. The reviewed wording does not explicitly classify passive packet capture either as permitted or prohibited.

Because there is no explicit permission for this particular use, the risk remains unresolved. The user has nevertheless selected a carefully limited passive Npcap prototype after reviewing current community tools. This must not be described as officially permitted or guaranteed safe. NCSOFT's policy lists use of unauthorized programs that circumvent technical protections or interfere with normal operations as a sanctionable category; the policy does not name passive Npcap capture specifically.

Reference: https://www.plaync.com/policy/operation/aion2global/en

## Current implementation status (2026-12-11)

The current code is in src/Liserdi.Presence.Aion2 and is isolated from the game-agnostic Core layer.

- Npcap capture uses SharpPcap with non-promiscuous interfaces. It initially filters TCP while searching for the AION 2 heartbeat, examines candidate payloads only in bounded memory and narrows the filter to the identified game endpoint after detection. It widens the filter again after the stream goes quiet to detect reconnects.
- Raw packet recording is not implemented. No packet data or decoded identity is uploaded.
- The independent decoder currently emits the active character name, class and server ID from the self-character record; map ID from map-load; and party size from party roster.
- The API client reads the exact active character's public profile and equipment, and exposes the complete JSON structures locally. Daevanion board details are requested sequentially on demand.
- CI run #34 passed build, tests, self-contained Windows x64 publish, artifact upload and prerelease creation. This does not replace live Global EU validation.

### Npcap installation compatibility

The current SharpPcap/libpcap integration uses the WinPcap-compatible wpcap.dll loading path. Keep "Install Npcap in WinPcap API-compatible Mode" checked during Npcap installation. Npcap's official guide states this option is enabled by default in versions 0.9985 and later. If "Restrict Npcap driver's access to Administrators only" is selected, opening capture devices requires elevation through the Npcap helper.

Official reference: https://npcap.com/guide/npcap-users-guide.html

## Selected implementation boundary

Selected prototype path:
- Passively capture only the AION 2 server-to-client TCP flow using Npcap, with the narrowest reliable filter.
- Independently parse only the self-character identity event needed to obtain name, class, and server.
- Keep raw packet files off by default; never upload traffic or decoded identity data.
- Install Npcap separately and surface a clear Ukrainian diagnostic when it is missing.
- If the flow or identity cannot be decoded reliably, report the limitation rather than guessing.

Not approved:
- Process memory reads, injection, hooks, game-file reads/modification, automation, anti-cheat bypass.
- Packet sending, injection, replay, packet modification, or traffic capture beyond the narrow AION 2 server-to-client flow.
- Selecting a character/class manually as a hidden fallback.
- Guessing the active character from cached profiles, last-used characters, launcher history, or account assumptions.

## Current conclusion

The 0.4.0 development build includes a passive Npcap adapter, self-character identity parsing, map/party decoding, the public NCSOFT API client and a reworked WPF/Discord flow. CI run #34 passes. The remaining critical proof is a live Global EU test on the user's PC; NCSOFT approval and zero-ban safety are not established.


## Verified map names and instance context — 2026-12-12

The map-load record `21 36` carries the map identifier in its second `u32` and a separate content-type byte at body offset 43. The public AVION2 protocol reference labels content codes as follows: 0 = open world; 12 = reload inside the current instance; 30 = sealed dungeon (with an explicit exception for Altgard map 1110 reached through a Spacetime Rift); 37/38/40/65 = stronghold; 72/80 = other instances; 79 = expedition. The same content code is announced in `47 36` before map load.

Reference: https://avion2.app/protocol/ (sections “21 36 — Map load”, “Instances”, and “Map ids”; protocol revision dated 2026-11-05).

A small hand-maintained catalogue has been added to `Aion2MapCatalog`. It contains manually maintained Global map-ID/name pairs for the currently listed Expedition and Transcendence locations, Abyssal Forge: Ludra, and two known open-world zones. Modes that share a location name resolve to the same readable name. Unknown map IDs deliberately produce no location text; the application must never display an unhelpful raw map number as the location label.

Reference for the current dungeon names and primary map IDs: https://aion2.gg/database/dungeons (EU/NA Steam client data, build 26429009 extracted 2026-11-05). Individual records include:
- Krao Cave: https://aion2.gg/database/dungeons/krao-cave-600002
- Urugugu Canyon: https://aion2.gg/database/dungeons/urugugu-canyon-600011
- Fire Temple: https://aion2.gg/database/dungeons/fire-temple-600021
- Draupnir: https://aion2.gg/database/dungeons/draupnir-600031
- Vakron Sky Island: https://aion2.gg/database/dungeons/vakron-sky-island-600071
- Ferocious Horn Den: https://aion2.gg/database/dungeons/ferocious-horn-den-600091
- Deus Research Base: https://aion2.gg/database/dungeons/deus-research-base-600053
- Shattered Arkanis: https://aion2.gg/database/dungeons/shattered-arkanis-600063
- Abyssal Forge: Ludra: https://aion2.gg/database/dungeons/abyssal-forge-ludra-600082
- Depository of Fates: https://aion2.gg/database/dungeons/depository-of-fates-easy-910041

The `31 8D` / `33 8D` records describe actual gathering-node interactions. The runtime now checks the active map context before publishing “Збирає ресурси”; that activity is suppressed while inside an instance/dungeon, so opening/collecting dungeon rewards does not mislabel the whole Discord status. Crafting activity remains independent.

Discord renders Rich Presence as three primary lines (application name, details, state) and does not support a reliable extra line break inside state. The state is therefore a compact single line with class, nickname and abbreviated Combat Power prioritized. Full enabled character details are placed in the hover tooltip on the class image. The desktop preview uses the same state formatter as the Discord IPC payload.

## Implementation and validation status

- Added nullable map content code to the session model and parsed it from map-load records at body offset 43.
- Added a verified map-name catalogue; unknown IDs are omitted from Rich Presence.
- Suppressed gathering activity in detected instances and cleared activity when the map context changes.
- Kept Discord character state on one compact line (Discord does not render internal line breaks), prioritizing class, nickname and Combat Power; full details are available in the class-image hover tooltip.
- Added synthetic tests for map-load content parsing, known dungeon names, unknown-ID suppression, and instance/Altgard classification.
- Synthetic CI and a live Global EU gameplay check are required before claiming the behavior is fully verified. In particular, test entering an expedition, collecting the Odyle reward, and returning to open world.


## Ukrainian location labels — 2026-12-12

The English client names remain stored beside a Ukrainian display name in `Aion2MapCatalog`. Rich Presence now uses Ukrainian names for every mapped dungeon and the two mapped open-world zones (Verteron and Altgard). This is an in-app translation maintained by LISERDI Presence; it is not represented as an official NCSOFT Ukrainian localization. The Ukrainian Aion2.gg database currently lists these destination names in English, while its interface/content organization is Ukrainian.

References:
- Ukrainian Aion2.gg dungeon index, preserving the English destination names: https://aion2.gg/ua/database/dungeons
- Ukrainian Aion2.gg zone index: https://aion2.gg/ua/database/zones
- Community Ukrainian localization project (separate game modification; not bundled or copied): https://kaptanreis.itch.io/aion-2-ukrainian-localization

Current LISERDI Presence translations:
- Krao Cave — Печера Крао
- Urugugu Canyon — Каньйон Уругугу
- Fire Temple — Храм Вогню
- Draupnir — Драупнір
- Dying Dramata's Nest — Гніздо Вмираючої Драмати
- Deus Research Base — Дослідницька база Деус
- Shattered Arkanis — Зруйнований Арканіс
- Vakron Sky Island — Небесний острів Вакрона
- Abyssal Forge: Ludra — Плавильня Безодні: Лудра
- Ferocious Horn Den — Лігво Лютого Рогу
- Cradle of Nihility — Колиска Небуття
- Hall of Illusion — Зала Ілюзій
- Azure Breath Island — Острів Лазурового Подиху
- Citadel of the Fallen Daeva — Цитадель Полеглого Даева
- Depository of Fates — Сховище Доль
- Verteron — Вертерон
- Altgard — Альтґард

The English names remain available through `GetName`; `GetNameUk` and `GetLocationLabelUk` return the Ukrainian display text. Tests cover both source and display names so a future translation adjustment cannot accidentally change map-ID resolution.
