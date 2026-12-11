# Technical direction

## First release scope

The first release is deliberately small:

- Detect whether `AION2.exe` is running.
- Track the local session start while this app is running.
- Show a compact status window.
- Publish only generic game/session information to Discord once local IPC integration is added.

## Layers

`Liserdi.Presence.Core` must not depend on WPF, Discord, Npcap, or any specific game protocol. It contains game definitions, snapshots, and interfaces.

`Liserdi.Presence.App` owns Windows-specific behavior, settings, UI, Discord IPC, and lifecycle.

Each future game should be added as an adapter implementing common game-state contracts. AION 2-specific parsing must not leak into the generic UI or Discord publisher.

## Data source gate

Candidate sources, in preferred order:

1. Official/documented game API or supported local interface.
2. Public character/profile lookup, only for public profile fields and only with user consent.
3. Other passive local observation only after an explicit review of the current game rules, anti-cheat implications, and privacy impact.

No packet decryption, anti-cheat bypass, process-memory inspection, injection, or gameplay automation is part of the initial scope.

## Discord

Use Discord's local IPC / Rich Presence mechanism. Never read browser storage, Discord authentication tokens, or credentials. Application ID is public configuration, not a secret. Presence must be cleared when the game closes or the application exits.
