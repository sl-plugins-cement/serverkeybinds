using System;
using System.Collections.Generic;
using System.Text;
using CommandSystem;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using LabApi.Loader;
using MEC;
using RemoteAdmin;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace ServerKeybinds;

/// <summary>
/// TEMPORARY (15.0 beta): a console route to the registry's keybinds. The 15.0 beta client receives the
/// settings pack but has no Server-Specific Settings tab, so its players can never assign a keybind. Players
/// bind a key with the native console instead (<c>cmdbind &lt;key&gt; .kb &lt;name&gt;</c>), and each press
/// arrives here as one <c>.kb</c> command that is fed through the registry's normal latch and dispatch.
/// Remove this folder, its two hooks in <see cref="KeybindRegistry"/>, the config key and the README section
/// once the 15.0 client ships the tab.
///
/// The native console binding fires once on key DOWN and never reports the release, so a hold cannot be
/// reproduced. Each <c>.kb</c> is therefore either a tap (press now, release <see cref="TapReleaseSeconds"/>
/// later) or, for hold-type keys, a toggle (press now, release on the next <c>.kb</c> for that key or after
/// <see cref="ToggleLimitSeconds"/>). The registry's own releases (role change, death, rebuild) still apply.
/// </summary>
internal static class ConsoleBindFallback
{
    internal const float TapReleaseSeconds = 0.15f;
    internal const float ToggleLimitSeconds = 30f;
    private const float HintDelaySeconds = 20f;
    private const float LobbyRetrySeconds = 5f;
    private const double RoundSettleSeconds = 12d;
    private const float RoleIntroSeconds = 16f;

    // Per (UserId, setting id): the token of the press whose scheduled release is still owed.
    private static readonly Dictionary<(string UserId, int SettingId), int> PendingRelease = new();
    // Players who sent a valid .kb this server session. They have found the console route, so the
    // reminder stops for them; everyone else is reminded once every round.
    private static readonly HashSet<string> BoundUsers = new(StringComparer.Ordinal);
    private static readonly HashSet<string> RemindedThisRound = new(StringComparer.Ordinal);
    // At most one deferred reminder check per player, however many joins and round starts queue one.
    private static readonly HashSet<string> PendingChecks = new(StringComparer.Ordinal);
    private static bool _enabled;
    private static bool _commandsRegistered;
    private static int _token;
    private static int _generation;

    internal static bool Enabled => _enabled;
    internal static bool Available => _enabled && _commandsRegistered;

    internal static void Start()
    {
        _enabled = RegistrySettings.LoadConsoleBindFallback();
        if (!_enabled)
        {
            Logger.Info("[ServerKeybinds] Console-bind fallback is off (console_bind_fallback: false).");
            return;
        }

        _generation++;
        NativeUseFallback.Start();
        PlayerEvents.Joined += OnJoined;
        ServerEvents.RoundStarted += OnRoundStarted;
        if (!_commandsRegistered)
        {
            // Registered once for the process, like the RA command; the commands answer "off" when disabled.
            bool kb = QueryProcessor.DotCommandHandler.TryGetCommand("kb", out var existingKb)
                ? existingKb is KbCommand
                : CommandLoader.TryRegisterCommand(new KbCommand(), QueryProcessor.DotCommandHandler, "ServerKeybinds");
            bool binds = QueryProcessor.DotCommandHandler.TryGetCommand("binds", out var existingBinds)
                ? existingBinds is BindsCommand
                : CommandLoader.TryRegisterCommand(new BindsCommand(), QueryProcessor.DotCommandHandler, "ServerKeybinds");
            _commandsRegistered = kb && binds;
            if (!_commandsRegistered)
            {
                Logger.Warn("[ServerKeybinds] Player console commands '.kb'/'.binds' could not be registered (name already taken?).");
            }
        }

        Logger.Info("[ServerKeybinds] Console-bind fallback is on: player console commands '.kb' and '.binds' (temporary, 15.0 beta).");
    }

    internal static void Stop()
    {
        if (!_enabled)
        {
            return;
        }

        _enabled = false;
        _generation++;
        NativeUseFallback.Stop();
        PlayerEvents.Joined -= OnJoined;
        ServerEvents.RoundStarted -= OnRoundStarted;
        PendingRelease.Clear();
        BoundUsers.Clear();
        RemindedThisRound.Clear();
        PendingChecks.Clear();
        ConsoleBindHint.Dispose();
    }

