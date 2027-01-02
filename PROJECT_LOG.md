# LISERDI Presence — project log

## Current verified status — 2027-01-02

- Main source repository: `liserdi/LISERDI-Presence`, public, branch `main`.
- Release/data repository: `liserdi/LISERDI-Presence-Releases`, public, branch `main`.
- Latest application release: [v0.4.269](https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.269), compact `LISERDI-Presence-Net10.exe`, 1,039,998 bytes. Requires .NET 10 Desktop Runtime x64.
- Windows build #269 succeeded: Restore, Build, Test, compact publish and release publication. Test totals: Core 2, AION2 168, App 53; 223 passed, 0 failed, 0 skipped. SHA-256: `ff760385b0e0ef5e53172f1f599865edf9df2660ea016115608daf15bfce45f3`.
- Coupon monitor: every 30 minutes. Latest verified run #78 succeeded with 7 tests, 0 source errors, 3 confirmed active codes. No new code was found during that run.
- Twitch Drops monitor: hourly. Latest verified run #83 succeeded with 8 tests, 4 sources checked, 0 source errors. It published two separate Global campaigns, each with all 7 reward tiers and official Steam Community links:
  - `Holidays in Atreia — Season 2 Twitch Drops`: watch window ends 2027-01-06 07:59 UTC; claim deadline 2027-01-20 07:59 UTC.
  - `Holiday Twitch Drops`: watch window begins 2026-12-30 17:00 UTC, ends 2027-01-06 07:59 UTC; claim deadline 2027-01-20 07:59 UTC.
- Both monitors now rebuild and automatically publish the client JSON in `LISERDI-Presence-Releases/data/` using `PRESENCE_RELEASES_TOKEN`. Feed publication is independent of ChatGPT and of the user's computer. Community trackers remain discovery-only; unverified candidates are not published as active data.
- App behavior: both feeds refresh at startup and every 15 minutes while the app is running. New coupon and Twitch Drops campaigns generate Windows tray notifications. Feed data changes do not require a new EXE.
- Both JSON feeds now expose a separate `checkedAtUtc` timestamp, advanced once per hour even when the list content is unchanged. The app displays this as "Джерела перевірено сервером" separately from the last content update. Twitch run #86 verified this behavior: 9 tests passed, 4 sources checked, 0 errors; checkedAtUtc was published at 2027-01-02T07:41:58Z.
- Current client feeds: 3 coupon codes; 2 Twitch Drops campaigns.
- The older baseline below is a historical snapshot and is superseded by this section.

## Historical baseline snapshot

## Current baseline

