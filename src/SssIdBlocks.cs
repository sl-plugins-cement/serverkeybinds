namespace ServerKeybinds;

/// <summary>
/// The single source of truth for Server-Specific-Settings id allocation across the whole server.
/// Every plugin owns one fixed, 1000-wide block: id = <c>base + local</c>, where local 0 is the
/// group header and 1..999 are settings. Because <see cref="UserSettings.ServerSpecific.ServerSpecificSettingsSync.DefinedSettings"/>
/// is a single static array shared by EVERY plugin, blocks must never overlap; <see cref="KeybindRegistry.ClaimBlock"/>
/// enforces that at load time. Add a new plugin here rather than picking a bare id inline.
/// </summary>
/// <summary>
/// The logical section a block renders under in the player's Server-Specific-Settings menu.
///
/// <see cref="KeybindRegistry"/> emits ONE <see cref="UserSettings.ServerSpecific.SSGroupHeader"/> per
/// category, in the numeric order below, and demotes each block's own header to a reduced-padding
/// sub-header underneath it.
///
/// The numbers ARE the display order, so leave gaps when inserting. <see cref="Other"/> is deliberately last
/// and is what an un-migrated block falls into, so forgetting <c>InCategory</c> costs placement, not
/// visibility.
/// </summary>
public enum SettingsCategory
{
    /// <summary>The shared ability keys, always first. Only <see cref="ServerKeybinds.AbilityKeys"/> uses it.</summary>
    Abilities = -10,

    /// <summary>Other keybinds and anything that changes what the player can DO.</summary>
    Gameplay = 0,

    /// <summary>Voice and vote keys.</summary>
    Communication = 5,

    /// <summary>HUD, nametag and other presentation toggles.</summary>
    Display = 10,

    /// <summary>Music volume and music choices.</summary>
    Sound = 15,

    /// <summary>Opt-in/opt-out switches for notices and guidance the server pushes at the player.</summary>
    Announcements = 20,

    /// <summary>Staff, observer and authoring controls. Usually paired with a <c>VisibleTo</c> filter.</summary>
    Tools = 30,

    /// <summary>Uncategorised. Renders last; the fallback for a block that never called <c>InCategory</c>.</summary>
    Other = 100,
}

/// <summary>
/// The reservation table for 1000-wide setting id blocks.
///
/// This table is the canonical record, not the enforcement: <see cref="KeybindRegistry.EnableBlock"/> throws
/// when two blocks share a base, whatever constants they used. A plugin may therefore ship with a new
/// aligned base before this table catches up; add the row here in the same change so the next plugin can
/// see it is taken. Adding a row is a bookkeeping edit, not a contract change.
/// </summary>
public static class SssIdBlocks
{
    /// <summary>Width of every plugin's reserved id block. Bases must be a multiple of this.</summary>
    public const int BlockWidth = 1000;

    // --- Custom-item / ability plugins (7-digit convention already in use) ---

    /// <summary>"SCP Enhacements" / scp-106 wiki abilities (was 1060100-1060106).</summary>
    public const int Scp106 = 1060000;

    /// <summary>
    /// The shared ability keys (<see cref="ServerKeybinds.AbilityKeys"/>): Primary/Secondary Use, Ability 1-3 and
    /// the modifier, plus consumers' dedicated extras. It keeps the ids reinforcements-system shipped here, so
    /// players' saved keys survive.
    /// </summary>
    public const int AbilityKeys = 1090000;

    /// <summary>reinforcements-system Medic field-heal (was 1090200/01). A separate block so the SRA and Medic services stay independent.</summary>
    public const int ReinforcementsMedic = 1091000;

    /// <summary>reinforcements-system Serpent's Hand abilities (Mouse0/Mouse1). Its own block so Serpent abilities work even when SRA/Medic are disabled (a 1000-aligned base can be Enable()d by only one KeybindBlock).</summary>
    public const int SerpentsHand = 1092000;

    /// <summary>goc-nuke: reserved for future ability keybinds (none today).</summary>
    public const int GocNuke = 1100000;

    /// <summary>SpinBot observer-only spin toggle and tuning controls.</summary>
    public const int SpinBot = 1110000;

    /// <summary>InvincibleWarMark active ability keybind.</summary>
    public const int InvincibleWarMark = 1120000;

    /// <summary>SCPSLBot personalized warmup gameplay controls (deployed on the bot lane).</summary>
    public const int ScpslBotWarmup = 1130000;

    /// <summary>StatsBots display preferences and personalized title selection (deployed on the bot lane).</summary>
    public const int StatsBots = 1131000;

    /// <summary>SCPSLBot permission-gated diagnostics, navigation authoring, and force-role tools (deployed on the bot lane).</summary>
    public const int ScpslBotTools = 1132000;

    /// <summary>SCP-966 and night vision equipment controls.</summary>
    public const int Scp966 = 1140000;

    /// <summary>Ganzir aircraft, jetpack and naval insertion controls.</summary>
    public const int Scp5kGanzir = 1150000;

    /// <summary>
    /// Teaching examples in scpsl-plugin-examples. A product copied from an example must claim its own
    /// block; this one is never deployed beside a real plugin.
    /// </summary>
    public const int CementExamples = 1160000;

    /// <summary>
    /// AircraftCarrier surface-only grenade barrage and precision-drone controls. Moved here off 1130000,
    /// which the bot warmup block (<see cref="ScpslBotWarmup"/>) already occupied on the deployed bot lane.
    /// </summary>
    public const int AircraftCarrier = 1170000;

