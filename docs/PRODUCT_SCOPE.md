# LISERDI Presence — accepted product scope

**Status:** Approved for development on 2026-12-11  
**Current implementation baseline:** v0.3.0  
**Target:** Stable Windows x64 application with configurable AION 2 Discord Rich Presence.

## Product goal

LISERDI Presence should automatically show which AION 2 character is currently being played. The player may switch between main characters and alts; the app must follow the active character without asking the user to select a class.

## Required default Discord presence

- Activity title: **AION 2**.
- Character's actual class name, displayed in Ukrainian.
- Matching official AION 2 class emblem as the primary Rich Presence image where Discord's asset model permits it.
- No session duration or start timestamp.
- No process-running/status text.
- No PID.
- No character level.

The class and emblem must update automatically when the active character changes.

## Ukrainian localization — mandatory

All user-visible Discord Rich Presence text must be Ukrainian, regardless of the game's client language or the source language of its data.

- Translate/localize class names, character activity descriptions, faction names, location and dungeon names, and every optional field before sending activity to Discord.
- Use a centralized, explicit localization dictionary keyed by stable game identifiers or normalized source values; do not scatter translations through UI or IPC code.
- English source strings must never be passed through to Discord as a fallback.
- If a value has no verified Ukrainian translation, omit that field rather than displaying its English original, a guessed translation, or a placeholder.
- Proper names that are intentionally unchanged (for example, the game title **AION 2** or a character's chosen name) may remain as-is; all descriptive labels and generated phrases remain Ukrainian.
- The app's own interface, settings, validation messages, and errors must also be Ukrainian.

## Optional fields

Each optional field has its own checkbox in the app settings:

- Character name.
- Server and region.
- Current location / dungeon.
- Combat Power.
- Item Level.
- Faction.
- Party size.
- Gathering activity.
- Crafting activity.
- Group activity.

Defaults should be conservative: only the required game title, automatically detected class, and class emblem are enabled. Optional fields should start disabled.

If an enabled field is unavailable or has no verified Ukrainian localization, omit it from Discord rather than displaying a placeholder, English original, or guessed value.

## UX requirements

- No manual class selector.
- No session timer in the app's primary status or Discord presence.
- Simple settings grouped into Character, World, and Activity sections.
- Independent checkboxes for optional presence fields.
- Application ID remains local configuration. Never request Client Secret, OAuth token, Discord token, or password.
- Preserve settings across upgrades.
- Explain when a selected field cannot be supplied by the current data source.
- Keep the app local-first and avoid telemetry or accounts.
- All app UI, settings, validation and errors are Ukrainian.

## Automatic character identification

The app must identify the currently active character from a reliable, acceptable source. Public character-profile lookup is not sufficient on its own when multiple characters exist, because it does not establish which character is currently logged in.

Candidate data sources must be evaluated in this order:
1. Official/documented API or supported local interface.
2. Public NCSOFT profile lookup for fields actually exposed there, after a reliable active-character identity is obtained.
3. Other local observation only after explicit review of NCSOFT rules, anti-cheat implications, privacy, and technical reliability.

Do not use process-memory inspection, injection, hooks, game-file modification, automation, packet sending/decryption, or anti-cheat bypass. Do not assume passive packet capture is permitted. Do not add Npcap or packet capture without an explicit compliance review.

If no compliant reliable source can identify the active character, document the limitation and stop short of pretending automatic class detection works. Do not reintroduce manual class selection as a silent fallback.

## Discord presentation

Use Discord Rich Presence through local IPC. The class emblem should be the primary activity image if Discord supports the chosen asset URL/asset configuration. The Discord application's global icon is static and is not the same as per-activity artwork. Verify the actual result in Discord Desktop.

## Stability and release criteria

A release is considered stable only when:
- Windows x64 build and all automated tests pass.
- Settings save/load and migration are tested.
- Discord IPC connects, reconnects, updates, and clears cleanly.
- Active character and class detection is verified against character switching.
- Optional field toggles correctly control output and unavailable values are omitted.
- Every displayed descriptive value is verified to be Ukrainian; English source values are localized or omitted.
- The class image is verified in Discord Desktop.
- No prohibited or unreviewed game access technique is included.
- README and project log accurately describe the shipped capabilities.
