# Changelog

All notable changes to ServerKeybinds. Versions follow the csproj `<Version>`; dates are the
commit dates on `main`. `KeybindRegistry.ApiVersion` was bumped in lockstep through 6.0.0 and is
frozen at 6 as a diagnostic since 6.1.0.

## Unreleased (port-15)

- 6.10.1: a slider's zero is held until the client reports its settings status. The 15.0 beta client has no settings tab,
  never reports a status and answers zero for sliders it did not draw, which silenced all plugin music for it. A saved
  zero from a client with the tab still arrives.
- 6.10.0: PlayerUI shows the "use .binds" notice, through the new `ConsoleBindNotice.Show`. HsmAdapter is no longer used.
- 6.9.0 adds `KeybindRegistry.IsUseGesture`, so a consumer can ignore a double sneak or sprint without
  ignoring a bound key pressed in that stance.
- 6.8.0 adds the shared ability strip and spare equipment key from the 14.x 6.6.0 below.
- The beta reminder and console help show manual `.kb p` and `.kb s` alongside the built-in controls.
- 6.7.0 adds native coin and movement controls for shared Primary and Secondary Use on beta clients without SSS.

- 6.6.1: `.binds` suggests a free letter for keys the beta client's `cmdbind` rejects (mouse buttons,
  modifiers), so 主要使用, 次要使用 and 技能修饰键 lines bind as pasted, and for X, G and 1, whose presses
  also switch the held item on that client (技能 2 no longer defaults to X).

- 6.6.0 exposes console control availability and visible binding commands to HUD consumers.
  Console lookup now checks a single active entry and the help listing avoids duplicate suggestions.

- Temporary console-bind fallback for the 15.0 beta client, which has no Server-Specific Settings
  tab: player console commands `.binds` and `.kb <name> [tap|toggle]`, a reminder for clients that
  never report a settings version, and the `console_bind_fallback` config key (default on). No
  public API change. See README "Console-bind fallback".
- `.binds` prints each `cmdbind` command alone on its own line, under its label, so it can be typed
  or pasted as shown. A label on the command's line became part of the bound command.
- The `.binds` reminder repeats every round until the player's first accepted `.kb`, instead of
  showing once per server session.
- Reserve block 1230000 (`SssIdBlocks.PlayerUi`) for PlayerUI's HUD size setting.
- Reserve block 1260000 for EmoteSystem on 15.0: PlayerUI's HUD size already uses 1230000 there.

## 6.6.0 (14.x) - Unreleased

- Share one ability strip across role and held-item providers. Fixed inputs keep their handlers.
- Retire ability local 12 to protect saved proximity-voice bindings.
- Reserve ability local 13 for the spare equipment key, suggested Y. It appears while a held-item
  provider is registered and handles an action when both of the first two slots are occupied.
- Discard stale item presses before a newly available role handler can act on them.

## 6.5.1 - 2026-10-05

- Pace coordinated refresh bursts to two candidates per wake-up; preserve the existing debounce,
  per-player send limits and latest-view resolution.
- Skip settings construction while a refresh is rate-limited and send the same prepared collection
  used for fingerprinting, avoiding a second settings build/hash. Record dropdown/default state only
  for the delivered collection.
- Reuse refresh candidate storage instead of allocating a pending-player array on every pass.

## 6.5.0 - 2026-10-02

- `AbilityKeys`: the ability keys every role shares (主要使用, 次要使用, 技能 1-3 and 技能修饰键) in
  block 1090000 under the "技能按键" header at `Order(-1000)`. Consumers (reinforcements-system,
  ScpTiers, SCP999) lease them with `AbilityKeys.Acquire` and claim presses for the roles they own;
  `AbilityKeyExtras` lets a consumer keep its own controls in the group at ids it already ships. The
  block keeps the ids and control types reinforcements-system shipped, so players' saved bindings
  carry over. `SssIdBlocks.AbilityKeys` is new and `SssIdBlocks.Reinforcements` stays as an obsolete alias.
- `KeybindBlock.Add` overload taking `Func<Player?, bool> preventInteractionOnGuiFor`: the "ignore
  while a GUI is open" flag is decided per recipient at each personalised send. SCP-079 uses it to
  keep its ability keys working inside the camera interface.
- Blocks 9100000 (ScpTiers) and 1180000 (Scp999) are retired: no plugin claims them any more, and
  they stay reserved so a reused id cannot inherit players' old saved keys.
- `AbilityKeys` ids (`PrimaryUseId`, `SettingId`, `BlockSettingId`, ...) include `KeybindRegistry.IdOffset`.

## 6.4.0 - 2026-10-02