    /// <summary>
    /// A hold-type key wants a toggle. Registered keys say so in their own label or hint ("（按住）",
    /// "按住操作，松开停止", "(Hold)"); a hint that only mentions holding ANOTHER key does not start with it.
    /// </summary>
    internal static bool IsHoldKey(KeybindBlock.Binding binding) =>
        binding.Label.Contains("按住") ||
        binding.Label.IndexOf("hold", StringComparison.OrdinalIgnoreCase) >= 0 ||
        binding.Hint.StartsWith("按住", StringComparison.Ordinal);

    /// <summary>The name <c>.kb</c> accepts: a short one for the shared ability keys, else the setting id.</summary>
    internal static string ShortName(int settingId)
    {
        if (settingId == AbilityKeys.PrimaryUseId) return "p";
        if (settingId == AbilityKeys.SecondaryUseId) return "s";
        if (settingId == AbilityKeys.ModifierId) return "m";
        int slot = settingId - AbilityKeys.FirstSlotId;
        if (slot >= 0 && slot < AbilityKeys.SlotCount) return (slot + 1).ToString();
        return settingId.ToString();
    }

    internal static bool TryResolve(Player player, string name, out KeybindRegistry.ConsoleKeybind keybind)
    {
        // Console presses can arrive on every mouse click. Only the help listing needs to sort all blocks.
        int id;
        if (string.Equals(name, "p", StringComparison.OrdinalIgnoreCase)) id = AbilityKeys.PrimaryUseId;
        else if (string.Equals(name, "s", StringComparison.OrdinalIgnoreCase)) id = AbilityKeys.SecondaryUseId;
        else if (string.Equals(name, "m", StringComparison.OrdinalIgnoreCase)) id = AbilityKeys.ModifierId;
        else if (!int.TryParse(name, out id))
        {
            keybind = default;
            return false;
        }
        else if (id >= 1 && id <= AbilityKeys.SlotCount) id = AbilityKeys.FirstSlotId + id - 1;

        return KeybindRegistry.TryConsoleKeybind(player, id, out keybind);
    }

    /// <summary>One console press. Returns the short readout for the player's console.</summary>
    internal static bool Press(Player player, KeybindRegistry.ConsoleKeybind keybind, bool toggle, out string response)
    {
        KeybindBlock.Binding binding = keybind.Binding;
        if (!player.IsAlive && !binding.AllowSpectatorTrigger)
        {
            // The settings-tab key is ignored while spectating too.
            response = $"{binding.Label}：观战时不可用。";
            return false;
        }

        var key = (player.UserId, keybind.SettingId);
        NativeUseFallback.TakeOver(player, keybind.SettingId);
        bool latched = KeybindRegistry.IsLatched(player, keybind.SettingId);
        if (toggle && latched)
        {
            PendingRelease.Remove(key);
            KeybindRegistry.InjectKeyEdge(player, keybind.SettingId, isPressed: false);
            response = $"{binding.Label}：松开";
            return true;
        }

        if (latched)
        {
            // A tap while still held from the previous tap: finish that press first so this one is a new edge.
            PendingRelease.Remove(key);
            KeybindRegistry.InjectKeyEdge(player, keybind.SettingId, isPressed: false);
        }

        if (!KeybindRegistry.InjectKeyEdge(player, keybind.SettingId, isPressed: true))
        {
            response = $"{binding.Label}：当前不可用。";
            return false;
        }

        int token = ++_token;
        PendingRelease[key] = token;
        int generation = _generation;
        Timing.CallDelayed(toggle ? ToggleLimitSeconds : TapReleaseSeconds,
            () => ReleaseIfOwed(key, token, generation));
        response = toggle ? $"{binding.Label}：按住（再按一次松开）" : binding.Label;
        return true;
    }

    // A forced release may have cleared the latch while its console timer is still pending.
    internal static void CancelPendingRelease(Player player, int id) => PendingRelease.Remove((player.UserId, id));

    private static void ReleaseIfOwed((string UserId, int SettingId) key, int token, int generation)
    {
        if (generation != _generation || !PendingRelease.TryGetValue(key, out int owed) || owed != token)
        {
            return;
        }

        PendingRelease.Remove(key);
        Player? player = Player.Get(key.UserId);
        // No latch means the registry already released it (role change, death, rebuild): nothing is owed.
        if (player != null && KeybindRegistry.IsLatched(player, key.SettingId))
        {
            KeybindRegistry.InjectKeyEdge(player, key.SettingId, isPressed: false);
        }
    }

