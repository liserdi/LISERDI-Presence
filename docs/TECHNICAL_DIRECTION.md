# Technical direction

## Product target

See `docs/PRODUCT_SCOPE.md` for the accepted product scope. The current v0.3.0 is a development baseline, not the final behavior.

## Layers

`Liserdi.Presence.Core` must not depend on WPF, Discord, Npcap, or any specific game protocol. It contains game-agnostic models, normalized presence fields, and interfaces.

`Liserdi.Presence.App` owns Windows-specific behavior, settings, UI, Discord IPC, and lifecycle.

Each supported game should be added as an adapter implementing common game-state contracts. AION 2-specific data acquisition must not leak into the generic UI or Discord publisher.

## AION 2 data-source gate

Candidate sources, in preferred order:

1. Official/documented game API or supported local interface.
2. Public character/profile lookup, only for fields actually exposed and only with user consent. A public profile alone does not identify which of several characters is currently active.
3. Other local observation only after explicit review of current game rules, anti-cheat implications, privacy impact, and reliability.

Research findings and references are recorded in `docs/DATA_SOURCE_RESEARCH.md`. The public NCSOFT character endpoints observed by the community provide public profile data, but do not establish which character is active in the local game session and are not documented as a stable public developer API.

A third-party Global EU Rich Presence implementation uses Npcap for automatic session identity. That is evidence of a technical route, not permission to use it. NCSOFT's reviewed Code of Conduct does not explicitly authorize passive packet capture. Therefore this project must not add Npcap, packet capture, or game-protocol parsing without a separate explicit compliance review.

The next permitted experiment is ordinary Windows process metadata, especially the main window title, on a live Global EU session. This must not involve memory reads, injection, hooks, game-file access, packet capture, or elevated access. If it does not reveal a reliable active identity, stop and report the limitation.

No process-memory inspection, injection, hooks, game-file modification, gameplay automation, packet sending/decryption, or anti-cheat bypass.

If a reliable, acceptable active-character source is unavailable, report that limitation. Do not substitute a manually selected class or present guessed values as detected facts.

## Presence model

- The game adapter produces a normalized snapshot of only known values.
- User settings determine which optional fields are published.
- Missing or stale values are omitted, not guessed.
- All descriptive values must pass through a centralized Ukrainian localization layer before Discord publication; never use English source text as a fallback.
- The default presence contains AION 2, detected class, and class emblem only.
- Do not publish session timestamps, duration, PID, process state, or character level.

## Discord

Use Discord's local IPC / Rich Presence mechanism. Never read browser storage, Discord authentication tokens, or credentials. Application ID is public configuration, not a secret. Presence must be cleared when the game closes or the application exits.

The per-activity large image is distinct from the Discord application's global icon. Prefer the official class emblem as the per-activity primary image and verify rendering in Discord Desktop.