- Foreign settings default to `Merge`, so other plugins' Server-Specific Settings keep working beside
  the registry. A server that wants exclusive control sets `foreign_settings: Block` in
  `LabAPI/configs/<port>/ServerKeybinds/config.yml`; `keybinds foreign block|merge` saves that file.
- A foreign entry that uses one of the registry's ids now keeps it; the registry withdraws its own
  entry and response routing for that id and logs the collision once, instead of overwriting it.
- The 30-second reconcile only repairs players who never received a registry send; it no longer
  re-sends over another plugin's `SendToPlayer` collection.
- `KeybindRegistry.IdOffset` shifts every block base and category header id; `YieldedSettingIds` and
  `ForeignSettingsPresent()` expose collision state, also printed by `keybinds foreign`.

## 6.3.0 - 2026-09-25

- Block 31000 reserved for the SecretLabNAudio.Demo sample keybind.
- Foreign settings are blocked by default: entries written into `DefinedSettings` without a
  registry block are stripped on rebuild and on the next send, logged once per id, and listed by
  the new `keybinds foreign` RA subcommand. `KeybindRegistry.ForeignPolicy = Merge` restores the
  additive behaviour; `keybinds foreign block|merge` switches it at runtime.
- Blocks reserved for the ported production plugins: `AdditionalNameTags` 29000, `PlayerBadge`
  30000, `ScpTiers` 9100000 (historical ids kept as locals), `MvpSystem` now at 25000 local 1,
  `CustomizableUi` 530000 with historical ids as locals 210+.
- README id table corrected: `AircraftCarrier` is 1170000; bot lane blocks listed.

## 6.2.0 - 2026-09-25

- Per-player entries ported from the bot lane fork so that fork can be retired: `AddDropdownForPlayer`
  and `AddButtonForPlayer` with `DropdownModel`/`ButtonModel` (`Hidden` omits the entry for one player),
  `DropdownSelection` validated against the option list that player was actually sent, and
  `SssInterest`-routed refreshes (`SetPlayerInterests`, `InvalidatePlayer`,
  `InvalidatePopulationBoundary`, `RequestPlayerRefresh`) through one debounced, rate-limited budget
  that sends via the existing delivery coordinator. `keybinds status` reports the refresh budget.
- `AddNative` factories may return null to omit the entry for that recipient.
- Id table: `ScpslBotWarmup` 1130000, `StatsBots` 1131000, `ScpslBotTools` 1132000 recorded;
  `AircraftCarrier` moved to 1170000 because 1130000 was already deployed on the bot lane.
- Unit tests under `tests/PerPlayerEntries.Unit`. See `docs/per-player-entries.md`.

## 6.1.0 - 2026-09-24

- Contract frozen: the public surface is additive-only and never re-signatured; every server runs
  the newest build. `ApiVersion` stays 6 as a startup-log diagnostic only; consumers no longer
  probe it by reflection or document "requires API N". The csproj comment that told consumers to
  reflect-probe is gone.
- New entry types: `AddButton` (`SSButton`, click or completed hold, nothing on acquisition) and
  `AddPlaintext` (`SSPlaintextSetting`, reports on acquisition, cut to the character limit).
- `AddNative` escape hatch accepts any `ServerSpecificSettingBase`: the factory receives the
  absolute id and the recipient, must build with that id, and gets the raw response with only the
  visibility gate applied. A new native entry type no longer needs a library release.
- Startup identity: the first `Enable()` logs
  `[ServerKeybinds] ServerKeybinds <version> (API 6) loaded from <path> sha256 <hash>` and logs
  an error for every second ServerKeybinds assembly in the process, with its path and hash.
- Build contract: consumers build the library from source through a `ProjectReference` with the
  `ServerKeybindsProject` property convention documented in the README; a consumer build with
  `-p:DeployToLocalServer=true` refreshes every deployed copy under the local LabAPI install.
- Install location is documented by the host's `LabApi-<port>.yml` loader configuration instead
  of `dependencies/global`; on SR1 that is `LabAPI/plugins/7777`.
- Id table catch-up: `Scp5kGanzir` reserved at 1150000 (aircraft, jetpack and naval insertion);
  `CementExamples` (scpsl-plugin-examples teaching block) moved from 1150000 to 1160000 to clear
  the Ganzir collision. Chinese onboarding guide added under `docs/`.
- Assembly and file version 6.1.0.0.

## 6.0.0 - 2026-09-19

- API 6: shared per-player **plugin music volume** beside the mute toggle, at id 24002
  (`PluginMusicPreferences.VolumeSettingId`). Started as a 100/75/50/25 % dropdown, became an SSS
  slider snapping to speaker steps, then a 0-100 percent applied per listener before Opus encoding
  (`VolumePercentOf`, `VolumeOf`, `SetVolumePercent`, `VolumePercentChanged`), mirrored by UserId
  to `plugin_music_volume.txt`. Consumers that keep the stock single-stream transmitter play at
  full volume for everyone.
