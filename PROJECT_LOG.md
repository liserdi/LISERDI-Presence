# LISERDI Presence — project log

## Current baseline

- Repository: liserdi/LISERDI-Voice (existing private repository repurposed for this app).
- Current baseline: v0.3.0 development build. The safe Windows main-window-title diagnostic is implemented in application commit `aa224bd` and included in release target `244aeec`. GitHub Actions Windows build run #13 completed successfully for that target (restore, build, tests, self-contained Windows x64 publish, artifact upload, and prerelease publication all succeeded). Release: `build-13`.
- Platform: Windows 10/11 x64, .NET 10, WPF.
- Existing verified implementation: AION 2 process detection, local session timer, Discord Rich Presence over local IPC, local Application ID and manually selected class, official AION 2 class emblems as Discord small images.
- Manual verification still required: confirm the class emblem actually renders in Discord Desktop on the user's PC.
- The current v0.3.0 is a development baseline, not the agreed final product.

## Agreed product direction (2026-12-11)

The user approved moving forward with a configurable, automatic AION 2 Rich Presence. Treat `docs/PRODUCT_SCOPE.md` as the accepted scope.

Core Discord presence:
- Activity/application title: AION 2.
- Automatically identify the character currently active in the running game session.
- Show that character's actual class name and matching existing official class emblem.
- All descriptive Rich Presence text must be Ukrainian, independently of the game's English client language.
- Centralize localization in an explicit dictionary keyed by stable identifiers/normalized source values. Never pass English source strings through as fallback.
- If a displayed value has no verified Ukrainian translation, omit that field. Proper names intentionally retained (such as AION 2 and the player's chosen character name) are exceptions.
- The app interface, settings, validation messages, and errors must also be Ukrainian.
- Do not show session duration/timestamps, process state, PID, or character level.
- Do not ask the user to choose a class manually. Character switching between mains/alts must update the class automatically.

Optional fields controlled by independent user checkboxes:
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

Settings must be local, persistent, and default to a minimal presence. A field is shown only when enabled, its value is actually available, and a verified Ukrainian localization exists. Never invent or infer a value from weak signals.

## Data-source research (2026-12-11)

See `docs/DATA_SOURCE_RESEARCH.md` for the detailed source review. Additional review found no documented public online/active-session field and no approved local game-log identity source.

- The public NCSOFT character search/profile endpoints expose public character information but do not identify which character is currently logged into the local game session. The community API schema documents profile fields such as name, level, class, race, server, Combat Power, title and profile image, but no verified online/active-session field. The endpoints are observed/reverse-engineered, not a guaranteed stable developer API.
- A local `breadcrumb.log` path is documented by an independent AION 2 status guide for connection-flow diagnostics (for example, teleport/login-server transitions), not as a source of character identity. Reading game files/logs is outside the approved project scope, so it is not an implementation candidate.
- A third-party Rich Presence project reports Global EU automatic character detection but requires Npcap/network capture. This is not an approved implementation path for LISERDI Presence.
- NCSOFT's reviewed Code of Conduct broadly prohibits third-party tools that interfere with the service or provide unfair advantage. It does not explicitly authorize passive packet capture. Do not infer permission.
- Next safe experiment: the published `build-13` app reads and displays only the ordinary Windows main-window title locally; this title is not sent to Discord. Check it on a live Global EU client. The third-party project's window-title identity detection is documented for Taiwan, while its Global EU detection relies on game-session messages. If the Global title does not provide reliable active identity, do not fabricate detection or silently fall back to manual selection.

## Data-source and safety gate

- Preferred sources: official/documented APIs or supported local interfaces; public character profiles only for fields they actually expose and with user consent.
- The public profile alone cannot identify which of several characters is currently logged in. Do not silently assume the selected character.
- Do not implement memory reading, injection, hooks, game-file modification, gameplay automation, packet sending, packet decryption, or anti-cheat bypass.
- Passive packet capture is not assumed permitted by NCSOFT. Do not add Npcap or packet parsing unless an explicit compliance review establishes an acceptable basis.
- If automatic active-character identification cannot be achieved through an acceptable source, report the limitation honestly; do not fall back to manual class selection without asking the user.

## Implemented (baseline)

- .NET 10 / WPF solution and game-agnostic core library.
- Process-name detection for AION2.
- Local session timer (must be removed from Discord presence; UI simplification is part of next implementation).
- Discord IPC client: Windows named-pipe discovery, RPC handshake, SET_ACTIVITY, and clear activity.
- Discord Application ID and selected AION 2 class saved locally in %LOCALAPPDATA%/LISERDI/Presence/settings.json.
- Eight official class emblems sourced from the AION 2 static CDN.
- GitHub Actions restore, build, test, self-contained Windows x64 publish, artifact upload, and prerelease. Latest verified run: #13 for commit `244aeec`, published as `build-13`.
- Current CI run #10 completed successfully for the localization-requirement commit.

## Not implemented / not yet verified

1. Automatic active-character identification from a compliant, reliable source.
2. Verify the newly added local window-title diagnostic on the user's Global EU client.
3. Automatic class name and class emblem updates when switching characters.
4. Ukrainian localization dictionary and validation preventing English fallback values in Discord.
5. User-configurable checkboxes for optional Rich Presence fields.
6. Removal of manual class selection and session timer from the user-facing experience and Discord activity.
7. Optional data-source implementations and their privacy/compliance review.
8. Manual verification of the class emblem in Discord Desktop on the user's PC.
9. Full runtime validation on the user's PC for the current baseline.

## Engineering rules

- Keep core game-agnostic; add games through adapters.
- Local-first. No telemetry, accounts, or gameplay uploads.
- Keep the existing Discord local IPC approach; never read Discord tokens, browser storage, or credentials.
- Keep official game assets only; do not generate replacement artwork.
- Use this single shared log. Do not create separate assistant changelogs.
- Commit to main unless the user explicitly requests otherwise.
- Mark tasks complete only after tests/build or a documented manual check.

## Delivery

- Output: artifacts/publish/LISERDI-Presence.exe.
- Self-contained; no separate .NET runtime is needed.
- Not code-signed; SmartScreen may show an unknown-publisher warning.

## Repository transition

The user explicitly authorized replacing the root tree of liserdi/LISERDI-Voice with LISERDI Presence. The old voice source, workflows, vendor code, runtime scripts, and third-party notices are not to remain on main. The pre-transition commit is retained in Git history and the backup branch archive/voice-app-before-presence-2026-12-11.