- Repository: `liserdi/LISERDI-Voice`, private, primary branch `main`.
- `main` is the single active integration branch; use the live branch ref and workflow history as the source of truth.
- Product version is generated at publish time as **0.4.<GitHub Actions run number>**; the source project retains 0.4.0 as its local development default.
- Latest verified CI: Windows build run **#191**, successful.
- Latest public release: [v0.4.191](https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.191).
- Download: [LISERDI-Presence.exe](https://github.com/liserdi/LISERDI-Presence-Releases/releases/download/v0.4.191/LISERDI-Presence.exe).
- EXE size: 75,751,845 bytes (~72.2 MiB); compact .NET 10 variant: 1,019,518 bytes (~0.97 MiB). Both assets were published in v0.4.191.
- Latest source commit: `82e5c9a12c3d6b52e5b452296cd94acd29ed7246`.
- EXE is self-contained and not code-signed. Npcap is a separate prerequisite and is not bundled.
- CI proves compile/tests/publish only. Live Global EU capture, live NCSOFT API behavior on the user's PC, real Gear Score roster matching, and actual Discord class-image rendering remain manual validation items.

## Product requirements

- Automatically detect the character currently active in AION 2, including switching between mains/alts.
- Show AION 2 and the actual class in Ukrainian, with a verified official class emblem as the primary Rich Presence image.
- No manual class selector; show one stable elapsed session timer in Discord, without exposing PID, process state or character level.
- Optional independent Discord fields: character name, server/region, location/dungeon, Combat Power, Item Level and faction.
- Defaults remain minimal. Missing or unverified values are omitted, never guessed or English-passed-through.
- Only the character overview and Discord settings are exposed in the app. Public API enrichment remains internal and is used only for Discord-supported values.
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
  - Item Level from the NCSOFT `stat.statList[]` entry where `type == "ItemLevel"`.
  - Fallback Gear Score from the party roster only when the row matches the active character's exact name, server ID and class. If both sources are absent, Item Level is left empty.
- Npcap starts with a broad TCP BPF filter while identifying the game flow, inspects packet payloads transiently in bounded memory, then narrows to the identified endpoint. When the stream is quiet it widens the filter again to find reconnects.
- No raw pcap recording, no packet uploads, and no game-bound network writes.

### NCSOFT public API

- Read-only public website endpoints: exact character search and character info only. Separate equipment and Daevanion detail requests are not used.
- Exact character-name + server ID matching after Npcap establishes the active identity.
- In-memory cache, per-host request pacing, bounded response sizes, retry only on 429/503, and cancellation when the character changes.
- Public API enrichment stays internal. Typed accessors expose only values needed by the Presence overview and selected Discord fields, such as server, faction and Combat Power.
- Equipment, skills and Daevanion data are not exposed as app features because they do not serve the Presence purpose.
- API is reverse-engineered from public website endpoints, not a documented/stable developer API.

### WPF / Discord

- UI sections: Presence overview and Settings. No profile, equipment, Daevanion or raw API browser.
- Manual class selection removed. No session timer in UI.
- Settings include Application ID and independent optional-field checkboxes.
- Discord IPC remains local. Activity sends Ukrainian class/details plus selected values currently supported (character name, server, Combat Power, Item Level, faction and map ID).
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
4. Item Level reads from the NCSOFT stat list and falls back to the active member's matched roster Gear Score. Both sources require live Global EU confirmation.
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
- Keep the app local-first: no telemetry, accounts or gameplay uploads. The update checker makes a normal HTTPS request to the public GitHub Releases API and downloads only the published executable; it sends no game or identity data.
- Source repository stays private: liserdi/LISERDI-Voice.
- Public binary distribution repository: liserdi/LISERDI-Presence-Releases. It is limited to release notes, the self-contained executable and SHA-256 checksum assets; never copy source files into it.
- Never read Discord tokens, browser storage, OAuth credentials or passwords.
- Keep official game assets only; no generated replacement artwork.
- Use this file as the single shared project log; do not create another changelog.
- Commit to main unless the user asks otherwise.
- Mark tasks complete only after CI or a manual check supports the claim.
- Release artifact: LISERDI-Presence.exe, self-contained Windows x64.

## Latest progress — 2026-12-11

- Passive Npcap adapter, AION 2 session decoder, NCSOFT public API client, full JSON dashboard and Discord Rich Presence integration are present in 0.4.0.
- Current decoded session fields: active character name/class/server, map ID, party size, and Gear Score when a party-roster row matches the active character's exact name, server ID and class.
- Gear Score is not inferred from another party member. It is omitted if the roster row is unavailable, incomplete, or does not match the locally detected active character.
- Synthetic tests cover the active-character match and rejection of another character's name/server.
- CI run #47 passed all steps and published build-47. Live Global EU validation remains outstanding.
- Known unsupported fields remain disabled or omitted: gathering activity, crafting activity, and localized Ukrainian map names. Item Level is exposed as Gear Score only when the validated party-roster match is present.


## Live capture diagnosis — 2026-12-11

- User reported that build-42 did not detect the active character. This is the first live-use failure report; prior CI only covered synthetic protocol tests and did not validate Npcap on a real Global EU adapter.
- Root observability gap identified: the UI only showed that Npcap interfaces opened and were listening. It did not expose whether any packets, TCP packets or TCP payload bytes were actually received, so capture failure could not be distinguished from protocol-decoder mismatch.
- Commit 76bd5fb adds live counters to the existing capture status: total packets, TCP packets, TCP payload bytes and packet parse errors. Counters refresh every two seconds and do not store packet contents.
- Next diagnostic step: user launches AION 2 and reports the exact capture status line. Interpretation: zero packets = adapter/driver selection or capture permissions; packets but zero TCP = wrong adapter or traffic type; TCP payload > 0 but no character = TCP stream/protocol decoding path needs investigation.
- This change is diagnostic only; do not claim character detection is fixed until tested against a live Global EU session.


## User-confirmed live capture — 2026-12-11

- User confirmed that the application now detects the active AION 2 character in a live session. This validates at least one working real-world capture session; character switching and sustained stability still need continued use.

## UI redesign — 2026-12-11

- Replaced the original dark palette, which had insufficient contrast in several native WPF controls, with a high-contrast light interface.
- Added a consistent typography and control system, accessible text/input colors, rounded surfaces, restrained violet accent, and clearer hover/disabled states.
- Replaced the crowded horizontal tab strip with a persistent vertical sidebar.
- Reworked the overview into active-character, data-source and privacy cards; grouped settings into clear sections.
- JSON viewers were removed from the UI; only the presence overview and settings remain. Existing capture/API enrichment and Discord publishing behavior remains unchanged.
- Build validation for this UI revision is pending in GitHub Actions. No visual claim is made until it has been built and manually reviewed on Windows.


## Presence-focused UI cleanup — 2026-12-11

- Removed the Profile & stats, Equipment & skills, Daevanion and Full API JSON sections. These were general character-data browsers and distracted from the app's core task: automatic AION 2 character detection and Discord Rich Presence.
- Kept public API enrichment internal because Discord fields such as server, faction and Combat Power depend on it; no full profile or equipment browser is exposed.
- Removed character level from the overview because it is not a Discord Presence option.
- Removed the unused Gathering and Crafting options from the UI and settings model. They were placeholders for detecting active resource gathering/crafting activities, not professions or skill levels; no such activity parser exists yet.
- Old local settings may still contain ShowGathering/ShowCrafting JSON keys; the settings loader ignores unknown keys and the next save writes only supported options.
- The remaining UI navigation contains only Presence and Settings.


## Minimal NCSOFT enrichment — 2026-12-11

- Removed the separate equipment endpoint request; it was not required for Discord Rich Presence.
- Removed the Daevanion detail endpoint and its runtime/UI loading path.
- NCSOFT info JSON is used transiently to extract only server name, faction, Combat Power and Item Level. Raw JSON, equipment, skills, titles, rankings and Daevanion data are not retained by the runtime model.
- API client tests now verify the two required requests (exact character search + info) and the selected typed fields; equipment and Daevanion requests are no longer expected.


## Rich Presence timer and activity cleanup — 2026-12-11

- Removed the forced 30-second Rich Presence resend. An unchanged activity is now sent only once and is resent only when displayed data changes or Discord IPC reconnects.
- Added a fixed Discord activity start timestamp anchored to the first detection of the active character. Metadata updates and reconnects reuse that timestamp, so they do not restart the elapsed timer.
- Added a 15-second grace period before clearing the active character when the game process is temporarily not found. A single missed process poll no longer ends the Discord session; a real process exit is cleared after the grace period.
- Removed the confusing "Персонаж:" prefix; the character name appears directly after the class.
- Removed "Учасників групи" and "Групова гра" from Discord Rich Presence and their settings toggles. The current protocol data can confirm party size but cannot reliably describe what activity the player is doing, so the app no longer presents that as an activity label.
- Existing local settings may still contain ShowPartySize/ShowGroupActivity fields; the settings deserializer ignores unknown fields and preserves the supported settings.
- CI validation is pending. The session timer behavior and process-loss grace period still require live testing during a longer dungeon run and Alt+Tab transitions.


## Public release channel and self-update — 2026-12-11

- Created and verified the public binary-only repository: https://github.com/liserdi/LISERDI-Presence-Releases. The source repository remains private.
- The public repository README documents the binary-only purpose and release file contract.
- The private source workflow publishes versioned releases to the public repository as `v0.4.<run number>`, with `LISERDI-Presence.exe` and `SHA256SUMS.txt`.
- Cross-repository publishing uses a fine-grained personal access token stored only as the private source repository Actions secret `PRESENCE_RELEASES_TOKEN`. Never put this token in source code or the executable. Required scope: Contents: read/write on only the public release repository.
- Publish script sets the executable assembly version to 0.4.<run number>, allowing reliable version comparisons.
- App checks the latest public release on startup and offers a manual check in Settings. If a newer release is found, it automatically downloads it to the local AppData update folder, verifies the GitHub asset SHA-256 digest and file size, and enables the restart button.
- Installation is user-approved. A copy of the downloaded executable runs as a hidden updater helper, waits for the main process to exit, backs up the prior executable, replaces it, restarts the app and rolls back if the new process immediately exits.
- The updater never installs Npcap or touches settings.json. The EXE is unsigned; SHA-256 detects corruption/tampering relative to GitHub release metadata but is not a substitute for publisher code signing.
- First public release will be created only after `PRESENCE_RELEASES_TOKEN` is configured in GitHub Actions. If the secret is absent, the publishing step is skipped while private CI artifacts remain available.
- Windows CI validation and a real update/rollback test remain required before calling self-update production-ready.


## System tray and Windows startup — 2026-12-11

- Added a Windows notification-area icon with left-click restore and a context menu containing Open and Exit.
- Minimizing the window or using its close button now hides the window into the tray instead of stopping the capture/runtime and Discord Presence. A one-time balloon notification explains that the app is still running.
- Full shutdown is explicit through the tray icon's Exit command. Windows session shutdown and the self-update restart path are allowed to close the process normally.
- Added a Settings checkbox for launching with Windows. The choice is stored with the existing local settings and mirrored to the current user's `HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run` key; no administrator rights are required.
- Windows startup launches the app using `--background`, starts the capture/runtime and Discord IPC, and keeps the main window hidden in the tray.
- Existing settings files remain compatible; the new `StartWithWindows` field defaults to false when absent.
- System tray support uses the Windows Forms notification icon in the existing Windows Desktop runtime; no third-party tray package was added.
- CI must confirm the combined WPF/Windows Forms target, and manual Windows testing is still required for minimize, close-to-tray, tray restore/exit, startup registration, and boot-time hidden launch.


## UI, status checks, and settings refresh — 2026-12-12

- Simplified the main window to exactly two sections: Preview and Settings. The preview resembles a compact Discord activity card and reflects the real fields enabled in settings.
- Removed the explanatory tagline below the app title. The header keeps only LISERDI Presence and AION 2.
- Replaced technical status panels in the main view with two plain-language health indicators: AION 2 client and Discord Desktop. Each receives a green check only after the corresponding process/IPC connection remains stable for six seconds.
- Kept Npcap counters, capture state and NCSOFT API details in a collapsed technical diagnostics expander. These diagnostics remain available for troubleshooting but are not shown to normal users by default.
- Added a settings option for party size. This field is sent only when a recognized party-roster count is present; no maximum capacity is inferred.
- Discord IPC now establishes and maintains its handshake while waiting for AION 2, so the Discord indicator can distinguish a ready Discord client from a missing/closed client before a character is detected.
- Windows startup now saves immediately when its checkbox changes, verifies the registry write, checks that the registered EXE path exists and matches the current executable, and displays a diagnostic explanation. On startup, the persisted preference is re-applied so moving/replacing the executable can repair the registry path.
- Added a Fluent UI System Icons gamepad icon to the EXE, window and tray. Icon attribution/license is recorded in docs/THIRD_PARTY_NOTICES.md.
- Updated README to describe actual current field coverage and to separate supported settings from future parser work.
- CI run #63 (previous tray/startup baseline) passed. This UI/diagnostic revision requires its own CI build and a manual Windows check. The Windows startup indicator can verify the registry entry and target EXE path, but actual post-reboot launch still needs confirmation on a Windows session.
- Current supported Discord optional fields: character name, server name, location/map ID, Combat Power, Item Level, faction and party size. Fields that are not decoded or not validated are not offered as working toggles.


## Build correction and connection diagnostics — 2026-12-12

- Fixed the WPF/Windows Forms implicit-using ambiguity with explicit aliases for WPF Application and Media Color.
- Discord health monitoring now sends a lightweight RPC IPC PING every 10 seconds and waits for the matching PONG. Discord PING frames are answered with PONG; the connection status is no longer based solely on NamedPipeClientStream.IsConnected.
- Added SharpPcap live-device driver statistics to the collapsed diagnostics: Npcap's received-packet and buffer-drop counters are summed across opened capture interfaces. These are driver counters, distinct from packets delivered to the app callback. They remain diagnostic-only and do not affect detection.
- The Pcap statistics may be unavailable or platform-dependent; a zero value must not be interpreted as proof that no packets were lost. The diagnostic reports the raw supported counters without treating them as definitive.
- CI #64 exposed compile-time namespace ambiguity in MainWindow.xaml.cs. This follow-up corrects it and requires a new CI run before the build can be considered verified.


## Additional verified Presence settings — 2026-12-12

- Restored the NCSOFT profile field `characterLevel` as a typed, optional CharacterLevel value. This field existed in the previous full-profile parser; the current reduced API model retains it without retaining raw JSON.
- Added a test fixture and assertion for the NCSOFT character level field.
- Added optional Discord controls for character level and Global service region. Region is derived only from the existing server-ID mapping.
- Added independent toggles for class emblem and session timer. Existing settings retain enabled-by-default class emblem and timer defaults when these new properties are absent from old settings JSON.
- Updated the local Discord preview and README to describe the additional controls. UI wording uses “ім’я героя” / “рівень героя”, not “персонаж”.
- This feature update requires CI validation; character level is omitted whenever the NCSOFT profile does not return that field.


## Update notification from system tray — 2026-12-12

- When a new release has been downloaded and SHA-256 verified, the app now shows a system-tray balloon notification. Clicking it opens the Settings tab where the user can choose “Перезапустити та оновити”.
- The update remains non-forced: the user controls when the app restarts.
- Build validation pending in CI.


## Project context handoff — 2026-12-12

- Added root-level PROJECT_CONTEXT.md as an onboarding document for future ChatGPT sessions.
- It summarizes the product, architecture, current verified GitHub state (main HEAD 1c23eb2, CI #67, public release v0.4.67), implementation boundaries, known live-validation gaps, and next priorities.
- PROJECT_CONTEXT.md is a snapshot, not a replacement for this chronological log. Future sessions must re-check main, CI and public releases before making changes.


## Capture and Discord IPC regression hardening — 2026-12-12

- Compared the post-tray releases with the earlier working capture baseline. The active-character decoder itself had not changed, but two new runtime paths had been introduced: periodic reads of Npcap device statistics from the capture-health timer, and an active Discord IPC PING probe every 10 seconds.
- Removed the per-device `device.Statistics` polling from the Npcap timer. It was auxiliary diagnostics, not required for packet capture, and could invoke driver-specific native behavior from a timer callback.
- Removed the active client-initiated Discord ping probe. Retained handling of Discord-initiated PING frames and replying with PONG. IPC frames are now written as one contiguous byte buffer rather than separate header/payload writes.
- Added cumulative capture-stage diagnostics for heartbeat matches, detected game flows, decoded frames, invalid frames/bundles and parsed character identities. These counters help distinguish adapter/traffic issues from protocol synchronization and identity parsing failures without recording packets.
- Added a TCP-flow integration test that delivers the synthetic AION 2 stream out of order and verifies reassembly, heartbeat detection, frame decoding and character identity extraction.
- CI validation is pending. A successful CI run does not replace a live Global EU test on the user's network adapter.


## Capture and Discord IPC regression hardening — validation — 2026-12-12

- CI run #69 completed successfully for commit `8f0ecfa`: Restore, Build, Test, self-contained Windows x64 publish, artifact upload and public release publication all passed.
- Added TCP-flow integration test passed, covering out-of-order segment reassembly, heartbeat recognition, game-flow detection, frame decoding and active-character identity parsing.
- Published public binary release `v0.4.69`: https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.69.
- CI verifies automated synthetic tests and release packaging only. A live AION 2 Global EU session with the user's Npcap adapter is still required to confirm that character detection and Discord Rich Presence work on the user's PC.


## Self-update download file-lock fix — 2026-12-12

- Found the exact Windows file-lock bug in AppUpdateService.DownloadUpdateAsync: the output FileStream was declared with `await using var`, so its `FileShare.None` handle remained open until the end of the try scope, while File.Move was called before that scope ended.
- Moved the output stream into an inner `await using` scope so it is flushed and closed before the downloaded EXE is promoted from its partial path.
- Changed partial and staged executable paths to include a fresh GUID and used FileMode.CreateNew / non-overwriting File.Move. This avoids collisions between concurrent app instances and never overwrites a staged executable that may be running as the updater helper.
- SHA-256 validation and asset-size checks remain in place. Existing user settings and the installed executable are not changed during download.
- Await CI and test the real auto-update flow from an older installed version to a newer release. A green CI run does not alone verify Windows file replacement behavior.


## AION 2 activity detection and Discord display cleanup — 2026-12-12

- Confirmed the duplicate Discord wording came from the app explicitly sending details = "Грає в AION 2" even though Discord already displays the application name. Removed that redundant line; the details field is now used only when a concrete activity is detected.
- Added passive parsing for the active character's 31 8D / 33 8D gathering start/result and 6F 8D / 71 8D own-crafting start/end messages.
- Gathering is displayed for up to five minutes after a recognized result; a gathering attempt with no end record expires after one minute. Crafting clears on its end record and expires after one minute if the end record is missing.
- The app retains only the activity category and expiry timestamp. It does not retain recipe IDs, item IDs, names, or quantities.
- Added synthetic decoder tests for top-level and embedded activity records, end/expiry behavior, refused gathering and malformed crafting data.
- A map/zone name catalogue and continuous walking-location detection remain separate follow-up work. The current decoder still has only a map ID.
- CI validation and a live Global EU test are required before treating these new activity indicators as confirmed in real gameplay.


## Activity parser test-fixture correction — 2026-12-12

- CI run #71 compiled with zero warnings and zero errors, then caught two failing crafting tests.
- The parser correctly expected the documented reserved zero byte inside each 10-byte crafting race step; the synthetic fixture had omitted that byte.
- Corrected the fixture to match the documented wire layout. This is a test-data correction, not a change to production packet parsing.
- Run #71 did not publish a release. Re-run CI before distributing the activity feature.


## Activity detection — CI and release validation — 2026-12-12

- CI run #72 for commit `8a929d1` completed successfully. Restore, Build, Test, self-contained Windows x64 publish, artifact upload and public release publication all passed.
- Published `v0.4.72`: https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.72.
- Executable size: 75,688,981 bytes. SHA-256: `567d20297d7b136e7e25fbeb3a5f3b73200144474199dad642ac3aeea97f0b89`.
- Synthetic tests now pass for gathering start/result, crafting start/end, embedded aggregate messages, refused gathering and malformed records.
- The app now omits the redundant `Грає в AION 2` details line and only fills it when a positively parsed action is active.
- Live AION 2 Global EU validation for gathering/crafting is still pending. The release passing CI does not prove the activity appears on the user's machine during actual gameplay; request one live gathering and one crafting test.


## Opt-in update installation flow — 2026-12-12

- Changed startup and manual update checks so they only query the latest release metadata. No executable download starts automatically.
- A new custom confirmation dialog offers the exact actions `Так, завантажити` and `Пізніше`. Declining keeps the current version and starts no download.
- After confirmation, the app downloads the EXE, verifies its expected size and SHA-256, starts the existing self-update helper, shuts down, and lets the helper replace the installed executable and relaunch the app.
- Removed the second manual `Перезапустити та оновити` step. The user makes one decision before downloading; installation and relaunch follow automatically.
- The existing updater helper's backup and rollback behavior remains in place.
- Requires CI and a real Windows end-to-end test (decline, confirm, download, replace, restart, and failure/rollback paths).


## Shared Discord application ID — 2026-12-12

- Embedded the shared public Discord Application ID in `DiscordApplication.cs`.
- Removed the per-user Application ID text box and validation. Players no longer need to create their own Discord developer application or enter an ID.
- Removed Application ID from the saved settings model. Existing settings files remain readable; the obsolete JSON field is ignored and all remaining preferences are preserved.
- DiscordPresenceService now connects using the one shared built-in ID.
- New release still requires CI and live verification of Rich Presence on another user's Discord client.


## Update prompt WPF namespace fix — 2026-12-12

- CI #73 caught ambiguous unqualified WPF/Windows Forms type names in the new confirmation dialog. Build did not proceed to tests or release.
- Qualified the dialog's WPF controls, orientation, media brushes, font family and color types explicitly. This is a compile-only correction; prompt wording and update behavior are unchanged.
- The shared Application ID change is part of the same pending validation sequence.


## Shared Discord application + confirmation-based self-update — CI and release — 2026-12-12

- Embedded the shared public Discord Application ID `1580948835113369644` in `DiscordApplication.cs`. Removed the editable ID field, the user's settings property, and validation. Existing settings files remain compatible; previous ID data is ignored and other settings remain intact.
- Reworked update checks: startup/manual check retrieves only release metadata; it never downloads the EXE without explicit confirmation.
- The dialog presents `Так, завантажити` and `Пізніше`. After confirmation, the application downloads the update, checks expected size and SHA-256, launches the helper, shuts down, is replaced, and restarts automatically. The former second restart button has been removed.
- CI #73 caught WPF/Windows Forms namespace ambiguities in the prompt window; fixed by explicitly qualifying WPF controls and types.
- CI #75 for commit `3946929` passed Restore, Build, Test, self-contained Windows x64 publish, artifact upload and public release publication.
- Published `v0.4.75`: https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.75.
- Executable size: 75,689,726 bytes. SHA-256: `49b79fae9bab8ed7bba32273dcde3fa00c369fb44bd112a348a8e16fcc4679bb`.
- The live Windows self-update flow still requires manual confirmation on the user's PC. The currently installed pre-v0.4.75 executable contains the old updater behavior for this one transition; after v0.4.75 is installed, subsequent update downloads require confirmation first.


## Readable AION 2 locations and Discord card layout — 2026-12-12

- Extended the `21 36` map-load parser to retain the verified content byte at body offset 43, alongside the map ID. Content codes distinguish open world, sealed dungeons, expeditions, other instances and strongholds; Altgard map 1110 is kept as an explicit open-world exception for content code 30.
- Added a hand-maintained `Aion2MapCatalog` for verified map IDs and readable Global location names. The public-facing location label now uses the name only; if the ID is unknown, the location row is omitted instead of showing a number.
- Runtime now clears transient activity when map context changes and suppresses the Gathering activity while the character is in an instance/dungeon. This prevents Odyle/reward collection inside expeditions from replacing the Discord activity with “Збирає ресурси”. Crafting activity remains available.
- Added a shared compact one-line Discord state formatter. Class, nickname and short Combat Power value are prioritized; Discord does not render line breaks in Rich Presence text. Full enabled character details are available in the hover tooltip on the class image. The in-app preview uses the same state formatter.
- Added synthetic tests for map-load content parsing, catalogue lookups, unknown map IDs, instance detection and the Altgard Rift exception.
- CI and a live Global EU test remain pending for this commit. The manual test must cover an expedition, Odyle reward collection, return to open world, and confirmation that real resource gathering still displays correctly outside instances.


## Ukrainian map and dungeon names — 2026-12-12

- Added Ukrainian display names to every current entry in `Aion2MapCatalog`; the original English client names remain stored alongside them for reference and verification.
- Discord and the app preview now receive Ukrainian dungeon and mapped open-world names. Examples: `Підземелля · Печера Крао`, `Підземелля · Храм Вогню`, `Підземелля · Дослідницька база Деус`.
- Added `GetNameUk` while preserving `GetName` as the English-original lookup. Unknown IDs still produce no location label.
- Added tests for all current translated names, English-original preservation, Ukrainian open-world labels and unknown-ID behavior.
- These are LISERDI Presence community translations, not official NCSOFT Ukrainian localization strings.


## Discord Rich Presence line layout — 2026-12-12

- Reassigned Discord's two text fields to match the intended profile-card layout: `details` now contains character data (nickname, class, level and Combat Power first); `state` contains current action, localized location and optional party count.
- The action is no longer displayed above the character information. If there is no transient action, a known location can still appear by itself. If the location is unknown or disabled, the action remains visible.
- Updated the in-app preview to mirror Discord: AION 2 title → character details → action/location → session timer.
- Added a Windows App test project covering character-field order, action/location composition, unknown locations, location-only fallback and the 128-character Discord text limit.
- The parser, activity detection, session timer and map classification were not changed.
- CI run #88 validates the current implementation; the final result must be checked before describing the change as verified. A visual check in Discord Desktop is still required after installing the build.


## Twin switching, CP/GS labels and map diagnostics — 2026-12-12

- Corrected Discord stat labels: Combat Power is displayed as `CP`; equipment score is displayed as `GS` (Gear Score). Both use compact whole-thousands notation, for example `134590 -> 134К`.
- Renamed the matching Settings controls to `CP (Combat Power)` and `GS (Gear Score)`. Renamed the location control to `Локація`, without exposing an implementation detail (map ID).
- Fixed the character-switch reset: the current map and content code belong to the active AION 2 client session, so they are retained when the detected character changes. Character-specific API data, party data, item/gear value and transient action are still cleared. A real client shutdown continues to clear the whole session.
- Added regression tests for CP/GS compact formatting, map retention across twin switches, and decoded map-update diagnostics.
- Expanded hidden Npcap diagnostics with decoded map/action/party update counts and the most recently decoded map ID/content code. This helps distinguish a missing map packet from a map ID absent from the Ukrainian catalog.
- Live verification on the user's Global EU client remains required. Do not claim the location/action issue fully resolved until the user confirms the next build on their PC; use the new diagnostics if a location still does not appear.


## Gear Score precision adjustment — 2026-12-12

- Gear Score now retains one decimal place when displayed in thousands (for example, 2150 -> 2.2К; 2500 -> 2.5К; 3200 -> 3.2К).
- Combat Power remains rounded down to whole thousands as previously requested (for example, 134590 -> 134К).
- Added formatter regression cases for 2.1К, 2.2К, 2.5К, 3.2К and 1.6К.
- Windows CI and release publication must pass before providing the updated executable.


## Instance server handoff capture fix — 2026-12-12

- Root cause of missing dungeon locations: after identifying the AION 2 TCP stream, Npcap narrowed its filter to that one server endpoint. Instances use separate game servers and a new TCP connection; the previous stream announces the handoff with opcode `16 36`, then closes. The new connection carries the dungeon's `21 36` map-load record. The old endpoint filter could therefore discard the map-load packet before the quiet-period fallback reopened capture.
- The frame decoder now recognizes the handoff opcode without parsing, retaining, or exposing its address payload. It retires the old stream, clears its active-flow slot and asks Npcap to restore the broad TCP filter immediately. The replacement stream is then detected and narrowed normally.
- FIN/RST on the active game flow also restores broad capture as a fallback if the redirect record was missed. Existing quiet-period recovery remains as a final fallback.
- Added tracker tests for redirect → new server → Fire Temple map ID (600021), late packets from the old server, and connection-close recovery.
- Windows CI must pass before sharing a new executable; live verification in Fire Temple is still required.


## Move CP and GS to the lower Discord row — 2026-12-12

- Moved Combat Power (CP) and Gear Score (GS) from Discord `details` into `state`, alongside the current activity and localized location. Party size remains last.
- Character nickname, class and level remain in `details`. The hover tooltip continues to show the full enabled character details.
- Kept independent visibility toggles and the existing CP whole-thousands / GS one-decimal formatting.
- Updated preview formatter tests to verify the new row order and the relocated Gear Score values.
- Windows CI and release publication must pass before sharing the updated executable.

## Character location row and direct CP/Item Level parsing — 2026-12-12

- The Discord details row now shows nickname → class → concise Ukrainian location name. Character level is no longer shown in that row; it remains available in the hover tooltip when enabled.
- The state row now shows current action → CP → GS → party size. Location is removed from the state row to avoid duplication.
- Root cause of missing Cleric stats: the application previously relied on NCSOFT's public profile for CP/Item Level and a group-finder-room message as an additional Item Level fallback. The game also sends the local character's own `56 36` Combat Power update and `1D 56` Item Level update; the decoder previously ignored both.
- Added parsing for those two own-character records, including nested aggregate messages. Network values take priority over public profile fallbacks and are independent of class.
- Added a short pre-identity stat handoff so the CP/Item Level records sent immediately before `33 36` on character switches are applied to the new character rather than discarded with the old one.
- Expanded hidden Npcap diagnostics with counts and last values for CP and Item Level updates.
- Added tests for CP/Item Level frame decoding, pre-identity stat replay for a Cleric, tracker diagnostics, compact Discord row placement and network-CP precedence.
- Windows CI and a live in-game Cleric test are still required before considering the issue fully verified.

## Follow-up validation correction — 2026-12-12

- CI #109 compiled the direct CP/Item Level decoder and passed all 61 AION 2 adapter tests. One Windows App formatter test failed because it still asserted that the location must be absent from the upper row; updated that stale assertion for the new layout.
- Corrected effective Item Level precedence so the freshly decoded game-session value overrides the public-profile fallback, matching the Combat Power behavior.
- Added a regression test proving direct Item Level takes priority over a different profile value. CI must pass before publishing the executable.

## Corroded Decontamination Facility map — 2026-12-12

- Added verified Sanctuary dungeon map ID `620011` for Corroded Decontamination Facility to the Global map catalogue.
- Added the LISERDI Presence Ukrainian display label `Іржавий комплекс знезараження`, preserving the English client name.
- Added tests for the English/UA mapping, the Sanctuary instance content code, and the rendered dungeon label.
- The ID is corroborated by Global 2.0.15.0 game-data indexes (AION2 Gaming Tools updated 2026-12-09; Aion2pedia ID #620011). This is a catalogue-only fix; map packet capture and parsing are unchanged.
- Windows CI and a live visit are required before marking the visible result confirmed.

## AION 2 map catalogue expansion — 2026-12-12

- Expanded the Global map-name catalogue with **87 new or refined Map ID entries** (including both newly listed difficulty tiers and the corrected explicit Easy name for 910041). Existing Fire Temple, Corroded Decontamination Facility and expedition IDs remain intact.
- Added Ukrainian labels while preserving each English source name. Coverage now includes Abyss regions, Poeta/Eltnen, story instances, sealed dungeons, Sanctuary content, and difficulty-specific Ascension Trials.
- Added explicit fallback membership for individually verified story-instance IDs and the new 320xxx sealed-dungeon range. Existing 310xxx, 600xxx and 800xxx families remain supported; Abyss and open-world controls remain non-dungeons.
- Added regression cases for every newly catalogued ID, the new range families, and non-dungeon controls (Reshanta and Eltnen). Unknown IDs still remain hidden rather than displaying raw numbers.
- The IDs and English names were checked against individual AION 2 Global map pages in the fan-made Gaming.tools database (not an official NCSOFT API): https://aion2.gaming.tools/maps. Examples: sealed dungeon records [310045](https://aion2.gaming.tools/maps/310045), [320074](https://aion2.gaming.tools/maps/320074); Sanctuary maps [620011](https://aion2.gaming.tools/maps/620011), [620021](https://aion2.gaming.tools/maps/620021), [620022](https://aion2.gaming.tools/maps/620022); trial variants [910041](https://aion2.gaming.tools/maps/910041)–[910046](https://aion2.gaming.tools/maps/910046) and [910061](https://aion2.gaming.tools/maps/910061)–[910067](https://aion2.gaming.tools/maps/910067).
- Source catalogue pages identify Global game data; individual records have different update dates. These are curated confirmed IDs, not a claim that all 686 region records have been imported. No live in-game verification has been performed yet.
- Windows CI/build and public release publication are required before sharing the updated executable.


## Map catalogue CI correction — 2026-12-12

- CI #112 compiled successfully but the test phase found missing dictionary rows for Eltnen (1011) and the high-level instance IDs 800015, 800021, 800022, 820040, 850000, 850006, 850010, 870021 and 870032. No executable or public release was produced by that run.
- Added the omitted map rows and a regression test ensuring stronghold map ID 152001 is not treated as a dungeon when the content code is unavailable.
- Replaced broad fallback ranges for mixed map families with explicit membership of individually verified instance IDs. Kept the established ranges for 200xxx, 310xxx, 320xxx, 400001, 600xxx and 800xxx.
- Re-run Windows CI and publish only after the full test suite succeeds.



## Live party count correction — 2026-12-12

- Corrected a semantic error: opcode `02 97` describes a Group Finder room and its five available slots, not the number of players in an active party. The room may exist before a party and persist across multiple runs.
- Kept `02 97` only as the narrowly matched Gear Score fallback source; it no longer populates the Discord party-size field.
- Added the verified `00 92` live-party header parser. It reads the actual member count (including the local player) and the five-slot capacity; Discord can display `Група 3/5`.
- Added handling for `1F 92` party disband and the observed `1F 93` player-leave reasons to clear stale group information.
- Added direct-frame and embedded-record tests, group-finder separation tests, and Discord formatter tests. Force/raid support remains out of scope because the available Force record layout is unconfirmed.
- The protocol layout was checked against AVION2's Global AION 2 protocol reference, where `00 92` is marked verified and `02 97` is separately documented as the Group Finder room: https://avion2.app/protocol/.
- Synthetic tests do not substitute for a live game test. Ask the user to verify solo → party invite → member joins/leaves → party disband and Group Finder entry on their client.


## Complete live-party parsing and diagnostic-mode improvements — 2026-12-12

- The initial group-count CI run (#114) caught three failing party tests. Root cause was the synthetic test frame helper encoding every frame length as one byte; long party records require the protocol's unsigned LEB128 varint. The test helper now writes the correct varint prefix.
- The PartyInfo parser now walks complete variable-length member records, including account/name strings, packed boolean bits, optional fields, rebirth-skill arrays, Combat Power and latency. Only member count and party capacity are retained for Discord; member identity/details are not published.
- Embedded PartyInfo parsing skips the whole decoded record, preventing member payload bytes from being re-scanned as unrelated opcodes.
- Added an optional Developer Mode switch. It is off by default; the ordinary player view no longer exposes detailed capture/API counters. The hidden diagnostic panel includes capture, session, API and startup information.
- Added manual copy-to-clipboard of a privacy-filtered diagnostic report. It excludes character name, server identifier and raw packet contents and does not upload anything.
- Added a one-time first-run guide for Npcap, Discord Desktop and AION 2. If started in the system tray, it waits until the user opens the app.
- Update consent prompt now displays a concise summary of the public release notes before the user approves the download.
- All new work must pass Windows build/tests and release publication before distributing the executable. Live party lifecycle verification is still required on Global EU.


## CI #117 WPF compile correction — 2026-12-12

- The first Developer Mode / first-run wizard build (#117) found two WPF enum name collisions in the setup window and an ambiguous Clipboard class because the app also references WinForms for the tray icon.
- Qualified WPF HorizontalAlignment and System.Windows.Clipboard explicitly.
- The failed run did not publish an executable. CI #118 then passed Restore, Build, Test, self-contained Windows x64 publish, artifact upload and public release.

## Release highlights

- Перероблено «Прев’ю»: воно займає всю робочу область, має м’який фон і більшу Discord-подібну картку з виразнішою іконкою та читабельнішими рядками.
- Відновлено попереднє компонування вмісту без примусового центрування. Для бічного меню залишено лише точкове виправлення: прибрано прокручуваний контейнер навколо трьох вкладок.
- Спрощено головне вікно до трьох вкладок: «Прев’ю», «Налаштування» та «Діагностика»; прибрано напис LOCAL-FIRST і зайві пояснення.
- Перевірки клієнта AION 2, Discord Desktop, .NET 10 Desktop Runtime x64 та Npcap зібрано в окремій вкладці «Діагностика».
- У «Налаштуваннях» залишено видимість полів Discord, автозапуск Windows та оновлення; пояснювальний блок підключення Discord прибрано.
- Попередній перегляд скорочено до самої картки активності Discord; таймер не займає місце до визначення героя.
- Усунуто прокручуваний контейнер навколо трьох пунктів меню; навігація працює як фіксована ліва панель.
- Підтвердження збереження налаштувань тепер показується безпосередньо у вкладці «Налаштування».
- Додано необов’язкове відображення назви легіона з `profile.regionName`; сумнівні регіональні коди та порожні значення пропускаються.
- Додано ручний локальний збір метаданих протоколу в Developer Mode: opcode, довжина кадру, кількість і часові мітки; без збереження вмісту пакетів, IP чи імен.
- У майстрі першого запуску запропоновано .NET 10 Desktop Runtime x64. Реліз містить самодостатній EXE і компактніший framework-dependent варіант; оновлювач вибирає сумісний автоматично.
- Прихований попередній перегляд і згорнута діагностика більше не оновлюються без потреби.
- Виправлено кількість учасників: Discord тепер показує фактичну групу у форматі «Група 3/5», а не вільні місця кімнати Group Finder.
- Додано необов’язковий режим розробника з розширеною діагностикою; у звичайному режимі технічні лічильники приховані.
- Додано копіювання діагностичного звіту з фільтрацією імені героя, ID сервера та без мережевих пакетів.
- Додано одноразовий майстер першого запуску з поясненням Npcap, Discord Desktop та запуску AION 2.
- Перед підтвердженням оновлення тепер показується короткий перелік змін релізу.


## Legion, protocol diagnostics and smaller updates — 2026-12-13

- The public character profile reader now optionally maps `profile.regionName` to a LegionName field. The field is absent-safe, length/control-character validated, and known region codes are not shown as legion names. A live Global EU profile check is still required before calling this fully verified.
- Added a manually started, local-only Developer Mode protocol observation. It stores only decoded opcode, full frame length, count and first/last UTC timestamps in a CSV under the user's LocalAppData diagnostics folder. It never writes raw packet bytes, IP addresses, or character names. It is off by default and bounded to 4096 unique opcode/length pairs.
- Added an optional first-run link to Microsoft's .NET 10 Windows Desktop Runtime x64. CI now builds both a self-contained fallback executable and a framework-dependent single-file executable. Update selection prefers the smaller asset only when the x64 Windows Desktop Runtime 10 is detected; older releases that lack the smaller asset continue to use the self-contained file.
- The UI no longer updates the preview while hidden in the tray and refreshes developer diagnostics only when Developer Mode is enabled and its expander is open. Discord presence continues to refresh while the app is in the tray.
- No boss-stage, DPS-meter, combat parsing, or raw traffic logging features were added. Map ID support remains unchanged.
- Verification pending: CI build/tests/publish, real Windows first-run/runtime detection, side-by-side update from v0.4.119, and live Global EU Legion field behavior.


## Player-facing WPF interface simplification — 2026-12-13

- Reworked the main window into three tabs: Preview, Settings and Diagnostics. Removed the LOCAL-FIRST label and the separate status strip above the tab bar.
- Moved live AION 2 process and Discord Desktop IPC indicators into Diagnostics. Added checks for the .NET 10 Windows Desktop Runtime x64 and Npcap installation, with official download links in that tab.
- Removed the Discord connection explanation from Settings. The player-facing Settings tab now focuses on Discord field visibility, Windows startup and update controls; save success/failure is shown next to the save action.
- Simplified Preview to a single Discord activity card, removing the explanatory heading, helper paragraphs and duplicate list of enabled fields. The session timer is hidden until a character/session is detected and is also hidden when the timer setting is off.
- Moved Developer Mode and its existing diagnostic expander to Diagnostics. Npcap details, protocol observation and diagnostic-report copy behavior remain available there.
- Reserved a consistent tab viewport and scrollbar gutter across all tabs to prevent content-height changes from shifting the tab headers when switching sections.
- This is a UI/navigation change only: AION 2 protocol parsing, map IDs, Discord Application ID and Rich Presence payload formatting are unchanged.
- CI build, tests, publishing and the resulting public release must be verified before sharing an updated executable. A visual check on the user's Windows desktop is still required.


## Visual rollback and navigation-only correction — 2026-12-13

- Reverted the over-broad centering changes from commit `39ab1f1` and restored the known-good page layout from v0.4.123.
- Kept only the narrow navigation changes: the tab strip is explicitly left-oriented to match the custom WPF template, and the ScrollViewer around the three fixed tab headers is removed. Its spacing is retained as a margin.
- No page cards, text alignment, content widths, status indicators, or button positions are force-centered.
- This is a layout-only correction. A visual check on the user's Windows desktop is still needed to confirm the menu no longer shifts.


## Preview layout redesign — 2026-12-13

- Replaced the small left-aligned preview card on the white page with a full-area preview canvas and a wide, vertically balanced Discord-style activity card.
- Increased the class emblem display from 64px to 112px and improved spacing/type hierarchy for the app name, character details, activity and optional session timer.
- Kept the existing code-behind element names and existing presence formatters, so preview content continues to reflect the same data the app sends to Discord. No new informational copy or fake status values were introduced.
- Only the Preview tab XAML and project notes changed; navigation, Settings, Diagnostics, capture, protocol decoding and update behavior remain unchanged.


## Class-colored emblem accent in Preview — 2026-12-13

- Added a restrained, class-specific colored halo and tinted frame around the existing official class emblem in the app's Preview tab. The emblem image itself remains unchanged.
- Added palettes for Gladiator, Templar, Ranger, Assassin, Elementalist, Sorcerer, Cleric, Chanter and Brawler. Unknown classes and image fallbacks retain the neutral frame.
- Discord's actual Rich Presence image URL remains the original NCSOFT CDN asset; this local WPF effect does not recolor the image shown in other Discord clients. No modified game-art files are redistributed.
- CI build/tests and release publication must pass before sharing an updated executable; visual review on Windows is still required.

## Discord Rich Presence — application icon with class overlay — 2026-12-13

- Corrected the Rich Presence image layout to use the AION 2 application icon configured in Discord Developer Portal as the default main image; the payload no longer sends the NCSOFT CDN class emblem as `large_image`.
- When class icons are enabled, the active class is sent through `assets.small_image` using the uploaded lowercase Art Asset keys: `class_gladiator`, `class_templar`, `class_ranger`, `class_assassin`, `class_spiritmaster`, `class_sorcerer`, `class_cleric`, `class_chanter`, and `class_brawler`.
- The class tooltip is sent as `small_text`; class detection remains automatic and no manual selector was added.
- Kept the NCSOFT CDN image URLs only for the app's local Preview. Added the official Brawler CDN filename mapping (`fighter`) without changing the Discord-facing name/key.
- Added tests for all nine class-to-asset mappings, Brawler's CDN mapping, and the small-image-only Rich Presence asset payload.

## Release highlights

- У Discord основною іконкою активності є іконка AION 2 із Developer Portal; емблема автоматично визначеного класу відображається окремим малим значком поверх неї.


## Automatic character-profile refresh without changing location — 2026-12-13

- Added a five-minute background refresh loop for the active character's read-only NCSOFT public profile. It runs independently of repeated self-info packets, so profile-derived fields can refresh while the character remains in the same location.
- The refresh loop uses the existing API client/cache and existing identity guard; it does not clear map, party, activity, CP or GS state. It stops with the runtime service and cancels any in-flight request.
- Live game-protocol fields (map, activity, party, CP and GS) continue to update only when the corresponding server packets arrive. A full map-load snapshot is event-driven and cannot be actively requested by this passive reader.
- No packet injection, game-memory access, raw traffic recording, boss tracker or DPS feature was added. Await Windows CI and verify profile refresh behavior in a live session.


## Головна сторінка: статус, Discord-прев’ю та миттєві налаштування — 2026-12-14

- Об'єднано колишні вкладки «Прев’ю» та «Налаштування» в одну прокручувану вкладку «Головна».
- Чотири індикатори стану (клієнт AION 2, Discord Desktop, .NET 10 Desktop Runtime x64 та Npcap) переміщено у верхню частину головної сторінки.
- Discord-прев’ю розташоване нижче статусів та має окремий візуальний блок, а не займає порожню сторінку самостійно.
- Налаштування видимості полів перенесено на головну сторінку. Кнопку ручного збереження прибрано: кожна зміна чекбокса одразу застосовується до локального прев’ю та Discord Presence і зберігається в локальному settings.json.
- Додав послідовне збереження, щоб швидке перемикання декількох чекбоксів не спричиняло конфліктів запису тимчасового файла.
- Автозапуск Windows та перевірка оновлень також доступні на головній сторінці. Детальна діагностика та режим розробника залишилися окремою вкладкою.
- Захоплення Npcap, протокол AION 2, API, Discord IPC та логіка визначення героя не змінювалися.
- Перевірити Windows CI та після публікації переглянути головну сторінку на звичайному масштабуванні Windows.


## LED-індикатор синхронізації — 2026-12-14

- Додано компактний круглий LED-індикатор праворуч від заголовка Discord-прев’ю.
- Зелений: останній розпізнаний протокольний запис AION 2 отримано не більше 25 секунд тому.
- Жовтий: нових розпізнаних записів немає 25–60 секунд; підказка пояснює, що з’єднання перевіряється.
- Червоний: Npcap зупинений/помилковий, Npcap не встановлено, процес AION 2 не виявлено або протокольні дані не надходять понад 60 секунд.
- Тултіп пояснює стан при наведенні. Перевірка кольору виконується при надходженні протокольних записів та в циклі оновлення UI.
- Індикатор оцінює потік розпізнаних даних, а не лише факт запуску гри чи Discord.


## Короткий опис оновлень і CI — 2026-12-14

- Вікно підтвердження оновлення тепер бере лише пункти з розділу «Що нового». Назва продукту, версія, Windows x64 та загальні системні вимоги не дублюються в описі.
- У вікні показується не більше трьох пунктів; кожен обмежений 140 символами. Додано тести на відсікання службової інформації, ліміт пунктів і довжини.
- Генератор релізів формує такий самий короткий список; попередження про Npcap/.NET і перевірка SHA-256 залишаються в документації та логіці оновлення, а не в переліку нововведень.
- CI #137: Restore, Build, Test і self-contained publish успішні; додаткове завантаження workflow artifact не пройшло через вичерпання GitHub Actions storage quota. Публікація релізу була пропущена. Тепер цей необов'язковий upload не блокуватиме публічний реліз.

## Release highlights

- Об'єднано статуси, Discord-прев’ю та налаштування на одній головній сторінці.
- Додано LED-індикатор надходження даних AION 2.


## Вкладка «Промокоди» та віддалений список — 2026-12-15

- Додано окрему вкладку «Промокоди» з картками коду, нагород, регіону, терміну дії, дати перевірки та офіційного джерела.
- Додано копіювання коду одним натисканням і ручне оновлення списку.
- Список завантажується з окремого публічного JSON у репозиторії LISERDI-Presence-Releases. Нові/прострочені коди можна оновлювати без перевипуску EXE.
- Оновлення виконується під час запуску та повторно при відкритті вкладки, якщо попередня спроба була понад шість годин тому.
- Додано перевірку схеми, дозволених HTTPS-джерел, підтвердженого статусу та точного часу завершення, якщо він відомий. Прострочені або непідтверджені записи не відображаються.
- Додано локальний кеш у %LOCALAPPDATA%\\LISERDI\\Presence для роботи без інтернету.
- Додано unit-тести на фільтрацію активних кодів, джерела та версію схеми. Діагностика залишається окремою вкладкою.

## Release highlights

- Додано вкладку «Промокоди» з копіюванням коду та нагородами.
- Список підтверджених кодів оновлюється окремо від програми через GitHub JSON.
- Додано офлайн-кеш і фільтрацію прострочених та непідтверджених кодів.


## Сповіщення про нові промокоди — 2026-12-15

- Додано Windows balloon-повідомлення через наявний системний трей при появі нового підтвердженого активного Global-коду у віддаленому JSON.
- Перший запуск формує початковий список відомих кодів без сповіщення про старі коди.
- Перелік уже відомих кодів зберігається в %LOCALAPPDATA%\\LISERDI\\Presence\\known-coupon-codes.json, щоб не повторювати повідомлення після перезапуску.
- Натискання на повідомлення відновлює застосунок із трея. Автоматичний моніторинг офіційних оголошень готується окремим GitHub Actions workflow; кандидати мають проходити перевірку за першоджерелом до публікації в активний JSON.

## Release highlights

- Додано повідомлення в системному треї про нові підтверджені промокоди AION 2.
- Програма запам'ятовує вже показані коди й не повторює сповіщення після перезапуску.

- Додано фонову перевірку офіційних PURPLE Lounge та Steam News кожні 30 хвилин через GitHub Actions. Нові кандидати потрапляють у GitHub Issue на перевірку, а не автоматично в активний список.
- LISERDI Presence перевіряє JSON зі списком промокодів щогодини, навіть коли згорнута в трей.


## UI refinement, used promo-code state and Rich Presence link — 2026-12-15

- Refined the global WPF theme with a softer neutral light palette, consistent rounded controls, a narrower fixed navigation rail, and clearer link hover states. Kept the design lightweight: no heavy animation or shadow effects.
- Updated the header hierarchy and made status/settings card spacing more consistent.
- Promo-code cards now have a check control to mark a code as used. Used cards show a muted, struck-through code; description, rewards, source and copy action collapse. The checkbox can reverse the state.
- Used-code state is stored locally in `%LOCALAPPDATA%\\LISERDI\\Presence\\used-coupon-codes.json` through an atomic file replacement. Invalid/corrupt entries are ignored; tests cover persistence and validation.
- Preserved the already implemented one-time-per-code Windows notification logic; it is not duplicated or conflated with the separate used-code state.
- The existing official Npcap download link remains next to the .NET 10 Runtime link on the main page; both use the same hyperlink style.
- Added the Discord Rich Presence download button pointing to the latest public release. The second community button is pending the owner's permanent Discord invite URL.
- Added tests for the Rich Presence button label/URL limits and local used-code storage. CI and publication of a new version must be checked before distribution.

## Release highlights

- Оновлено оформлення LISERDI Presence: картки, кнопки, навігацію та кольорову палітру.
- Додано позначку використаних промокодів із локальним збереженням стану.
- Додано кнопку завантаження LISERDI Presence до Discord Rich Presence.

## Release verification — 2026-12-15

- CI #145 failed at Build only because the new tests treated `DirectoryInfo` as `IDisposable`. Replaced that helper with explicit temporary-directory creation and cleanup in `finally`.
- CI #146 passed Restore, Build, Test, self-contained Windows x64 publish, artifact upload, release-note preparation and public release publication.
- Published [v0.4.146](https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.146).
- Release assets: `LISERDI-Presence.exe` (75,727,781 bytes), `LISERDI-Presence-Net10.exe` (949,886 bytes) and `SHA256SUMS.txt`.
- CI validates compilation, automated tests and publishing. Actual on-device WPF appearance, used-code interaction and Rich Presence button visibility still need a manual Windows/Discord check.


## Coupon-tab stability and visible UI revision — 2026-12-15

- Increased the app's visual differentiation with a clearer violet navigation state, wider sidebar, larger window frame and a visible version chip; retained the light theme and avoided heavy effects.
- Coupon refresh now forces card-template creation inside its guarded path and records the full exception locally if feed or card rendering fails.
- Added a WPF dispatcher exception log so a UI exception is captured in %LOCALAPPDATA%\\LISERDI\\Presence\\app-errors.log instead of disappearing without diagnostics.
- Added a Windows STA smoke test that creates and lays out a real coupon card template before a release is published.

## Release highlights

- Помітніше оновлено оформлення вікна, навігації та версійного індикатора.
- Виправлено аварійне падіння вкладки «Промокоди»: прив’язку назви джерела переведено в режим OneWay.
- Додано Windows UI smoke test для карток промокодів.

## Виправлення падіння промокодів і реліз v0.4.150 — 2026-12-15

- UI smoke test на Windows відтворив причину аварійного завершення при відкритті вкладки «Промокоди»: Run.Text успадковував режим TwoWay для read-only властивості CouponCardViewModel.SourceName.
- Виправлено binding на Mode=OneWay. Після зміни WPF STA smoke test пройшов.
- Додано контрольоване створення карток усередині coupon refresh, локальний журнал UI-помилок %LOCALAPPDATA%\LISERDI\Presence\app-errors.log і зрозуміле повідомлення замість тихого падіння.
- Помітніше оновлено інтерфейс: збільшено основне вікно й логотип, розширено бокову навігацію, активна вкладка виділяється фіолетовим, версія винесена в окремий індикатор у шапці.
- CI #150 успішний: Restore, Build, Test, self-contained Windows x64 publish, artifact upload, release-note generation і public release publication.
- Опубліковано [v0.4.150](https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.150).
- Assets: LISERDI-Presence.exe (75,726,506 bytes), LISERDI-Presence-Net10.exe (949,886 bytes), SHA256SUMS.txt.
- Результат CI підтверджує збірку й тестування WPF-шаблону на Windows runner; фактичне відображення вікна на пристрої власника потрібно перевірити вручну.

## Ручна синхронізація та історія релізів — 2026-12-15

- Додано кнопку «Спробувати синхронізацію» на головну сторінку. Вона перезапускає пасивне захоплення Npcap із очищенням застарілого TCP/decoder state та негайно оновлює профіль NCSOFT, якщо активний герой уже визначений.
- Повторна синхронізація не надсилає запити в AION 2 і не змушує сервер повторно надсилати початковий запис про героя/карту. Кнопка лише повторює пасивне виявлення та API-перевірку; повідомлення від гри все одно потрібні для живої локації, групи й інших ігрових станів.
- Додано «Історію змін»: GitHub Releases API завантажує максимум п'ять останніх релізів із різними списками змін. Чернетки, prerelease та повтори однакових release notes відкидаються.
- Історія відкривається в окремому компактному вікні, показує версію, локальну дату публікації та до трьох коротких пунктів змін.
- Додано тести парсингу історії та повного очищення TCP tracker state перед повторним захопленням.

## Release highlights

- Додано ручну повторну синхронізацію AION 2: перезапуск пасивного прослуховування та негайне оновлення профілю NCSOFT.
- Додано історію п’яти останніх релізів із короткими списками змін.
- Додано повторну перевірку TCP/decoder стану без переходу на іншу локацію; серверні ігрові дані й надалі залежать від повідомлень AION 2.

## Реліз v0.4.155 — 2026-12-15

- CI #155 успішний: Restore, Build, Test, обидва Windows x64 publish файли, artifact upload, підготовка release notes та публікація.
- Опубліковано [v0.4.155](https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.155).
- Додано ручну повторну синхронізацію Npcap + негайний refresh API-профілю; збережено пасивний принцип роботи та явно відображено обмеження щодо відсутніх серверних повідомлень.
- Додано історію до п’яти останніх різних релізів із датами й короткими змінами.
- Додано unit-тести на парсинг історії та очищення TCP tracker; усі тести пройшли.
- Assets: LISERDI-Presence.exe (75,730,564 bytes), LISERDI-Presence-Net10.exe (962,174 bytes), SHA256SUMS.txt.


## Переробка головної сторінки — 2026-12-15

- Переміщено попередній перегляд Discord на перше місце головної вкладки, а налаштування активності — одразу під ним.
- Замінено сірий градієнт фону прев’ю на м’який лавандовий фон із тонкою рамкою та заокругленими кутами; внутрішня темна картка залишилася контрастною.
- Стан підключення перенесено в нижню частину сторінки поруч із налаштуваннями автозапуску Windows та оновлень.
- Додано тонкі заокруглені смуги прокручування без стандартних стрілок, із фіолетовим станом наведення.
- Зміни обмежені WPF-розміткою та стилями; логіка AION 2, Discord IPC, оновлення, промокоди й локальні налаштування не змінювалися.

## Release highlights

- Перероблено головну сторінку: спочатку Discord-прев’ю та налаштування активності, нижче — службові блоки.
- Сірий фон прев’ю замінено на м’який лавандовий, а картку й елементи оформлено в єдиному заокругленому стилі.
- Смуги прокручування стали тонкими й заокругленими, без старого системного вигляду.


## Резервні джерела промокодів і Twitch Drops — 2026-12-15

- До монітора промокодів додано Aion2Classes і Kinah Ledger як незалежні резервні джерела для виявлення можливих нових Global-кодів. Вони не можуть автоматично підтвердити чи опублікувати код: кандидати йдуть у ручну перевірку.
- Збережено офіційні джерела PURPLE Lounge та Steam News як основний доказ дійсності, регіону, нагород і строку дії купона.
- Додано окремий JSON-фід data/aion2-twitch-drops.json у публічний репозиторій LISERDI-Presence-Releases.
- Додано вкладку «Twitch Drops» з картками кампаній, етапами перегляду, нагородами, регіоном, датами початку/завершення та дедлайном отримання вже зароблених нагород.
- Платні Twitch-бейджі відображаються окремо й явно позначаються як такі, що не є предметами AION 2.
- Фід оновлюється при запуску, при відкритті вкладки та щогодини; валідований локальний кеш забезпечує офлайн-перегляд.
- Новий погодинний monitor перевіряє офіційну сторінку NCSOFT, Steam News, DropScope і TwitchDrops.app та підтримує одну review-issue зі станом джерел. Автоматичної публікації кандидатів немає.

## Release highlights

- Додано резервний пошук промокодів на Aion2Classes і Kinah Ledger без автоматичного підтвердження сторонніх даних.
- Додано окрему вкладку Twitch Drops з нагородами, датами та розділенням безкоштовних ігрових Drops і платних Twitch-бейджів.
- Додано офіційний і незалежний монітор Twitch Drops із ручною перевіркою перед публікацією даних.


## Анонімна форма зворотного зв’язку — 2026-12-16

- Додано кнопку «Зворотний зв’язок» у шапку та окрему WPF-форму з категоріями «Помилка», «Пропозиція» й «Інше». Автор не залишає контактів і не отримує відповіді.
- Надсилання виконується напряму до Discord webhook. Embed містить лише категорію, текст і версію LISERDI Presence; не додаються ігрові дані, ім’я героя, дані пристрою, локальні логи або мережеві пакети.
- Додано обмеження довжини 1500 символів, перевірку webhook URI та вимкнення Discord mentions через `allowed_mentions.parse=[]`.
- Webhook URL не записується в репозиторій. GitHub Actions secret `PRESENCE_FEEDBACK_WEBHOOK` використовується тільки під час складання; скрипт ділить і XOR-маскує дані на три фрагменти. Це лише обфускація: URL можна відновити з готового EXE, тому при витоку webhook слід відкликати.
- CI Build/Test продовжує працювати без secret, але кроки publish/release пропускаються, щоб не випускати збірку з неактивною формою. Після додавання secret власником потрібно запустити workflow_dispatch.
- Додано unit-тести для payload, згадок, валідації адреси та меж довжини повідомлення, а також WPF smoke test форми. Реальне надходження повідомлення в Discord потребує ручної перевірки після публікації.

## Release highlights

- Додано анонімну форму зворотного зв’язку з трьома категоріями та прямим надсиланням до Discord.
- До відгуку додається лише версія програми; ігрові, особисті та діагностичні дані не збираються.
- Webhook передається через GitHub Actions secret і маскується на етапі складання; його витягування з готового EXE технічно можливе.


### CI correction — HttpClient namespace — 2026-12-16

- Перший CI після додавання feedback-form зупинився на Build: `HttpClient` не був знайдений у `FeedbackSubmissionService.cs`, оскільки проєкт WPF не надав цей namespace через implicit usings.
- Додано явний `using System.Net.Http;` у сервіс і тестовий файл. Після виправлення запущено новий CI; до його завершення збірка й публічний реліз залишаються непідтвердженими.


### CI correction — WPF MessageBox alias — 2026-12-16

- Після явного додавання `System.Net.Http` CI дійшов до компіляції WPF та виявив неоднозначність `MessageBox` між Windows Forms і WPF.
- У feedback window додано явний alias на `System.Windows.MessageBox`. Новий CI має перевірити фінальний стан коду та тестів.


### WPF smoke-test consolidation — 2026-12-16

- Новий CI Build пройшов, але app test run виявив, що два незалежні WPF smoke-тести створюють по `Application`, а WPF не дозволяє другий екземпляр у тому самому AppDomain.
- Перевірку нової форми зворотного зв’язку об’єднано з наявним coupon UI smoke test: обидва вікна тепер перевіряються послідовно в одному STA-потоці та з одним екземпляром `App`.
- Окремий дублюючий `FeedbackWindowUiSmokeTests.cs` видалено. Наступний CI має перевірити виправлення.


## Підготовка feedback-enabled збірки — 2026-12-16

- Власник підтвердив додавання GitHub Actions secret `PRESENCE_FEEDBACK_WEBHOOK`. Значення webhook не записується в журнал, код або коміти.
- Запускається новий Windows build, у якому скрипт має згенерувати масковану адресу webhook, після чого пройдуть Build, Test, публікація EXE та створення релізу.
- Реальне доставлення повідомлення в Discord ще потребує контрольної відправки після публікації.


### CI correction — PowerShell webhook validation — 2026-12-16

- CI #165 confirmed that GitHub Actions passes the configured `PRESENCE_FEEDBACK_WEBHOOK` secret into the build job, but the endpoint preparation script failed to parse because the multiline PowerShell `if` expression placed `-or` at the start of continuation lines.
- Reworked URI parsing and validation into an explicit absolute-URI check followed by a parenthesized, operator-continued validation expression. The webhook value itself remains absent from logs and source history.
- The failed run stopped before Restore, Build, Test, packaging, or release publication. A new CI run is required to validate the corrected script end-to-end.

## Release highlights

- Додано анонімну форму зворотного зв’язку з категоріями «Помилка», «Пропозиція» та «Інше».
- Відгук надсилається напряму в Discord і містить лише текст, категорію та версію програми.
- Webhook передається через GitHub Actions secret; адреса не зберігається у відкритому вигляді в репозиторії.


## Покращення виявлення промокодів зі Steam — 2026-12-16

- Виявлено, що AION 2 Steam coupon monitor використовував тільки RSS `description`, а regex не враховував табличний роздільник `|` у форматі `Coupon Code | CODE`. Успішний прогін 16.12.2026 завершився без помилок джерел, але з нульовою кількістю кандидатів.
- Додано офіційний Steam ISteamNews/GetNewsForApp API з повним вмістом новин (`maxlength=0`, до 100 останніх дописів); RSS залишено резервним джерелом. RSS parser тепер читає description, summary та content:encoded.
- Розширено вилучення коду для pipe-delimited таблиць і додано автоматичні Python-тести для таблиці Steam, HTML-таблиці та повного Steam API payload. Тести запускаються перед кожним скануванням.
- Підтверджений код `AION2WITHYOU` додано до клієнтського JSON-фіду з даними винагород, Global/all servers, лімітом одного використання на акаунт і строком до техобслуговування 03.03.2027.
- Автоматичне додавання кандидатів у клієнтський фід не вмикалося: community-джерела залишаються лише сигналами, а офіційні коди повинні бути перевірені за оригінальним оголошенням.


### Follow-up correction — coupon scanner escaping — 2026-12-16

- Review of the committed scanner file found that regex backslashes were escaped one extra time during generation, which would prevent whitespace/token expressions from matching as intended.
- Corrected the committed Python regex literals and the generated feed's trailing newline; the scanner regression tests remain in place and will fail the workflow if this regresses again.


## Twitch Drops — позначки «Переглянуто» — 2026-12-16

- Додано окреме локальне збереження ID переглянутих Twitch Drops кампаній у `%LOCALAPPDATA%\\LISERDI\\Presence\\seen-twitch-drop-campaigns.json`; стан переживає перезапуск програми та не впливає на дані Twitch feed.
- До картки кампанії додано галочку «Переглянуто». Позначені картки отримують приглушене оформлення, але залишаються видимими; позначку можна зняти.
- Позначка не означає, що нагороду отримано чи claimed у Twitch: це лише особистий стан перегляду на цьому ПК.
- Додано збереження/відновлення, rollback UI при помилці диска, тести persistence/валідації ID, PropertyChanged для UI та WPF smoke test Twitch Drops template.


### CI correction — Twitch Drops view-model initialization — 2026-12-17

- Windows CI #174 reached compilation after the feedback endpoint was prepared and dependencies restored, but Build failed with CS8618: the rewritten `TwitchDropCardViewModel` did not copy `OfficialUrl` from its source campaign into the read-only view-model property.
- Added the missing `OfficialUrl = campaign.OfficialUrl` constructor assignment. No data schema or persistence behavior changed.
- The #174 code was committed but not released. The next Windows run must complete Build, Test, both EXE publish variants, and public release before marking the Twitch checkbox feature delivered.

## Release highlights

- Додано галочку «Переглянуто» до кожної кампанії Twitch Drops.
- Позначені кампанії отримують приглушене оформлення; позначку можна зняти.
- Стани перегляду зберігаються локально після перезапуску програми.

## Кнопка Discord-серверу в Rich Presence — 2026-12-17

- Додано другу кнопку Rich Presence: «Наш Discord» → https://discord.gg/JMUQSKepZr. Перша кнопка веде на останній реліз LISERDI Presence.
- Обидві кнопки вкладаються в обмеження Discord: максимум дві кнопки, довжина підпису 1–32 символи, URL 1–512 символів.
- Додано тест на кількість, порядок, точні підписи й адреси, HTTPS та ліміти Discord.
- Discord не показує кнопки власнику його активності; їх бачать інші користувачі у профілі власника. Це очікувана поведінка клієнта Discord.
- Публікація нової кнопки відбудеться тільки після успішного CI та окремого релізу.

## Twitch Drops — згортання переглянутих карток — 2026-12-17

- Уточнено поведінку галочки «Переглянуто»: тепер вона не просто змінює колір картки, а згортає її в компактний вигляд — залишається назва кампанії, статус і позначка, а опис, регіон, строки, нагороди та посилання ховаються.
- Назва переглянутої кампанії приглушується й перекреслюється — за аналогією з використаними промокодами.
- Зняття галочки повертає повну картку з усіма деталями. Локальне збереження стану між запусками програми не змінюється.
- WPF smoke test перевіряє обидва стани: згортання картки після позначення та відновлення повного опису після зняття галочки.

## Відновлення зчитування Gear Score після оновлення AION 2 — 2026-12-17

- Перевірено офіційне оновлення Season 2 від 16.12.2026 та зміни в сторонніх аналізаторах. У публічному коміті іншого DPS Meter від 16.12 підтверджено окрему зміну запису моба: перед MobCode додано 2 байти. Ця зміна стосується парсингу MobGeneralInfo, а не Item Level; її не переносили в GS-парсер навмання.
- Знайдено помилку в попередній резервній реалізації Gear Score: парсер 02 97 трактував Group Finder room як звичайний Party roster. Замінено на перевірену структуру кімнати та її слотів: varint-рядки, class/level/itemLevel, спільні packed bools і необов'язкові home/current server IDs.
- Звичайний запис 00 92 уже містив рядок локального героя з Item Level, але старий код пропускав усі три значення level/conqueror/itemLevel. Тепер Item Level витягується з рядка активного героя лише за точним збігом імені, home server і класу.
- У 1C 92 власний герой не надсилається; тому цей запис не використовується як джерело Item Level для себе. Прямий власний запис 1D 56 залишено без змін.
- Додано тести на коректний Group Finder slot layout, вилучення Item Level із 00 92, невідповідність іншого імені/сервера та збереження звичайного розміру групи.
- Формати звірені з опублікованою протокольною документацією AVION2: https://avion2.app/protocol/ (секції 1D 56, 00 92, 1C 92 та 02 97). Сторонній формат є reverse-engineered, не офіційним SDK.
- CI має пройти перед публікацією. Після оновлення потрібна ручна перевірка на Global EU: вхід у світ, зміна спорядження/Daevanion, solo → група, вхід у кімнату Group Finder. CI не підтверджує live packet behavior на ПК власника.

### Виправлення проходження агрегованих пакетів — 2026-12-17

- Після перевірки embedded-повідомлень виправлено довжину пропуску після opcode 00 92 і 02 97: цикл тепер враховує 2 байти opcode, повний запис і власний крок циклу.
- Парсер Group Finder приймає записи, що йдуть після кімнати в тому самому aggregate frame; окремий прямий кадр і далі повинен містити рівно одну повну room-запис.
- Розширено regression tests: перевіряється власний Item Level із 00 92, Combat Power у наступному записі та Group Finder Item Level із наступним map-load record.

### Корекція тестового очікування 00 92 — 2026-12-17

- Windows CI #181 підтвердив успішну компіляцію та запуск 167 AION 2 тестів; 166 пройшли. Єдиний збій був у тестовому очікуванні: fixture створює двох учасників, але assertion очікував одного. Значення Item Level у цьому тесті не було причиною збою.
- Виправлено очікуваний розмір тестової групи на 2. Наступний CI має повторно пройти весь набір тестів.

### WPF smoke-test layout simplification — 2026-12-17

- CI #183 підтвердив усі 168 тестів AION 2, включно з новими Group Finder та embedded-record тестами. Збій залишився лише в загальному WPF smoke test через тайм-аут під час штучного ContentPresenter.
- Спрощено UI-перевірку Twitch Drops: тест повертається до прямого завантаження DataTemplate, як у наявному робочому coupon smoke test, і перевіряє названу панель деталей для обох станів перегляду.


### CI coverage correction — 2026-12-17

- Повторна перевірка solution виявила, що проєкт `Liserdi.Presence.Core.Tests` був зазначений у `LISERDI.Presence.sln`, але не мав конфігурацій `Debug/Release` у `ProjectConfigurationPlatforms`. Через це стандартні `dotnet build/test LISERDI.Presence.sln` не включали Core-тести.
- Додано конфігурації `ActiveCfg` та `Build.0` для Debug і Release. Тепер повний solution CI має збирати та запускати Core.Tests разом із тестами AION 2 і App.
- Попередній CI #184 перевіряв 168 тестів AION 2 та 48 тестів App; Core.Tests (1 тест) залишався поза прогоном. Новий прогін має підтвердити повне покриття всіх трьох тестових проєктів.

## Святкове оформлення інтерфейсу — 2026-12-17

- Оновлено світлу палітру LISERDI Presence на теплі кремові та хвойно-зелені відтінки; основна структура й контрастність інтерфейсу збережені.
- Додано тонку різнокольорову новорічну гірлянду в зоні заголовка та 12 повільних сніжинок поверх вікна.
- Сніг реалізовано легкими WPF-анімаціями без зовнішніх зображень, таймерів чи фонових служб. Декоративні Canvas мають вимкнений hit-testing і не перехоплюють кліки по елементах інтерфейсу.
- Перемикача не додавали: після свят оформлення буде вручну повернуте до звичайної палітри.
- WPF smoke test перевіряє наявність гірлянди, сніжинок, storyboard та відсутність перехоплення введення декоративними шарами.

## Release highlights

- Додано новорічну гірлянду та легку анімацію снігу в інтерфейсі.
- Оновлено палітру на теплі зимові кольори з хвойно-зеленими акцентами.

## Адаптація святкової гірлянди до розміру вікна — 2026-12-17

- Причина: гірлянда була Canvas із фіксованими координатами під ширину початкового вікна, тому при зміні ширини частина декору не займала всю доступну смугу.
- Canvas гірлянди тепер розміщений у WPF Viewbox зі Stretch=Fill: провід і лампочки масштабуються по ширині разом із вікном, зберігаючи задану висоту.
- Додано перенесення рядків для підзаголовка у шапці та двох довгих описів на головній вкладці, щоб текст не обрізався при звуженні доступної колонки.
- WPF smoke test перевіряє режим масштабування гірлянди на двох різних ширинах, а також властивість TextWrapping трьох адаптивних написів. Логіку гри, Discord, Npcap і оновлення не змінено.

## Release highlights

- Виправлено розтягування новорічної гірлянди при зміні ширини вікна.
- Довгі підзаголовки тепер переносяться на наступний рядок замість обрізання.

### CI correction — WPF Stretch namespace — 2026-12-18

- Windows CI #187 failed during compilation of `CouponTabUiSmokeTests.cs`: the new adaptive-garland assertion referenced `Stretch.Fill` without importing `System.Windows.Media`.
- Added the missing namespace import in the test project. This is a test-compilation correction; it does not change application runtime behavior or the responsive layout implementation.
- A new Windows CI run must complete Build, all tests, packaging and release publication before this change is considered delivered.


## Посилення новорічного оформлення — 2026-12-18

- Палітру зроблено виразнішою: хвойний зелений, насичений святковий червоний, тепле золото та прохолодні зимові відтінки. Контраст тексту й основних поверхонь збережено.
- Гірлянду перемальовано: замість рівномірної тонкої кривої — кілька природних провисань дроту, різнокольорові лампочки різного нахилу та м'яке кольорове світіння. Висота декору збільшена, адаптивне масштабування за шириною збережене.
- Сніг збільшено з 12 малопомітних точок до 24 виразних шестипроменевих сніжинок різного розміру. Прибрано загальне приглушення шару; сніжинки залишаються неклікабельними та падають із різною швидкістю.
- WPF smoke test оновлено: перевіряє кількість і видимість сніжинок, товщину дроту, нову висоту гірлянди та адаптивну ширину на 600 і 900 px.
- Зміни лише в оформленні та UI smoke test; логіка AION 2, Npcap, Discord і оновлення не змінюється.

## Release highlights

- Посилено новорічну палітру та контраст святкових кольорів.
- Гірлянда отримала природні провисання, яскравіші лампочки та м'яке світіння.
- Сніг став помітнішим: 24 анімовані сніжинки замість 12 малих точок.


### CI correction — WPF Path type alias — 2026-12-18

- Windows CI #189 compiled the application projects but failed compiling the App smoke test because Path referred to both System.IO.Path and System.Windows.Shapes.Path.
- Replaced the broad WPF Shapes import with the explicit PathShape alias in the two visual-shape assertions. Runtime application code and the holiday artwork are unchanged.
- CI must complete Build, all test projects, publish and release steps before the refreshed holiday build is considered delivered.


## Перехід на традиційну різдвяну палітру — 2026-12-18

- Прибрано приглушені оливкові/болотяні відтінки з основного інтерфейсу: фон і картки тепер чисто-білі або нейтрально-білі, межі світло-нейтральні.
- Основний акцент — насичений хвойний зелений; святкові декоративні кольори обмежено тріадою білий / зелений / червоний. Золоті та сині лампочки прибрані.
- Гірлянда тепер чергує червоні, білі та зелені лампочки; білим лампочкам додано зеленуватий контур і м'яке світіння, щоб вони читалися на білому фоні.
- Збережено темне оформлення Discord-попереднього перегляду — воно імітує реальний вигляд Discord, а не палітру самого застосунку.
- Додано smoke-test перевірки ключових кольорів фону й святкових акцентів. Логіка AION 2, Npcap і Discord не змінювалася.

## Release highlights

- Основне оформлення переведено на білу основу з хвойно-зеленими та червоними акцентами.
- Гірлянда тепер використовує традиційні білий, зелений і червоний кольори.


## Перемикання палітр оформлення — 2026-12-18

- Додано три палітри в інтерфейс: «Святкова класика» (білий / зелений / червоний), «Крижана зима» (білий / синій / блакитний) і «Золоте Різдво» (теплий кремовий / золото / червоний).
- Перемикач розміщено в блоці оформлення на головній вкладці. Кольори застосовуються одразу до фону, поверхонь, тексту, кнопок, виділення вкладок, гірлянди та снігу.
- Обраний пресет зберігається в локальному `settings.json` разом з іншими параметрами й відновлюється при наступному запуску. Для старих файлів налаштувань залишається безпечна палітра за замовчуванням «Святкова класика».
- WPF smoke test перевіряє наявність трьох варіантів і перемикання кольорів між зимовою, золотою та стандартною палітрами. Ігрову логіку, Npcap і Discord не змінено.


### CI correction — theme palette Color type — 2026-12-18

- Windows CI #192 зупинився на Build: у WPF-застосунку з підключеним Windows Forms коротка назва `Color` стала неоднозначною між `System.Drawing.Color` і `System.Windows.Media.Color` у новому класі палітр.
- Додано явний псевдонім `MediaColor` для WPF-типу. Вигляд і поведінка палітр не змінюються; це виправлення компіляції.
- Потрібно, щоб наступний CI повністю пройшов Build, усі тести, публікацію EXE й реліз.


### CI correction — WPF palette resources are frozen — 2026-12-18

- Windows CI #193 compiled successfully; the App smoke test found that WPF automatically freezes `SolidColorBrush` values loaded from static resources. Mutating their `Color` property throws an InvalidOperationException.
- Palette switching now replaces brushes in the application resource dictionary and uses `DynamicResource` bindings throughout the App, MainWindow and FeedbackWindow, so existing controls receive the new colors immediately.
- Garland glow colors are separate dynamic `Color` resources; the test now checks resource replacement and live updates on an already-open window.
- A new Windows CI run must pass all tests and publish the release before the feature is considered delivered.

## Повне оновлення палітр і компактне меню тем — 2026-12-18

- Перероблено п'ять палітр: замість простої заміни плоских кольорів використовуються багатоступеневі градієнти для фону вікна, карток і бічної панелі.
- Додано делікатну геометричну текстуру, кольорові світлові відблиски та м'яку тінь основної панелі. Кольори й контраст адаптуються до кожної теми.
- Додано дві універсальні теми — «День» і «Ніч». Три святкові варіанти залишено.
- Прибрано окремий великий блок налаштування кольорів. Перемикач усіх п'яти палітр перенесено в компактне меню у верхню панель; вибір, як і раніше, зберігається в settings.json.
- WPF smoke test тепер перевіряє наявність градієнтів, текстурного шару, тіні, п'яти варіантів меню та застосування теми «Ніч».

## Release highlights

- Повністю оновлено оформлення: градієнтні поверхні, текстурні акценти, світлові відблиски й м'які тіні.
- Додано палітри «День» і «Ніч», збережено три святкові варіанти.
- Перемикач тем перенесено в компактне меню у верхню панель.

## Виправлення контрастності тексту в палітрах — 2026-12-18

- Посилено контраст дрібних підписів у світлих темах і залишено світлі читабельні відтінки в темній темі.
- Статуси готовності, помилок та очікування більше не задають фіксований темний текст: колір тексту й індикаторів береться з активної палітри та оновлюється під час перемикання.
- Кнопки підтвердження використовують окремий контрастний колір тексту для кожної теми; у темній темі текст темний на світлому градієнті кнопки.
- Технічне поле діагностики та елементи випадаючих списків переведено на ресурси активної теми.
- WPF smoke test перевіряє наявність ресурсів контрасту й їхні значення у темній палітрі.

## Release highlights

- Виправлено малоконтрастні підписи та статуси в усіх палітрах.
- Кнопки, випадаючі списки й діагностичне поле тепер підлаштовують текст під активну тему.

## Остаточне виправлення вкладок і меню палітр — 2026-12-18

- Маркер активної вкладки винесено в окрему колонку. Він більше не накладається на першу літеру назв «Головна», «Промокоди» та інших пунктів.
- Стандартний системний ComboBox замінено власним оформленням: заокруглений елемент, акуратна стрілка, тематичне меню з плавною появою та окремими станами наведення/вибору.
- Вибраний напис у меню тепер явно отримує текстовий колір активної палітри; переведено також текст пунктів списку, щоб напис «Ніч» залишався читабельним.
- Тести перевіряють структуру вкладки без перекриття тексту, колір вибраного пункту й випадаючого меню в усіх п'яти палітрах, а також меню зворотного зв'язку.
- Виправлено застарілі очікувані значення акцентних кольорів у smoke test після попереднього коригування контрастності.

## Release highlights

- Риска активної вкладки більше не перекриває назви розділів.
- Меню вибору палітри та інші випадаючі списки мають сучасне оформлення й читабельний текст у світлих і темній темах.
- Розширено Windows UI-тести для вкладок, ComboBox, зворотного зв'язку та контрастності п'яти палітр.


## Виправлення клікабельності меню палітр — 2026-12-18

- Причина: зона натискання перемикача випадаючого списку займала лише вузьку колонку зі стрілкою. Клік по назві активної палітри або по решті поля не відкривав меню.
- Перемикач тепер займає всю ширину поля, а стрілка залишається вирівняною праворуч. Напис палітри не перехоплює натискання.
- Додано UI regression-перевірку: кнопка відкривання має перекривати обидві колонки поля, а Presenter вибраного напису має бути виключений із hit-testing.
- Зміни не зачіпають збереження налаштувань, самі палітри чи логіку Discord/AION 2.


## Підготовка репозиторію до відкриття — 2026-12-28

- Прибрано дублювальне завантаження EXE до GitHub Actions Artifacts: повна збірка вже публікується як asset у окремому репозиторії релізів, тому зберігати ще одну копію після кожного запуску немає потреби.
- Готові EXE та SHA256SUMS залишаються у LISERDI-Presence-Releases; компіляція, тести та публікація релізів не змінені.
- README підготовлено до відкритого вихідного репозиторію з новою адресою LISERDI-Presence.
- Перейменування репозиторію та перемикання його видимості виконуються окремо в налаштуваннях GitHub.


## Незалежність релізів від webhook зворотного зв'язку — 2026-12-28

- Публікація Windows EXE, підготовка release notes та створення релізу більше не залежать від наявності PRESENCE_FEEDBACK_WEBHOOK.
- Якщо webhook буде видалено або не задано, застосунок збиратиметься з порожнім FeedbackWebhookEndpoint; форма зворотного зв'язку буде недоступною, але CI та випуск оновлень продовжать працювати за наявності PRESENCE_RELEASES_TOKEN.
- Умова публікації релізу тепер перевіряє лише PRESENCE_RELEASES_TOKEN. Сам секрет залишається в налаштуваннях GitHub Actions і не публікується у вихідному коді.


## Перехід лише на компактну .NET 10 збірку — 2026-12-28

- Майбутні релізи міститимуть лише `LISERDI-Presence-Net10.exe` та його SHA-256 checksum. Збірку self-contained приблизно 75 МБ вилучено з publish script і списку релізних файлів.
- Компактний EXE обмежений 20 МБ на етапах публікації та автооновлення; очікуваний розмір — близько 1 МБ.
- Для запуску потрібен .NET 10 Desktop Runtime x64. README, сторінку релізів, перший запуск, діагностику та повідомлення автооновлення оновлено відповідно.
- Автооновлення більше не має fallback на `LISERDI-Presence.exe`. Якщо Runtime відсутній, користувач отримує офіційне посилання Microsoft для його встановлення.
- CI більше не читає `PRESENCE_FEEDBACK_WEBHOOK`, не генерує endpoint під час build і не використовує скрипт підготовки webhook. Публікація релізів залежить лише від `PRESENCE_RELEASES_TOKEN`.
- Додано regression-тести вибору лише Net10 asset, відмови від self-contained fallback та зрозумілої помилки без Runtime.

## Release highlights

- Прибрано 75-МБ self-contained збірку: тепер публікується лише компактний EXE приблизно 1 МБ.
- Для запуску потрібен .NET 10 Desktop Runtime x64; встановлюється один раз.
- Автооновлення завантажує лише компактну збірку й більше не має великого запасного файлу.


## Перейменування та відкриття вихідного репозиторію — 2026-12-28

- Основний репозиторій перейменовано з `LISERDI-Voice` на `LISERDI-Presence`.
- Видимість репозиторію змінено на Public. Посилання GitHub автоматично перенаправляються на нову назву.
- Відкритий репозиторій продовжує публікувати лише компактну .NET 10 збірку; готові релізи й надалі зберігаються в окремому LISERDI-Presence-Releases.


## Публікація компактного релізу v0.4.221 — 2026-12-28

- Публічний реліз v0.4.221 успішно створено в LISERDI-Presence-Releases. Єдиний EXE — `LISERDI-Presence-Net10.exe`, 1 039 998 байтів; додано SHA256SUMS.txt.
- Windows CI #221 пройшов повністю: Restore, Build, усі 221 тести, компактний publish і публікація релізу.
- Розкладено по одній збірці на ref: нові push-запуски CI скасовують застарілі паралельні збірки, щоб вони не публікували релізи в неправильному порядку.


## Відновлення моніторингу промокодів і Twitch Drops — 2026-12-28

- Перевірено архітектуру: застосунок не сканує Steam/Twitch напряму. Він завантажує окремі JSON-фіди з LISERDI-Presence-Releases при старті, відкритті вкладки, щогодини або за натисканням «Оновити список».
- Coupon monitor (кожні 30 хв) виявляє нових кандидатів і створює GitHub Issue для ручної перевірки; він не змінює feed автоматично. Push-запуск #54 успішний, усі 3 тести сканера пройшли. Steam резервні джерела доступні; Purple Lounge один раз відповів timeout і був позначений попередженням.
- Twitch Drops monitor (щогодини) оновлює службовий звіт GitHub Issue #2; він теж не змінює клієнтський JSON автоматично. Push-запуск #51 успішний, 3 тести сканера пройшли, всі 4 джерела відповіли без помилок.
- Для актуального клієнтського фіда перевірено офіційний Steam News API замість нестабільного RSS та оновлено дані Releases: три активні Global купони й офіційна кампанія Season 2 Holidays in Atreia (7 нагород, 30 хв–10 годин перегляду, claim до 20.01.2027 08:59 CET).
- Додано regression-тест парсингу актуальної Season 2 кампанії, 7 нагород і дедлайну отримання.
- Публікація нових даних відокремлена від застосунку: фіди оновлюються незалежно, тож для наступних перевірених купонів/кампаній не потрібен новий EXE. Новий EXE потрібен лише для змін коду чи виправлень клієнта.

## Release highlights

- Оновлено список підтверджених Global промокодів AION 2.
- Додано актуальні Twitch Drops Season 2 з 7 нагородами та дедлайном отримання до 20 січня.
- Відновлено перевірки джерел; дані завантажуються окремо від оновлень застосунку.


## Відновлення фідів і реліз LISERDI Presence v0.4.228 — 2026-12-28

- Підтверджено й опубліковано нові клієнтські JSON-фіди в LISERDI-Presence-Releases. Промокоди: AION2WITHYOU, SEASON2CELEBRATION, THANKSFROMAION2. Twitch Drops: активна офіційна кампанія Holidays in Atreia — Season 2, сім нагород, claim deadline 20.01.2027 08:59 CET.
- Coupon monitor run #54 успішний: 3 тести, повний скан завершився. Нових невідомих кодів не знайдено; PURPLE Lounge у цьому запуску відповів timeout, інші резервні джерела дали відповідь.
- Twitch Drops monitor run #51 успішний: 3 нові тести Steam News API, 4 джерела перевірені без помилок. Службовий звіт GitHub Issue #2 оновлено.
- Cron-розклади моніторів збережені: купони кожні 30 хвилин, Twitch Drops щогодини. Push-запуски після відкриття репозиторію підтверджують, що Actions працюють; успішні cron-запуски після повторного відкриття ще слід окремо перевірити.
- Важливе розділення: сканери створюють кандидати/звіт у GitHub Issues, але не публікують неперевірені дані в клієнтські JSON автоматично. Клієнт отримує лише дані, додані до release repo після перевірки.
- Додано App regression-тест для структури Season 2 Drops: 7 нагород, активний часовий проміжок і дедлайн отримання.
- Windows CI #228 успішний: Restore, Build, 222 тести, компактний publish і публікація v0.4.228. EXE 1 039 998 байтів, SHA-256 `1635ef227a6384614488759c8246dbd78d036972667cd6e782612b56cabf76cd`.

## Release highlights

- Оновлено підтверджені Global промокоди AION 2 і Twitch Drops Season 2.
- Додано перевірку актуальної структури кампанії та її дедлайнів.
- Відновлено успішні запуски моніторів промокодів і Twitch Drops.
