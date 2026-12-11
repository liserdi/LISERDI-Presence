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

The user selected passive Npcap capture on 2026-12-11 after reviewing several existing AION 2 tools that publicly require or use it. This is permission from the user to pursue the technical approach, not authorization from NCSOFT and not a guarantee of zero ban risk. NCSOFT's current policy does not specifically mention passive packet capture, but it does list unauthorized programs that circumvent technical protections or interfere with normal operations as sanctionable.

Implementation boundary:
- Use a read-only Npcap capture adapter for the AION 2 server-to-client session. Keep the capture filter as narrow as technically reliable and lock it to the game flow as soon as identified.
- Do not send packets, inject/replay traffic, modify packets, inspect process memory, inject code, use hooks, read/modify game files, automate gameplay, or bypass anti-cheat.
- Raw packet recording is off and not part of normal operation. No packet data or decoded player identity is uploaded.
- Keep the capture mechanism and AION 2 protocol parser isolated from Core's game-agnostic contracts and from the Discord publisher.
- Check Npcap availability at runtime. Npcap is installed separately and is not bundled with the app.
- Build an independently implemented, minimal parser for the self-character identity event only. Do not transplant implementation code from GPL-3.0 DPS Meter projects into this repository without an explicit license decision.

The ordinary Windows main-window-title read remains a harmless diagnostic fallback, but it is no longer the primary Global EU identity strategy.

No process-memory inspection, injection, hooks, game-file modification, gameplay automation, packet sending/replay/decryption, or anti-cheat bypass.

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
