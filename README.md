# ServerKeybinds

`ServerKeybinds.dll` is the process-wide owner of SCP:SL Server-Specific Settings (SSS) for
metarepo plugins. It is a shared library, not a LabAPI plugin: it owns the single additive merge
into `ServerSpecificSettingsSync.DefinedSettings`, the personalised join send, the menu order,
per-player visibility, key press/release edges, reliable delivery and id-collision detection.
A consumer plugin must not create a parallel merge path or call `SendToPlayer` itself.

`CustomItems.dll` hard-depends on ServerKeybinds; any custom-item plugin that needs settings or
keybinds uses this registry.

## Contract

- The public surface is **additive-only**. Members are never removed or re-signatured, so a
  consumer built against any earlier build runs against the current one.
- `KeybindRegistry.ApiVersion` is a startup-log diagnostic only. Nothing branches on it;
  consumers must not probe it and must not document "requires API N".
- Every server runs the newest build. The assembly is not strong-named, so the CLR binds by simple
  name and any build satisfies any consumer. `<Version>` in the csproj is SemVer for humans: the
  minor is bumped for additions, the major is reserved for a break the contract forbids. Reserving a
  block in `SssIdBlocks` is table data: it needs no version bump, changelog entry or redeploy.
- New native entry types are covered without a library change through `AddNative` (below).
- Consumers build the library from source through a `ProjectReference`. The metarepo's shared
  build props supply `ServerKeybindsProject` (see "Build dependencies" in the metarepo's
  `docs/local-test-environment.md`); `-p:ServerKeybindsProject=<path>`
  overrides it:

```xml
  <Import Project="$(SCPSL_METAREPO)\build\scpsl-deps.props" Condition="'$(SCPSL_METAREPO)' != '' And Exists('$(SCPSL_METAREPO)\build\scpsl-deps.props')" />
  <!-- ...the consumer's own properties and references... -->
  <ItemGroup>
    <ProjectReference Include="$(ServerKeybindsProject)" Private="false" />
  </ItemGroup>
  <Target Name="RequireServerKeybindsProject" BeforeTargets="BeforeBuild" Condition="!Exists('$(ServerKeybindsProject)')">
    <Error Text="ServerKeybinds.csproj not found. Set SCPSL_METAREPO to the metarepo checkout, or pass -p:ServerKeybindsProject=&lt;path&gt;." />
  </Target>
```

`Private="false"` keeps the consumer's output free of its own `ServerKeybinds.dll` copy. A consumer
build with `-p:DeployToLocalServer=true` also refreshes every deployed `ServerKeybinds.dll` copy
under the local LabAPI install, because the `ProjectReference` builds this project with the same
global property.

Standalone build: `dotnet build ServerKeybinds.csproj -c Release -p:SCP_SL_MANAGED=<path to SCPSL_Data\Managed>`
produces `bin/Release/net48/ServerKeybinds.dll`.

## Installation

Install **exactly one copy per server**, in the folder that port's `LabAPI/LabApi-<port>.yml`
loader reads. On SR1 production that is `LabAPI/plugins/7777`: its loader lists only the port
folders, so `plugins/global` and `dependencies/global` are never read. Check the host runbook
before placing the file. A copy in an unread folder is silently ignored, and a stale copy in the
read folder wins over a fresh copy anywhere else.

The first `Enable()` logs which build is active:

```
[ServerKeybinds] ServerKeybinds <version> (API 6) loaded from <path> sha256 <hash>
```

If a second ServerKeybinds assembly is loaded in the same process, the registry logs an **error**
naming that copy's path, version and hash beside the line above. Two copies mean two registries
and two join-send owners; the stale or forked copy must be removed. Each enabled block also logs
`'<owner>' enabled block <base> under <category> [<entries>]`, and the first Enable logs the
registration of the `keybinds` RA command.

## Id allocation

