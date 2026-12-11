# AION 2 active-character data source research

**Research date:** 2026-12-11  
**Target client:** AION 2 Global / Steam EU (the user's current environment)  
**Decision status:** No compliant automatic active-character source has been approved yet.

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

### 5. NCSOFT policy

NCSOFT's AION 2 Code of Conduct prohibits third-party programs/devices used to interfere with its games/services or gain an unfair advantage, with examples including macros/botting and modifying client/server programs. The reviewed wording does not explicitly classify passive packet capture either as permitted or prohibited.

Because there is no explicit permission for this particular use, LISERDI Presence must not assume packet capture is acceptable. Do not add Npcap, raw socket capture, protocol parsing, packet decryption, or any equivalent network-observation mechanism without a separate, explicit compliance review. This project must not risk the user's game account merely to enrich Discord status.

Reference: https://help.plaync.com/faq/aion2global?faqNo=7164

## Approved implementation boundary

Allowed to investigate next:
- Read only ordinary Windows process metadata already exposed by documented OS APIs, such as process name and main window title.
- Check whether the title contains a reliable active-character identity on the user's actual Global EU client.
- If it contains a verified character name, use the public character lookup only as a secondary source for fields actually exposed; treat the profile as potentially stale and never assume it is the active character without matching identity.
- If no reliable identity is exposed, stop and report the limitation.

Not approved:
- Process memory reads, injection, hooks, game-file reads/modification, automation, anti-cheat bypass.
- Npcap or any passive/active packet capture or game-protocol inspection without explicit compliance review.
- Selecting a character/class manually as a hidden fallback.
- Guessing the active character from cached profiles, last-used characters, launcher history, or account assumptions.

## Current conclusion

At this point, process-name detection is the only source implemented in LISERDI Presence. It detects that AION2 is running, not which character is active. The public profile API cannot fill that gap. The app now reads the ordinary Windows main-window title through the standard process API and displays it locally for diagnosis only; it is not sent to Discord. Verify this on a live Global EU session. If the title does not expose a reliable character identity, automatic character detection remains blocked pending an officially supported or otherwise explicitly acceptable source.