    /// <summary>Retired: SCP999 uses <see cref="AbilityKeys"/>. Stays reserved so a reused id cannot inherit saved keys.</summary>
    public const int Scp999 = 1180000;

    /// <summary>SpatialSurveyMarkers survey-mode controls.</summary>
    public const int SpatialSurveyMarkers = 1200000;

    /// <summary>SCP proximity voice hold modifier, separate from concurrent role abilities.</summary>
    public const int ScpProximityVoice = 1210000;

    /// <summary>KillEffects sponsor effect picker.</summary>
    public const int KillEffects = 1220000;

    /// <summary>EmoteSystem emote wheel key, standing face and wheel slot pickers.</summary>
    public const int EmoteSystem = 1230000;

    /// <summary>Global Music Player admin tower panel (Tools → 管理塔派对).</summary>
    public const int GlobalMusicTower = 1240000;

    /// <summary>Global Music Player walkman keys (Tools → 随身听), shown to players who have held one.</summary>
    public const int GlobalMusicWalkman = 1241000;

    /// <summary>FpcPerf per-player switches for its client relief limits (gunshot sounds, bullet impacts).</summary>
    public const int FpcPerf = 1250000;

    /// <summary>StaffSuite vote keys: yes / option 1 and no / option 2.</summary>
    public const int StaffSuiteVotes = 1280000;

    // --- The registry's own reserved block ---

    /// <summary>
    /// Reserved for <see cref="KeybindRegistry"/> itself: the per-<see cref="SettingsCategory"/> group
    /// headers it synthesises live at <c>RegistryHeaders + (int)category</c>. They need real, stable ids
    /// inside the allocation scheme — an id-less <c>SSGroupHeader</c> derives its id from a hash of its
    /// label, which would drift with the label and could land on a plugin's id.
    /// </summary>
    public const int RegistryHeaders = 23000;

    // --- Config-driven toggle plugins (documented here so new blocks never land on them) ---

    /// <summary>Shared plugin music volume (24003). 24001 (mute) and 24002 (volume) are retired.</summary>
    public const int GlobalMusic = 24000;

    /// <summary>MvpSystem music toggle (local 1; was the bare id 300 before it registered here).</summary>
    public const int MvpSystem = 25000;

    /// <summary>EffectDisplay time-effect toggle (currently 2030/2031; re-home here when migrated).</summary>
    public const int EffectDisplay = 26000;

    /// <summary>
    /// The new-player guide's single opt-out toggle, DEFINED by SB_WelcomeMessage and READ by
    /// reinforcements-system through <c>ServerSpecificSettingsSync.TryGetSettingOfUser</c>. One id so the
    /// player sees one switch covering every surface of the guide, not one per plugin.
    /// </summary>
    public const int NewPlayerGuide = 27000;

    /// <summary>ProjectMER tool-gun schematic selector; visible only to tool-gun holders.</summary>
    public const int ProjectMer = 28000;

    /// <summary>AdditionalNameTags: prefix toggle, custom name text and mode.</summary>
    public const int AdditionalNameTags = 29000;

    /// <summary>PlayerBadge badge picker (local 1; was 530270 inside the CustomizableUIMeow span).</summary>
    public const int PlayerBadge = 30000;

    /// <summary>SecretLabNAudio.Demo sample plugin: its grab-slider keybind at local 1.</summary>
    public const int SecretLabNAudioDemo = 31000;

    /// <summary>
    /// CustomizableUIMeow HUD toggles. The plugin keeps its historical ids (530210 header, toggles above it)
    /// as locals 210+ inside this block, so players' saved HUD choices survive the move to the registry.
    /// </summary>
    public const int CustomizableUi = 530000;

    /// <summary>Retired: ScpTiers uses <see cref="AbilityKeys"/>. Stays reserved so a reused id cannot inherit saved keys.</summary>
    public const int ScpTiers = 9100000;

    // --- Compatibility aliases (the public surface is additive-only; do not use in new code) ---

    /// <summary>Former name of <see cref="AbilityKeys"/>, from when reinforcements-system claimed the block.</summary>
    [System.Obsolete("Use SssIdBlocks.AbilityKeys or the ServerKeybinds.AbilityKeys service.")]
    public const int Reinforcements = AbilityKeys;

    /// <summary>Every declared category, in display order. Used to strip stale synthesised headers.</summary>
    public static readonly SettingsCategory[] AllCategories =
    {
        SettingsCategory.Abilities,
        SettingsCategory.Gameplay,
        SettingsCategory.Communication,
        SettingsCategory.Display,
        SettingsCategory.Sound,
        SettingsCategory.Announcements,
        SettingsCategory.Tools,
        SettingsCategory.Other,
    };

    /// <summary>
    /// The stable SSS id of the synthesised group header for <paramref name="category"/>, including
    /// <see cref="KeybindRegistry.IdOffset"/>. The constants in this table are unshifted bases.
    /// </summary>
    public static int CategoryHeaderId(SettingsCategory category) => KeybindRegistry.IdOffset + RegistryHeaders +
        // A category shown before Gameplay (0) takes its id from the end of the same reserved block.
        ((int)category < 0 ? BlockWidth + (int)category : (int)category);

    /// <summary>True if <paramref name="settingId"/> falls inside the 1000-wide block at <paramref name="baseId"/>.</summary>
    public static bool Contains(int baseId, int settingId) =>
        settingId >= baseId && settingId < baseId + BlockWidth;

    /// <summary>The 1000-aligned block base that would own <paramref name="settingId"/>.</summary>
    public static int BaseOf(int settingId) => settingId - Mod(settingId, BlockWidth);

    private static int Mod(int value, int modulus)
    {
        int r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