    /// <summary>The <c>.binds</c> listing: every key visible to the player now, with its native bind line.</summary>
    internal static string Listing(Player player)
    {
        List<KeybindRegistry.ConsoleKeybind> keybinds = KeybindRegistry.ConsoleKeybindsFor(player);
        if (keybinds.Count == 0)
        {
            return "你当前没有可绑定的按键。";
        }

        var text = new StringBuilder();
        text.AppendLine("技能硬币无需绑定：左键或 .kb p 主要使用，按住潜行（默认 C）点左键或 .kb s 次要使用。也可双击潜行 / 冲刺，第二下按住可持续使用。");
        text.AppendLine("你的客户端没有「服务器专属设置」页时，用控制台绑定按键：");
        text.AppendLine("把下面每条 cmdbind 命令原样输入或粘贴，一次一条，之后按该键即可。");
        text.AppendLine("按键可以换成任意字母、数字或 F1-F12（鼠标键、Ctrl、Shift 等绑不上；X、G、1 会同时切换手中物品）。绑定会一直保存在本机。");
        // A cmdbind replaces any earlier command on the same key. Reserve all visible defaults first.
        var defaults = new HashSet<KeyCode>();
        foreach (var entry in keybinds) defaults.Add(entry.Binding.DefaultKey);
        var suggested = new HashSet<KeyCode>();
        string? group = null;
        foreach (KeybindRegistry.ConsoleKeybind keybind in keybinds)
        {
            string blockName = BlockName(keybind.Block);
            if (blockName != group)
            {
                group = blockName;
                text.AppendLine();
                text.AppendLine($"【{blockName}】");
            }

            KeyCode key = keybind.Binding.DefaultKey;
            if (key != KeyCode.None && (!ConsoleBindable(key) || ClientItemHotkeys.Contains(key) || !suggested.Add(key)))
            {
                key = KeyCode.None;
                foreach (KeyCode spare in SpareKeys)
                {
                    if (defaults.Contains(spare) || !suggested.Add(spare)) continue;
                    key = spare;
                    break;
                }
            }
            string keyName = key == KeyCode.None ? "<按键>" : ConsoleKeyName(key);
            string mode = IsHoldKey(keybind.Binding) ? "（按一次按住，再按一次松开）" : string.Empty;
            // The command stands alone on its line. cmdbind stores everything after the key, so a
            // label on the same line would become part of the bound command and break it.
            text.AppendLine($"{keybind.Binding.Label}{mode}：");
            text.AppendLine($"cmdbind {keyName} .kb {ShortName(keybind.SettingId)}");
        }

        text.AppendLine();
        text.Append("也可以直接输入 .kb <名称> 按一次；.kb <名称> toggle 按住/松开切换，.kb <名称> tap 点按。");
        return text.ToString();
    }

    // Letters with no native default (N is the player list, O and P are system keys).
    private static readonly KeyCode[] SpareKeys = { KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.H, KeyCode.U, KeyCode.Y };

    // Item hotkeys the 15.0 client claims by default: X draws the best medical item, G a grenade and 1 the
    // primary firearm. A cmdbind on one still runs, but every press also switches the held item.
    private static readonly HashSet<KeyCode> ClientItemHotkeys = new() { KeyCode.X, KeyCode.G, KeyCode.Alpha1 };

    // The 15.0 public-beta client's cmdbind accepts only a letter, a digit or F1-F12 and answers anything
    // else, including every mouse button and modifier, with "Invalid key code".
    private static bool ConsoleBindable(KeyCode key) =>
        key is >= KeyCode.A and <= KeyCode.Z or >= KeyCode.Alpha0 and <= KeyCode.Alpha9 or >= KeyCode.F1 and <= KeyCode.F12;

    private static string ConsoleKeyName(KeyCode key) =>
        key is >= KeyCode.Alpha0 and <= KeyCode.Alpha9 ? ((int)(key - KeyCode.Alpha0)).ToString() : key.ToString();

    private static string BlockName(KeybindBlock block)
    {
        foreach (KeybindBlock.HeaderEntry header in block.Headers)
        {
            if (header.Local == 0) return header.Name;
        }

        return block.Headers.Count > 0 ? block.Headers[0].Name : block.Owner;
    }

    private static void OnJoined(PlayerJoinedEventArgs ev) => ScheduleReminder(ev.Player);

    private static void OnRoundStarted()
    {
        RemindedThisRound.Clear();
        foreach (Player player in Player.ReadyList)
        {
            ScheduleReminder(player);
        }
    }

    private static void ScheduleReminder(Player? player)
    {
        if (player == null || player.IsHost || player.IsDummy || string.IsNullOrWhiteSpace(player.UserId))
        {
            return;
        }

        string userId = player.UserId;
        if (BoundUsers.Contains(userId) || !PendingChecks.Add(userId))
        {
            return;
        }

        int generation = _generation;
        Timing.CallDelayed(HintDelaySeconds, () => CheckSettingsTab(userId, generation));
    }