Every consumer owns one fixed, 1000-wide block: id = `base + local`, where local 0 is the block
header and 1..999 are entries. `SssIdBlocks` is the reservation table; the runtime is the
enforcement: `ClaimBlock` rejects a base that is not 1000-aligned or equals `RegistryHeaders`, and
`Enable()` throws when two blocks share a base, whatever constants they used. A plugin may ship
with a new aligned base and add the table row in the same change; adding a row is bookkeeping,
not a contract change. Settings written into `DefinedSettings` by anything other than a block are
foreign; see [Foreign settings](#foreign-settings).

| Base | Constant | Owner |
| --- | --- | --- |
| 1060000 | `Scp106` | scp-106 abilities |
| 1090000 | `AbilityKeys` (`Reinforcements` is an alias) | shared ability keys; see [Shared ability keys](#shared-ability-keys) |
| 1091000 | `ReinforcementsMedic` | reinforcements-system Medic |
| 1092000 | `SerpentsHand` | reinforcements-system Serpent's Hand |
| 1100000 | `GocNuke` | goc-nuke (reserved, unused) |
| 1110000 | `SpinBot` | SpinBot observer controls |
| 1120000 | `InvincibleWarMark` | InvincibleWarMark ability |
| 1130000 | `ScpslBotWarmup` | SCPSLBot warmup controls (bot lane) |
| 1131000 | `StatsBots` | StatsBots display preferences and title picker (bot lane) |
| 1132000 | `ScpslBotTools` | SCPSLBot staff tools (bot lane) |
| 1140000 | `Scp966` | SCP-966 and night vision |
| 1150000 | `Scp5kGanzir` | Ganzir aircraft, jetpack and naval insertion |
| 1160000 | `CementExamples` | scpsl-plugin-examples teaching code only; never deployed beside a product |
| 1170000 | `AircraftCarrier` | AircraftCarrier barrage and drone |
| 1180000 | `Scp999` | retired; never reuse |
| 1200000 | `SpatialSurveyMarkers` | SpatialSurveyMarkers survey mode |
| 1210000 | `ScpProximityVoice` | SCP proximity voice hold modifier |
| 1220000 | `KillEffects` | KillEffects sponsor effect picker |
| 1230000 | `PlayerUi` | PlayerUI HUD size (15.0) |
| 1240000 | `GlobalMusicTower` | Global Music Player staff controls (1240001–1240009) |
| 1250000 | `FpcPerf` | FpcPerf per-player switches for its client relief limits |
| 1260000 | `EmoteSystem` | EmoteSystem emote wheel, standing face and wheel slots (1230000 on 14.x) |
| 1270000 | `ChaosRally` | Chaos Rally car reset key (15.0) |
| 9100000 | `ScpTiers` | retired; never reuse |
| 23000 | `RegistryHeaders` | the registry's own category headers; not claimable |
| 24000 | `GlobalMusic` | shared plugin music (24001 mute, 24002 volume) |
| 25000 | `MvpSystem` | MvpSystem music toggle at local 1 |
| 26000 | `EffectDisplay` | reserved; the plugin still uses 2030/2031 |
| 27000 | `NewPlayerGuide` | single opt-out toggle defined by SB_WelcomeMessage, read by reinforcements-system |
| 28000 | `ProjectMer` | tool-gun schematic selector |
| 29000 | `AdditionalNameTags` | prefix toggle, custom name text and mode |
| 30000 | `PlayerBadge` | badge picker at local 1 |
| 31000 | `SecretLabNAudioDemo` | SecretLabNAudio.Demo grab-slider keybind at local 1 |
| 530000 | `CustomizableUi` | CustomizableUIMeow HUD toggles; keeps its historical ids as locals 210+ |

A retired block stays reserved and is never claimed again: the client keeps a player's saved keys
under the old ids, so a reused id would inherit them.

## Usage

```csharp
KeybindBlock block = KeybindRegistry.ClaimBlock(SssIdBlocks.MyPlugin, "My Plugin")
    .InCategory(SettingsCategory.Gameplay)
    .Header("我的插件")
    .VisibleTo(HasAccess)
    .AddTextArea(9, "建议按键需要玩家自行采纳。")
    .Add(1, "切换", KeyCode.V, "切换功能。", OnToggle)
    .AddDropdown(2, "模式", new[] { "A", "B" }, 0, "选择模式。", OnMode)
    .AddSlider(3, "速度", 0f, 100f, 50f, true, "0", "{0}", "设置速度。", OnSpeed)
    .AddTwoButtons(4, "提示", "开启", "关闭", defaultIsB: false, "关闭提示。", OnTips);
block.Enable();   // in Plugin.Enable
// block.Disable(); in Plugin.Disable
```

Local ids must be unique within the block and 0 is reserved for `Header(name)`; violations throw
at registration. Entries added after `Enable()` re-merge immediately. `block.SettingId(local)`
returns the absolute id, for example to render key glyphs elsewhere. A block emits its headers,
then text areas, then keybinds, then value settings. Every label, hint and caption is authored and
localised by the consumer.

## Entry types

- **`Header(name)` / `Header(local, name)`** — a group header. It renders as a reduced-padding
  sub-header beneath the category header the registry synthesises.
- **`AddTextArea(local, content, foldout, collapsedText)`** — read-only text directly under the
  header, above the keybinds. `SSTextArea` has `UserResponseMode.None`, so it costs no client
  response and cannot be forged back at the server.
- **`Add(local, label, defaultKey, hint, onPressed, onReleased?, preventInteractionOnGui,
  allowSpectatorTrigger)`** — a keybind. `onPressed` fires on the rising edge, `onReleased` on
  the falling edge for hold-to-act. The default key is only a **suggestion**: the native parameter
  is `SuggestedKey` and `SerializeEntry` sends nothing else; `AssignedKeyCode` is client-owned and
  the player must click the client's apply-suggestion control. Say so in an `AddTextArea` next to
  the keybinds. Presses are latched per UserId, so a repeated press without a release is ignored;
  role change, registry rebuild and round restart release latches and dispatch the release edge
  first, so a hold-to-act consumer is never left held. The overload taking
  `Func<Player?, bool> preventInteractionOnGuiFor` in place of the bool decides the flag per
  recipient at every personalised send (null for the shared array; a throwing resolver counts as
  true), for keys some roles must use inside a native GUI. The flag is part of the sent entry, so call
  `KeybindRegistry.RequestPlayerRefresh` when the answer changes for a player.
- **`AddDropdown(local, label, options, defaultIndex, hint, onChanged, entryType)`** — the
  callback receives the validated, clamped index.
- **`AddTwoButtons(local, label, optionA, optionB, defaultIsB, hint, onChanged)`** — the native
  on/off control; the callback receives `true` when the player picks option B. The overload taking
  `Func<Player, bool> defaultIsBFor, bool fallbackIsB` decides the starting position per player at
  every personalised send (the fallback shapes only the shared array nobody receives; a throwing
  resolver falls back too). The client reports its value on **acquisition** as well as on change,
  so a callback is not proof the player touched anything: compare against
  `KeybindRegistry.DefaultTwoButtonsFor(player, settingId)`, which returns the default that player
  was actually sent. **PlayerPrefs caveat:** the client stores values under
  `SrvSp_<server>_<typeCode>_<settingId>` (`ServerSpecificSettingBase.GeneratePrefsKey`), and the
  type code is part of the key, so converting an existing dropdown to a two-button toggle silently
  resets every player's saved choice. Do that deliberately.
- **`AddSlider(local, label, min, max, default, integer, valueFormat, displayFormat, hint,
  onChanged)`** — the callback receives the value clamped to the range.
- **`AddButton(local, label, buttonText, hint, onPressed, holdTimeSeconds?)`** — fires once per
  click, or once per completed hold when a hold time is given. A button has no stored value, so
  nothing fires on acquisition.
- **`AddPlaintext(local, label, hint, onChanged, placeholder, characterLimit, contentType)`** — a
  text field. Like every value setting it reports on acquisition too, so the first callback
  carries the player's saved text (or an empty string), not an edit. Text is cut to the limit.
- **`AddNative(local, label, factory, onResponse?)`** — the escape hatch for any
  `ServerSpecificSettingBase` the typed helpers do not cover. The factory receives the absolute
  setting id and the recipient of the personalised send (null for the shared array), is called once
  per send, and **must** construct the entry with that id; a different id throws. `onResponse`
  receives the raw deserialised client response for that id. The registry applies its visibility
  gate and nothing else, so a keybind registered this way sees both edges and gets no press latch.

Per-player entries (`AddDropdownForPlayer`, `AddButtonForPlayer`), validated selections and
interest-routed refreshes are described in [docs/per-player-entries.md](docs/per-player-entries.md).

## Shared ability keys

`AbilityKeys` is the one set of keys every role shares. A player holds one role at a time, so a small
set serves every custom SCP and human role, and players bind each key once per server. Native keybinds
start unassigned, so every extra key is a setup step for new players. The block is
`SssIdBlocks.AbilityKeys` (1090000; `SssIdBlocks.Reinforcements` is the same value, kept as an alias),
in `Gameplay` at `Order(-1000)` under the Chinese header "技能按键", with a Chinese help text area at
local 9.

| Id | Label | Suggested key |
| --- | --- | --- |
| 1090001 | 主要使用 | `Mouse0` |
| 1090002 | 次要使用 | `Mouse1` |
| 1090004 / 1090005 / 1090006 | 技能 1 / 技能 2 / 技能 3 | `Z` / `X` / `T` |
| 1090007 | 技能修饰键（按住） | `LeftControl` |
| 1090013 | 装备备用键 (when a held item provider is loaded) | `Y` |

Ids and control types in this block are fixed. The client saves a key as
`SrvSp_<server>_<typeCode>_<settingId>`, so changing an id or a type discards players' saved
bindings; label, header and order are not part of that key.

```csharp
IDisposable lease = AbilityKeys.Acquire(
    "MyPlugin",
    onDown: (player, key, modifierHeld) => OwnsRole(player) && Handle(player, key, modifierHeld),
    onUp: (player, key) => Release(player, key),     // optional
    extras: extras => extras.Add(3, "喷射背包推进", KeyCode.B, "按住推进。", OnDown, OnUp),   // optional
    priority: 0,
    keysWorkInGui: player => player.Role == RoleTypeId.Scp079);   // optional
// lease.Dispose() in Plugin.Disable
```

- **Leases.** Acquire one lease per enabled consumer on the game thread and dispose it on disable.
  `AbilityKey` is `PrimaryUse`, `SecondaryUse`, `Ability1`..`Ability3`; the modifier is not an
  `AbilityKey`, `onDown` receives whether it is held.
- **Routing.** A press is offered to consumers by descending `priority`, then acquisition order,
  until one returns true; that consumer receives the matching `onUp`, which is also settled on role
  change, death, leave and when that consumer's lease is disposed. A consumer must return false for
  players whose current role it does not own; returning true takes the press from the role's real
  owner. A throwing handler is logged and skipped.
- **Extras.** `AbilityKeyExtras` (`Add`, `AddTwoButtons`, `AddTextArea`, `SettingId`) lets a consumer
  keep its own dedicated controls in the same group at ids it already ships. Locals 0, 1, 2, 4, 5, 6,
  7, 9 and 13 belong to the shared keys. Local 12 is retired. All are rejected, and two consumers
  cannot use the same local.
- **GUI.** `keysWorkInGui` marks players whose role must use the 技能 keys and the modifier while a
  native GUI is open; the SCP-079 camera interface counts as one. Those keys are sent to marked players
  with `preventInteractionOnGui: false` and to everyone else with `true`. While any lease has a
  `keysWorkInGui` predicate, a refresh is requested on each role change, and for every player when such a
  lease is acquired or disposed; the registry skips the send when the player's view is unchanged.
- **Helpers.** `SettingId(AbilityKey)`, `BlockSettingId(int local)`, `SlotIndex(AbilityKey)` (0-based slot,
  -1 for Primary/Secondary), `Slot(int)`, `IsModifierHeld(Player)`, the ids `PrimaryUseId`, `SecondaryUseId`,
  `FirstSlotId` and `ModifierId`, and the constant `SlotCount` (3). Ids include `KeybindRegistry.IdOffset`.
- **Trace.** With `keybinds trace on`, each press logs `ability key <key> (player <id>) handled by '<owner>'`
  or `not handled`.

### Shared ability strip

`ServerKeybinds` combines controls into one line and assigns one extra action to the held item.
Each consumer supplies an `IAbilityStripDisplay` using its existing hint adapter. Only one adapter
draws the line per player. Neither plugin needs a reference to the other.

- Register fixed controls with `AbilityStrip.Register`. Describe role shortcuts and their alternates
  with `Shortcut`, reserve hidden slots with `Reserve`, and use `Use` for existing primary and secondary
  handlers. Fixed providers can be queried for any item holder. Return only their current controls.
  When roles overlap, pass the same `priority` as their `AbilityKeys.Acquire` handlers. The first
  claim on each slot wins both layers, in descending priority and then registration order.
  Worn items, passives and primary/secondary actions remain independent.
- For a conditional handler outside that line, use `extras.ReserveShortcut(key, applies)` in its
  `AbilityKeys.Acquire` lease. The reservation follows the handler's lifetime and adds no setting.
- Use `AbilityStrip.RegisterHeldItem` for a held item's extra ability. Return null when unequipped or
  `HeldAbility(action, hasControl: false)` for passive ranks. The strip tries skill 1, then skill 2,
  then the spare at local 13. The suggested third key drops the gun and the
  suggested modifier selects a keycard on stock clients. Neither is allocated to held actions.
  The server sees setting IDs and button edges, while the client resolves physical keys.
  Fire and aim stay native. A blocked cast or cooldown still consumes the assigned press.
  If the item's assignment changes on press, the strip refreshes and consumes that press before
  priority dispatch. The new owner gets the next press.
- Both registration methods return a lease. Call `Track(player)` on equip or role entry and on state
  changes, `Forget(player)` on unequip, then `Dispose()` on disable. Modifier edges refresh immediately.
  The strip polls tracked players twice per second and clears on death, role change, leave or restart.

## Categories and order

Blocks are sorted by `(category, Order, base id)`, so the menu is identical on every server
regardless of plugin load order. The registry emits **one** `SSGroupHeader` per category that has a
visible block, at the stable id `SssIdBlocks.RegistryHeaders + (int)category`; a category with no
visible block emits no header for that player. `InCategory` rejects a value that is not in
`SssIdBlocks.AllCategories`.

| Order | `SettingsCategory` | For |
| --- | --- | --- |
| 0 | `Gameplay` | ability keybinds and anything that changes what the player can do |
| 10 | `Display` | HUD, nametag and other presentation toggles |
| 20 | `Announcements` | opt-in/opt-out switches for notices, music and guidance |
| 30 | `Tools` | staff/observer/authoring controls, usually with `VisibleTo` |
| 100 | `Other` | the fallback for a block that never called `InCategory` |

`Order(int)` sorts within a category, lower first, default 0. Use a negative value to pin the
settings players reach for most to the top; the shared ability keys pin themselves at `-1000`.
`InCategory` and `Order` are presentational and change no setting id, so re-categorising never
costs a player a saved value.

Registry entries are emitted **before** foreign ones. Plugins that merge into `DefinedSettings`
themselves keep their own relative order and are otherwise untouched.

Category header labels follow `KeybindRegistry.Language`: empty or `cn` renders Chinese, `en`
renders English. It is one global value (`DefinedSettings` is one array), set by a consumer from
its own config; last writer wins, so a server should set it from one plugin only.

## Visibility

`VisibleTo(predicate)` restricts the whole block. A hidden player receives none of its entries, and
any response the client sends for those ids is swallowed server-side. Visibility is checked before
a key press can enter the latch; a press that was accepted still receives its release edge if a
role change hides the block before the key comes up. Visibility is presentation, not
authorisation: callbacks must still check the item, role, cooldown or permission they act on.

## Delivery and reconcile

The native settings pack is a replace, not an add, so the registry suppresses the native join send
(`SendOnJoinFilter`) and sends each player a personalised collection with wire version 4:

- **Join** starts 0.75 s after LabAPI reports the player joined. If the connection or player is still pending, two more attempts follow at 1.5 s intervals.
- **Acknowledgement:** a native status report for version 4, or any registry-owned setting
  response, acknowledges a send; an unacknowledged join or refresh send is repeated up to three
  times. The native status version is the version the player accepted in the menu, not a transport
  receipt, so a player who never opened the tab can legitimately stay at version 0.
- **Reconcile:** every 30 s, each ready player who has not received any registry send yet (all join
  attempts failed) gets a paced repair send. A player who already received one is never re-sent
  periodically, so another plugin's `SendToPlayer` view is left alone. It is skipped while an
  acknowledgement is pending, the settings tab is open, or a key is latched; a latch defers at most one
  further interval, then is released as stale.
- **Rebuild:** every `Enable`, `Disable` or late entry addition re-merges the shared array and
  re-sends to everyone. `KeybindRegistry.RefreshPlayer(player)` re-sends to one player with
  acknowledgement.

Sent two-button defaults, send audits, acknowledgement state and key latches are keyed by UserId, so
a reused session player id never inherits another player's state. Every per-player store is pruned
when the player leaves; latches and pending acknowledgements are cleared on round restart.

## Foreign settings

A setting that another plugin writes into `ServerSpecificSettingsSync.DefinedSettings` without a
block is foreign: any entry the registry did not write itself. `KeybindRegistry.ForeignPolicy`
decides what happens to it:

- `Merge` (default): foreign entries are kept, after the registry's entries and in
  their own order, and are included in every personalised send. When a foreign entry uses an id the
  registry would emit, the foreign entry keeps it: ours is withdrawn from the shared array and every
  send, client responses for that id are no longer routed to our handlers, and the id is logged once
  as an error. The next rebuild restores ours if the foreign entry is gone.
- `Block`: the entry is stripped from the shared array on every rebuild and on the next send of any
  kind, so only registered blocks reach clients. Use it on a server that wants exclusive control of
  the menu.

A server selects the policy in `LabAPI/configs/<port>/ServerKeybinds/config.yml`, which the registry
reads when the first block enables (a missing file means `Merge`):

```yaml
foreign_settings: Block
```

`keybinds foreign block|merge` switches at runtime and saves that file. A consumer that sets
`KeybindRegistry.ForeignPolicy` in code overrides the file.

The registry never re-sends over a collection another plugin sent with `SendToPlayer`: its periodic
repair only reaches ready players who have not received any registry send yet.

`keybinds foreign` prints the policy, the id offset, the foreign entries currently kept, our withdrawn
ids and any blocked ids.

### Id offset

`KeybindRegistry.IdOffset` (default 0) is added to every block base and to the category header ids,
so a consumer can move the whole allocation away from ids other plugins use. Set it before the first
`ClaimBlock`, as a non-negative multiple of 1000 no larger than `MaxIdOffset` (2,000,000,000). After
that only the current value is accepted; changing it needs a server restart. The `SssIdBlocks`
constants stay unshifted; use `block.SettingId(local)` for absolute ids. Changing the offset resets
players' saved values, because the client stores them by id.

## Diagnostics

- `KeybindRegistry.Debug` (static bool, consumer-set like `Language`; last writer wins) gates the
  per-send audit line and the readiness/acknowledgement retry lines. Send reasons are `join`,
  `join-ready-retry`, `join-ack-retry`, `refresh`, `rebuild` and `reconcile`.
- `KeybindRegistry.PressTrace` gates a trace line at every routing decision: swallowed value
  responses, unknown ids, latch outcomes and which block/binding a press was routed to.
- `KeybindRegistry.Registered`, `TryGetSendAudit`, `PressedFor` and `DefaultTwoButtonsFor` expose
  the same state to consumers.
- RA command **`keybinds`** (alias `skb`, requires `ServerConsoleCommands`), self-registered by
  the registry because LabAPI does not scan libraries for commands:
  - `keybinds status <id|name>` — entries the player would receive now, the last send (UTC time,
    count, reason), pending acknowledgement attempt, pressed latches, the client's accepted
    version and whether the settings tab is open.
  - `keybinds resend <id|name>` — re-pushes the personalised collection to that player.
  - `keybinds trace on|off` toggles `PressTrace`; `keybinds foreign [block|merge]` sets or shows the
    foreign-settings policy.

## Console-bind fallback (temporary, 15.0 beta)

**Temporary.** The 15.0 beta client receives the settings pack but has no Server-Specific Settings
tab, so its players cannot assign any keybind. Players can bind keys through the
native client console instead. Remove `src/ConsoleBind`, its two hooks in `KeybindRegistry`, the
`console_bind_fallback` key and this section when the client ships the tab.

- **Primary / Secondary Use without setup.** With the fallback enabled and no settings tab,
  click an ability coin for primary or sneak and click for secondary. Its owning plugin
  identifies the serial, cancels the native flip and calls `KeybindRegistry.TryTapAbilityCoin`.
  The library does not listen for ordinary coin flips. With occupied or
  empty hands, enter sneak twice for primary or sprint twice for secondary within 0.4 seconds.
  Hold the second stance to hold the action and leave it to release. These gestures also apply
  during normal movement. Console commands remain available for roles without those stances.
- **`.binds`** lists the keybinds the player would see in the tab right now (active, visible blocks, in
  menu order) under their block headers. Each entry is two lines: its label, then the exact native
  line using its suggested key, for example `技能 1：` followed by `cmdbind Z .kb 1`. The command
  stands alone on its line because `cmdbind` stores everything after the key as the command, so the
  line can be typed or pasted as shown, one line at a time. The client's `cmdbind` accepts only a letter,
  a digit or F1-F12, so an entry whose default is any other key (主要使用 `Mouse0`, 次要使用 `Mouse1`,
  技能修饰键 `LeftControl`), whose default is one of the client's item hotkeys (X, G, 1), or the second
  of two entries with one default, gets a free letter (J, K, L, H, U, Y). Native defaults remain unchanged. Consumers use
  `KeybindRegistry.TryGetConsoleCommand(player, settingId, out command)` for visible command text
  and `KeybindRegistry.UsesConsoleControls(player)` for console-specific instructions.
  `KeybindRegistry.IsUseGesture` is true while a press made by a double sneak or sprint is dispatched.
  `KeyCode.None` suggestions print `<按键>`.
- **`.kb <name> [tap|toggle]`** is one key press. Names: `p`, `s`, `1`-`3` and `m` for the shared
  ability keys (主要使用, 次要使用, 技能 1-3, 技能修饰键), the absolute setting id for every other key.
  The press goes through the registry's normal latch and dispatch, so consumers receive it exactly like
  a settings-tab press. It is not a delivery acknowledgement. A press is refused while spectating
  unless the keybind allows spectator triggers, as the client does.
- **Hold handling.** The native console binding fires once on key down and never reports the release,
  so holding cannot be reproduced. A key whose label contains 按住 or "hold", or whose hint starts with
  按住 (技能修饰键, tank driving, Serpent's Hand proximity voice), toggles: the first `.kb` presses, the
  next one releases, and a toggled press is released after 30 s at the latest. Every other key taps:
  press, then release 0.15 s later. `tap`/`toggle` overrides the choice. The registry's own releases
  (role change, death, rebuild) still apply.
- **Reminder.** A player whose client has not reported a settings version (0) and who has at least
  one visible keybind gets one console line and a bottom-region HsmAdapter notice pointing at
  `.binds`; the server log records it. It is sent 20 s after joining and again after every round
  start (checked after 12 s of play and, for living players, 16 s in their current role), at most
  once per round. The player's first accepted `.kb` ends it until the server restarts. The notice
  needs HsmAdapter at build time (`-p:HsmAdapterProject=`; without it only the console line is sent)
  and at runtime.
- **Switch.** `console_bind_fallback: false` in `LabAPI/configs/<port>/ServerKeybinds/config.yml`
  turns it off (default on). `keybinds foreign` keeps the key when it rewrites that file.

The native console has its own limit: a bound key fires while typing in the console or chat.

## Shared plugin music

Players use **Announcements → Plugin music** to control music from ReinforcementsSystem,
ScriptedWarhead (Omega) and Global Music Player together: a two-button **On / Muted** toggle at
id **24001** (`PluginMusicPreferences.SettingId`) and a **Plugin music volume** slider (0-100 %) at
id **24002** (`PluginMusicPreferences.VolumeSettingId`). Both change delivery during playback
without restarting tracks or changing cinematic/countdown timing. Reinforcement spatial effects and
native game audio are unaffected. Omega's custom MP3 is one mixed track, so muting it also mutes
the speech embedded in that file; its subtitles and native fallback announcement remain.

ServerKeybinds owns the preference; GMP is only a consumer and is not required by the others. The
setting exists while at least one consumer holds a lease, and disabling one consumer never removes
it from the others. Each consumer acquires on enable and disposes **after stopping its audio**:

```csharp
IDisposable musicPreferences = PluginMusicPreferences.Acquire();
// Set ControllerId first; the recipient predicate belongs to that controller's transmitter.
speaker.ValidPlayers = player => ExistingAudience(player) && PluginMusicPreferences.CanReceiveMusic(player);
// On shutdown: stop/destroy your speakers, then musicPreferences.Dispose().
```

**Mute.** Compose `CanReceiveMusic` with the existing audience predicate; never replace audience
restrictions. Opt-outs are mirrored by UserId to
`LabAPI/configs/<port>/ServerKeybinds/plugin_music_muted.txt` and read into memory before settings
arrive; no file reads occur on the audio path. `SetMuted` persists a console choice, but a native
client-owned toggle cannot be repositioned from the server: the menu may still show its previous
choice, a duplicate menu response does not undo the console change, and a changed menu choice or
the client's saved choice on reconnect wins. GMP's `gmpmute`/`gmpunmute` aliases set this same
preference; use the menu for a lasting client preference and `gmpmute status` for the effective
state.

**Volume.** A speaker's network volume is one value every listener shares, so a consumer applies
the preference server-side: scale each PCM frame by `VolumeOf(player)` before Opus encoding, group
listeners with the same percent so each distinct value costs one encode, and send each group its
own `AudioMessage` on the same controller id (Global Music Player's `PerListenerTransmitter` is the
reference). `VolumePercentOf` / `VolumeOf` are safe on audio threads; `SetVolumePercent` persists
a console choice and `VolumePercentChanged` fires on the game thread. Values are mirrored by
UserId to `LabAPI/configs/<port>/ServerKeybinds/plugin_music_volume.txt` (`userId<TAB>percent`;
100 is absent). A consumer that keeps the stock single-stream transmitter plays at full volume for
everyone; the mute still applies through `CanReceiveMusic`.

Use this predicate for music only; it is not an interceptor for unrelated audio, and a new plugin
must integrate it explicitly. Labels follow `KeybindRegistry.Language`.

Native evidence: `../.references/LabAPI/LabApi/Features/Wrappers/AdminToys/SpeakerToy.cs`
(`ValidPlayers`), `../.references/LabAPI/LabApi/Features/Audio/AudioTransmitter.cs` (`Transmit`,
packet recipient filtering) and
`../.references/Decompiled/DedicatedServer/Assembly-CSharp/UserSettings/ServerSpecific/SSTwoButtonsSetting.cs`
(`SendValueUpdate` and `DeserializeUpdate` restrict value updates to server-only settings).

## 中文

新协作者请先阅读 [中文协作者入门](docs/入门.md) 与
[完整教学示例](https://github.com/sl-plugins-cement/scpsl-plugin-examples/tree/onboarding-foundations-zh)。

`ServerKeybinds.dll` 是元仓库插件使用的 SCP:SL“服务器专属设置”进程级唯一管理器，是共享依赖库而非独立玩法插件。它统一负责对 `ServerSpecificSettingsSync.DefinedSettings` 的加法合并、个性化加入发送、菜单顺序、按玩家可见性、按键按下/释放边沿、可靠投递与 ID 冲突检测。使用插件不得再创建并行的合并路径或自行调用 `SendToPlayer`。`CustomItems.dll` 硬依赖本库。

**契约。** 公开接口只增不改：成员永不删除或改签名，任何早期构建的使用者都能在当前构建上运行。`KeybindRegistry.ApiVersion` 仅用于启动日志诊断，任何代码不得据此分支，也不要在文档中写“需要 API N”。所有服务器都运行最新构建；程序集未强命名，CLR 只按简单名绑定。使用者通过上文英文部分给出的 `ProjectReference` 约定从源码构建本库；带 `-p:DeployToLocalServer=true` 的使用者构建会一并刷新本地 LabAPI 安装中所有已部署的 `ServerKeybinds.dll`。

**安装。** 每台服务器只安装一份，放在该端口 `LabAPI/LabApi-<port>.yml` 加载器实际读取的目录中；SR1 生产服只加载端口目录，因此放 `LabAPI/plugins/7777`，`plugins/global` 与 `dependencies/global` 均不会被读取。放在未读取目录中的副本会被静默忽略，已读取目录中的旧副本会生效。首次 `Enable()` 输出 `[ServerKeybinds] ServerKeybinds <version> (API 6) loaded from <path> sha256 <hash>`；若进程中还加载了第二个 ServerKeybinds 程序集，会额外输出一条错误日志并给出其路径，此时必须删除陈旧或分叉的副本。

**ID 分配。** 每个使用者占用一个 1000 宽的固定区块，本地 ID 0 为标题，1–999 为条目。`SssIdBlocks` 是登记表，运行时才是强制：`ClaimBlock` 拒绝非 1000 对齐或等于 `RegistryHeaders` 的基址，`Enable()` 在两个区块基址相同时抛出异常。插件可以先带着新的对齐基址发布，并在同一次修改中补上表格行。当前登记见上文表格（1060000 Scp106 … 1200000 SpatialSurveyMarkers，23000 注册表标题，24000 插件音乐，25000–30000 与 530000 为配置类及已接入的第三方插件，1130000–1132000 为机器人服；1090000 为共享能力按键，9100000 与 1180000 已停用，永不复用）。

**外部设置。** 默认 `Merge`：保留其他插件写入 `DefinedSettings` 的设置并随每次发送下发；外部设置与本库 ID 冲突时外部设置优先，本库条目撤回并记录一次错误。需要独占菜单的服务器在 `LabAPI/configs/<port>/ServerKeybinds/config.yml` 写入 `foreign_settings: Block`，或用 `keybinds foreign block`（会保存该文件）。定期修复只发给尚未收到过本库发送的玩家，不会覆盖其他插件的 `SendToPlayer`。`KeybindRegistry.IdOffset` 可整体平移本库所有 ID（须在首次 `ClaimBlock` 前设置）。

**条目类型。** `Header`（分组标题，作为分类标题下的子标题显示）；`AddTextArea`（只读说明，显示在标题下、按键上，客户端不回传）；`Add`（按键：上升沿/下降沿回调；默认键只是 `SuggestedKey` 建议，玩家必须自行采纳，请用说明文本告知；按 UserId 锁存，角色变化、重建与回合重启会先派发释放再清除锁存）；`AddDropdown`（回传经校验的索引）；`AddTwoButtons`（原生开关，选中 B 时回调 `true`；另有按玩家决定初始位置的重载，客户端在获取时也会回报值，请与 `DefaultTwoButtonsFor` 返回的已发送默认值比较；PlayerPrefs 键包含类型码，把下拉改为双按钮会重置玩家已保存的选择）；`AddSlider`（回传裁剪后的值）；`AddButton`（每次点击或完成长按触发一次，无存储值，获取时不触发）；`AddPlaintext`（文本框，获取时同样回报已保存文本或空串）；`AddNative`（兜底：工厂函数收到绝对 ID 与个性化发送的接收者，必须用该 ID 构造条目，回调收到原始响应，注册表只做可见性过滤，不做锁存）。

**分类与顺序。** 区块按（分类、`Order`、基址）排序；每个分类只生成一个 `SSGroupHeader`，ID 为 `RegistryHeaders + (int)category`，对某玩家全部不可见的分类不发送标题。分类：`Gameplay`(0)、`Display`(10)、`Announcements`(20)、`Tools`(30)、`Other`(100，未调用 `InCategory` 的默认归属)。`Order` 负值可置顶（共享能力按键为 `-1000`）。分类与顺序仅影响展示，不改变任何 ID。注册表条目排在外部条目之前，外部条目保持其相对顺序。分类标题语言由 `KeybindRegistry.Language` 决定（空或 `cn` 为中文，`en` 为英文），全局唯一，后写者生效。

**可见性。** `VisibleTo` 限制整个区块：不可见玩家收不到条目，其回传被丢弃；按键进入锁存前先检查可见性；已接受的按下即使随后因角色变化不可见仍会收到释放。可见性只是展示，回调仍须检查物品、角色、冷却与权限。

**投递与对账。** 原生设置包是整体替换，因此注册表抑制原生加入发送，改为以 wire version 4 发送个性化集合：加入后 0.75 秒发送，就绪最多重试三次；version 4 状态报告或任意注册表设置回传视为确认，未确认最多重发三次（状态版本是玩家在菜单中接受的版本，从未打开设置页的玩家保持 0 属正常）；每 30 秒对 30 秒内无发送的玩家做节流修复发送，待确认、设置页打开或按键锁存时跳过，锁存最多再延后一个周期后按陈旧释放。`Enable`/`Disable`/后续添加条目会重建并向所有人重发；`RefreshPlayer` 向单个玩家重发。所有按玩家状态以 UserId 为键，离开时清理，回合重启时清空锁存与待确认。

**诊断。** `KeybindRegistry.Debug` 控制发送与重试日志（原因：`join`、`join-ready-retry`、`join-ack-retry`、`refresh`、`rebuild`、`reconcile`）；`PressTrace` 控制按键路由跟踪。RA 命令 **`keybinds`**（别名 `skb`，需 `ServerConsoleCommands`）：`status <ID|名称>`、`resend <ID|名称>`、`trace on|off`。

**共享插件音乐。** 玩家在 **公告与提示 → 插件音乐** 中统一控制增援系统、Omega 核弹与全服音乐播放器的音乐：**开启 / 静音** 开关（ID 24001）与 **插件音乐音量** 滑块（0–100%，ID 24002）。切换即时生效，不重启曲目，不影响演出、字幕与倒计时；增援空间音效与原生音频不受影响；Omega 的 MP3 为混合音轨，静音会同时屏蔽其中语音，独立字幕与原生备用广播保留。本库拥有该偏好，GMP 只是使用者。使用者启用时 `PluginMusicPreferences.Acquire()`，将 `CanReceiveMusic` 与原有听众条件取交集，停用时先停止销毁音频再释放租约。音量需在服务端应用：Opus 编码前按 `VolumeOf(player)` 缩放音频帧，按相同百分比分组各编码一次并在同一控制器 ID 上分别发送（参考 GMP 的 `PerListenerTransmitter`）；仍用原生单流发送器的使用者全音量播放，静音仍通过 `CanReceiveMusic` 生效。`VolumePercentOf`/`VolumeOf` 可在音频线程调用；`SetMuted`/`SetVolumePercent` 保存控制台选择，`VolumePercentChanged` 在游戏线程触发。偏好按 UserId 镜像到 `LabAPI/configs/<port>/ServerKeybinds/plugin_music_muted.txt` 与 `plugin_music_volume.txt`（100 不保存），音频路径不读文件。原生客户端拥有的开关无法由服务器改变位置：菜单可能仍显示旧选择，重复回传不会撤销控制台修改，而新的菜单选择或重连时客户端保存的选择优先。GMP 的 `gmpmute`/`gmpunmute` 设置同一偏好，`gmpmute status` 查看实际状态。该谓词仅用于音乐，新插件必须主动接入。