- Global Music Player 2.1 was the first consumer of the slider.

## 5.0.0 - 2026-09-14

- API 5: shared persistent **plugin music preference** (`PluginMusicPreferences`): a leased
  Announcements block at 24000 with an On / Muted two-button toggle at 24001, mirrored by UserId
  to `plugin_music_muted.txt` and read into memory before settings arrive. Id 24001 and the
  two-button type retain the client preferences saved for Global Music Player's default toggle;
  GMP's custom ids are no longer used, and its `gmpmute`/`gmpunmute` aliases now set this
  preference.
- ReinforcementsSystem, ScriptedWarhead (Omega) and Global Music Player were verified as
  consumers with a dummy-driven live probe (`tests/MusicPreferences.Live`) and a unit harness
  (`tests/MusicPreferences.Unit`).
- `Scp966` block reserved at 1140000.

## 4.0.0 - 2026-08-30

- API 4: **self-healing delivery** (`SettingsDeliveryCoordinator`). The personalised pack is sent
  with wire version 4, join readiness and acknowledgement are each retried a bounded three times,
  and a paced reconcile send repairs the collection after 30 s without a registry send. Reconcile
  defers while the settings tab is open or a key is latched; a latch defers at most one further
  interval, then is released as stale. A version-4 status report or any registry-owned response
  acknowledges a pending send.
- Diagnostics: `KeybindRegistry.Debug` gates a reason-tagged per-send audit line and the
  formerly silent join-send skip branches; `KeybindRegistry.PressTrace` gates a trace line at every
  routing decision.
- Self-registered RA command `keybinds` (alias `skb`): `status <id|name>`, `resend <id|name>`,
  `trace on|off`. LabAPI does not scan libraries for commands, so the registry registers it on the
  first Enable.
- Hygiene: press latches clear on role change (release edge dispatched first, so hold-to-act
  consumers are never stranded) and round restart; every per-player store is keyed by UserId and
  pruned on `ReferenceHub.OnPlayerRemoved`, closing the destroyed-hub-key hazard and the reused
  session player id inheriting another player's state.

## 3.0.0 - 2026-08-25

- API 3: **registry-owned menu order**. Blocks declare `InCategory(SettingsCategory)` and sort by
  `(category, Order, base id)`; the registry synthesises one `SSGroupHeader` per category at
  `RegistryHeaders (23000) + (int)category` and demotes each block's own header to a
  reduced-padding sub-header. Previously the menu was `Dictionary` enumeration order (plugin load
  order), and `DefinedSettings` was built foreign-first so every registry setting sat below the
  plugins that merge into the array themselves; registry entries now lead.
- `Order(int)` breaks ties within a category so the most-used settings can be pinned to the top.
- `AddTwoButtons` wraps the native `SSTwoButtonsSetting`; `AddTextArea` wraps `SSTextArea`.
- Per-player two-button defaults: an `AddTwoButtons` overload taking `Func<Player, bool>` decides
  the starting position per recipient; `DefaultTwoButtonsFor(player, settingId)` returns the default
  actually sent (recorded at serialisation, not recomputed) so an untouched acquisition report is
  not mistaken for a choice.
- Review fixes: `ApiVersion` became a static property (as a `const` it was inlined, so a version
  guard could never fire); `InCategory` rejects undeclared enum values (an unknown value invented a
  header the registry could not strip); `ClaimBlock` rejects base 23000; `LogBlock` reports value
  settings, text areas and the category (a toggle-only block used to log an empty list).
- Documented traps: converting a dropdown to a two-button toggle resets every player's saved value
  because the PlayerPrefs key contains the type code; a keybind default is only ever a
  `SuggestedKey`.
- Category header language via `KeybindRegistry.Language`. Adds a `Unity.TextMeshPro` reference
  required by `SSTextArea`'s constructor.

## 2.0.0 - 2026-08-14

- API 2: additive server settings registry. `AddDropdown`, `AddSlider` and `VisibleTo` join the
  block builder; the registry owns the single additive merge into `DefinedSettings`, personalised
  joining-player sends, setting-response visibility gates and collision detection. Consumers must
  not create a parallel global-settings merge path.
- `CustomItems.dll` hard-depends on the library.

## 1.0.0 - 2026-08-04

- Standalone repository established from the metarepo. API 1: `KeybindRegistry.ClaimBlock`,
  `KeybindBlock.Header`/`Add`/`SettingId`/`Enable`/`Disable`, fixed 1000-wide id blocks in
  `SssIdBlocks`, rising/falling key edges and `KeybindInfo` diagnostics. Deployed as a LabAPI
  `dependencies/global` library.