    /// <summary>
    /// A client with the tab reports its settings version right after the join send; version 0 this long
    /// after joining means it never will, so point the player at <c>.binds</c> after the round has
    /// started. The reminder returns once every round until the player sends a valid <c>.kb</c>.
    /// </summary>
    private static void CheckSettingsTab(string userId, int generation)
    {
        if (generation != _generation)
        {
            return;
        }

        if (BoundUsers.Contains(userId) || RemindedThisRound.Contains(userId))
        {
            PendingChecks.Remove(userId);
            return;
        }

        Player? player = Player.Get(userId);
        if (player?.ReferenceHub != null &&
            (!Round.IsRoundStarted || Round.Duration.TotalSeconds < RoundSettleSeconds ||
             (player.IsAlive && player.RoleBase.ActiveTime < RoleIntroSeconds)))
        {
            // Late spawns can still be reading the native role screen after the round settles.
            // Defer only the notice. Key registration and .kb already work during the intro.
            Timing.CallDelayed(LobbyRetrySeconds, () => CheckSettingsTab(userId, generation));
            return;
        }

        PendingChecks.Remove(userId);
        if (player?.ReferenceHub == null || !player.IsReady ||
            !KeybindRegistry.UsesConsoleControls(player) ||
            KeybindRegistry.ConsoleKeybindsFor(player).Count == 0)
        {
            return;
        }

        RemindedThisRound.Add(userId);
        player.SendConsoleMessage(
            "可直接输入 .kb p（主要）或 .kb s（次要）。双击潜行 / 冲刺可触发主要 / 次要使用，第二下按住可持续使用。你的客户端没有「服务器专属设置」页：输入 .binds，" +
            "把列出的 cmdbind 命令逐条输入或粘贴即可。用绑定的键按一次技能后，这条提示不再出现。",
            "yellow");

        string shown;
        try
        {
            shown = ConsoleBindHint.TryShow(player) ? "hint shown" : "hint unavailable";
        }
        catch (Exception exception)
        {
            // HsmAdapter missing at runtime (or built without it): the console line above still went out.
            shown = $"hint unavailable ({exception.GetType().Name})";
        }

        Logger.Info($"[ServerKeybinds] {player.Nickname} ({player.PlayerId}) has no settings tab " +
            $"(version 0) and has not used .kb yet; pointed them at .binds: {shown}.");
    }

    private static bool TryGetPlayer(ICommandSender sender, out Player player, out string response)
    {
        player = Player.Get(sender)!;
        if (player == null || sender is not PlayerCommandSender)
        {
            response = "只有玩家可以使用这个命令。";
            return false;
        }

        if (!_enabled)
        {
            response = "本服未开启控制台按键。";
            return false;
        }

        response = string.Empty;
        return true;
    }

    /// <summary><c>.kb &lt;name&gt; [tap|toggle]</c>: one press of a registered keybind.</summary>
    private sealed class KbCommand : ICommand
    {
        public string Command => "kb";

        public string[] Aliases => [];

        public string Description => "临时：按一次服务器按键（用 cmdbind 绑定到按键）。输入 .binds 查看列表。";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (!TryGetPlayer(sender, out Player player, out response))
            {
                return false;
            }

            if (arguments.Count == 0)
            {
                response = "用法：.kb <名称> [tap|toggle]。输入 .binds 查看名称和绑定命令。";
                return false;
            }

            if (!TryResolve(player, arguments.At(0).Trim(), out KeybindRegistry.ConsoleKeybind keybind))
            {
                response = $"没有名为 {arguments.At(0)} 的按键，或你当前的角色用不到它。输入 .binds 查看列表。";
                return false;
            }

            // A valid .kb shows the player has found the console route: the round reminder stops.
            if (!string.IsNullOrWhiteSpace(player.UserId))
            {
                BoundUsers.Add(player.UserId);
            }

            bool toggle = IsHoldKey(keybind.Binding);
            if (arguments.Count > 1)
            {
                switch (arguments.At(1).Trim().ToLowerInvariant())
                {
                    case "toggle":
                    case "hold":
                        toggle = true;
                        break;
                    case "tap":
                        toggle = false;
                        break;
                    default:
                        response = "用法：.kb <名称> [tap|toggle]";
                        return false;
                }
            }

            return Press(player, keybind, toggle, out response);
        }
    }

    /// <summary><c>.binds</c>: the player's keybinds with the exact native bind line for each.</summary>
    private sealed class BindsCommand : ICommand
    {
        public string Command => "binds";

        public string[] Aliases => [];

        public string Description => "临时：列出你当前可用的服务器按键和控制台绑定命令。";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (!TryGetPlayer(sender, out Player player, out response))
            {
                return false;
            }

            response = Listing(player);
            return true;
        }
    }
}
