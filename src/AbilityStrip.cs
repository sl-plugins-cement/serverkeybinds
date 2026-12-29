using System;
using System.Collections.Generic;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using MEC;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace ServerKeybinds;

/// <summary>The host's hint adapter. The registry selects just one sink per player, including
/// when the only loaded provider is a standalone item. No HUD dependency for other key consumers.</summary>
public interface IAbilityStripDisplay
{
    bool IsReady { get; }
    bool RequiresRefresh { get; }
    string KeyToken(Player player, int settingId, string fallback);
    void Show(Player player, string line);
    void Hide(Player player);
}

/// <summary>A held item's current readout. Set HasControl to false for passive ranks only.
/// An active action retains its assignment while blocked, on cooldown or already in effect.</summary>
public readonly struct HeldAbility
{
    public HeldAbility(StripAction action, bool hasControl = true)
    {
        Action = action;
        HasControl = hasControl;
        UsesModifier = false;
    }

    private HeldAbility(StripAction action, bool hasControl, bool modifier) : this(action, hasControl) => UsesModifier = modifier;

    /// <summary>Activate on standalone modifier release. Stock Left Ctrl also selects a keycard.</summary>
    public static HeldAbility OnModifierTap(StripAction action) => new HeldAbility(action, true, true);
    internal bool UsesModifier { get; }

    public StripAction Action { get; }
    public bool HasControl { get; }
}

/// <summary>One consumer's membership in the shared ability strip. Call on the game thread.</summary>
public sealed class AbilityStrip : IDisposable
{
    public const float Y = 1013f;
    public const int FontSize = 20;
    public const float Lifetime = 3600f;
    private const float RenewSeconds = 30f;

    private sealed class View
    {
        private readonly int _life;

        internal View(Player player) => _life = player.LifeId;
        internal bool IsCurrent(Player player) => !player.IsDestroyed && player.IsAlive && _life == player.LifeId;

        internal readonly HashSet<AbilityStrip> Members = new();
        internal IAbilityStripDisplay? Display;
        internal string Text = "";
        internal float RenewAt;
        internal bool Failed;
        internal AbilityStrip? Item;
        internal bool ModifierPending;
        internal AbilityStripLayout? Layout;
    }

    private static readonly List<AbilityStrip> Sources = new();
    private static readonly Dictionary<Player, View> Views = new();
    private static CoroutineHandle _loop;
    private static IDisposable? _keys;
    private readonly string _owner;
    private readonly int _priority;
    private readonly IAbilityStripDisplay _display;
    private readonly Action<Player, AbilityStripLayout>? _describe;
    private readonly Func<Player, HeldAbility?>? _item;
    private readonly Action<Player>? _activate;
    private bool _disposed;
    private bool _reportedProviderFailure;

    /// <summary>Fixed role, passive, worn and native use controls. Reserve every routed shortcut
    /// even if its label moves to the item section. Existing input handlers keep their releases.</summary>
    public static AbilityStrip Register(string owner, IAbilityStripDisplay display, Action<Player, AbilityStripLayout> describe)
        => Register(owner, display, describe, 0);

    /// <summary>Match the priority of this provider's AbilityKeys lease when roles can overlap.
    /// The first provider to claim a slot wins, including its alternate action.</summary>
    public static AbilityStrip Register(string owner, IAbilityStripDisplay display,
        Action<Player, AbilityStripLayout> describe, int priority)
        => new(owner, display, describe ?? throw new ArgumentNullException(nameof(describe)), null, null, priority);

    /// <summary>Contributes a contextual item. Return null unless the player actually holds it.
    /// The allocator owns the key even when activation fails. Fire and aim are never candidates.</summary>
    public static AbilityStrip RegisterHeldItem(string owner, IAbilityStripDisplay display,
        Func<Player, HeldAbility?> describe, Action<Player> activate)
        => new(owner, display, null, describe ?? throw new ArgumentNullException(nameof(describe)),
            activate ?? throw new ArgumentNullException(nameof(activate)));

    private AbilityStrip(string owner, IAbilityStripDisplay display, Action<Player, AbilityStripLayout>? describe,
        Func<Player, HeldAbility?>? item, Action<Player>? activate, int priority = 0)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _priority = priority;
        _display = display ?? throw new ArgumentNullException(nameof(display));
        _describe = describe;
        _item = item;
        _activate = activate;
        if (item != null && _keys == null)
        {
            _keys = AbilityKeys.Acquire("AbilityStrip", OnDown, priority: 1,
                extras: extras => extras.UseEquipmentKey());
        }
        // Preserve registration order for ties, just like AbilityKeys.
        int index = Sources.FindIndex(source => source._priority < priority);
        if (index < 0) Sources.Add(this);
        else Sources.Insert(index, this);
        if (Sources.Count == 1)
        {
            PlayerEvents.Death += OnDeath;
            PlayerEvents.Left += OnLeft;
            PlayerEvents.ChangedRole += OnChangedRole;
            ServerEvents.RoundRestarted += Reset;
            _loop = Timing.RunCoroutine(RefreshLoop());
        }
    }

    /// <summary>Start or immediately refresh this player's contribution, e.g. after equipping.</summary>
    public void Track(Player player)
    {
        if (_disposed || player == null || player.IsDestroyed || !player.IsAlive) return;
        if (!Views.TryGetValue(player, out var view) || !view.IsCurrent(player))
        {
            if (view != null) Remove(player);
            Views.Add(player, view = new View(player));
        }
        view.Members.Add(this);
        Render(player, view);
    }

    public void Forget(Player player)
    {
        if (player == null || !Views.TryGetValue(player, out var view)) return;
        // A held item also consults untracked fixed providers for inventory shortcuts.
        if (!view.Members.Remove(this) && !(_disposed && _describe != null && view.Item != null)) return;
        if (view.Members.Count == 0) Remove(player);
        else Render(player, view);
    }

    public void Clear()
    {
        foreach (Player player in new List<Player>(Views.Keys)) Forget(player);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Sources.Remove(this);
        Clear();
        if (_item != null && !Sources.Exists(source => source._item != null))
        {
            _keys?.Dispose();
            _keys = null;
        }
        if (Sources.Count != 0) return;
        Timing.KillCoroutines(_loop);
        PlayerEvents.Death -= OnDeath;
        PlayerEvents.Left -= OnLeft;
        PlayerEvents.ChangedRole -= OnChangedRole;
        ServerEvents.RoundRestarted -= Reset;
        Reset();
    }

    private static IEnumerator<float> RefreshLoop()
    {
        var players = new List<Player>();
        while (true)
        {
            yield return Timing.WaitForSeconds(0.5f);
            players.Clear();
            players.AddRange(Views.Keys);
            foreach (Player player in players)
            {
                if (Views.TryGetValue(player, out var view)) Render(player, view);
            }
        }
    }

    internal static void CancelModifierTap(Player player)
    {
        if (Views.TryGetValue(player, out var view)) view.ModifierPending = false;
    }

    internal static void ModifierChanged(Player player, bool down)
    {
        if (!Views.TryGetValue(player, out var view)) return;
        Render(player, view);
        if (!view.IsCurrent(player)) return;
        bool activate = !down && view.ModifierPending;
        view.ModifierPending = down && view.Layout?.Matches(AbilityKeys.ModifierId) == true;
        if (activate) Activate(player, AbilityKeys.ModifierId);
    }

    private void ReportProviderFailure(Exception ex)
    {
        if (_reportedProviderFailure) return;
        _reportedProviderFailure = true;
        Logger.Warn($"[ServerKeybinds] Ability provider '{_owner}' failed: {ex.GetBaseException().Message}");
    }

    private bool DisplayReady()
    {
        try { return _display.IsReady; }
        catch (Exception ex) { ReportProviderFailure(ex); return false; }
    }

    private static void Render(Player player, View view)
    {
        // A forced release of the modifier may precede the role-change event.
        if (!view.IsCurrent(player))
        {
            Remove(player);
            return;
        }

        var layout = new AbilityStripLayout();
        IAbilityStripDisplay? display = null;
        AbilityStrip? held = null;
        HeldAbility action = default;
        foreach (AbilityStrip source in Sources)
        {
            if (source._item == null || !view.Members.Contains(source)) continue;
            try
            {
                if (source._item(player) is not { } ability) continue;
                held = source;
                action = ability;
                break;
            }
            catch (Exception ex) { source.ReportProviderFailure(ex); }
        }

        // Anyone can receive an inventory shortcut, even outside the faction roster.
        foreach (AbilityStrip source in Sources)
        {
            if (source._describe == null) continue;
            bool tracked = view.Members.Contains(source);
            if (!tracked && held == null) continue;
            try { source._describe(player, layout); }
            catch (Exception ex)
            {
                // If a provider cannot describe its keys, leave both to the role.
                layout.Reserve(0);
                layout.Reserve(1);
                source.ReportProviderFailure(ex);
                continue;
            }
            if (tracked && display == null && source.DisplayReady()) display = source._display;
        }

        if (held != null)
        {
            if (display == null && held.DisplayReady()) display = held._display;
            if (action.HasControl && !action.UsesModifier) AbilityKeys.ReserveShortcuts(player, layout);
            layout.AddItem(action.Action, action.HasControl, action.UsesModifier);
        }

        // Input routing stays valid even if the display backend goes offline.
        if (view.Item != held || !action.UsesModifier) view.ModifierPending = false;
        view.Layout = layout;
        view.Item = held;
        try
        {
            if (!layout.HasContent || display == null)
            {
                Hide(player, view);
                return;
            }

            string line = layout.Compose((id, fallback) => display.KeyToken(player, id, fallback),
                AbilityKeys.IsModifierHeld(player));
            if (!ReferenceEquals(view.Display, display)) Hide(player, view);
            if (!view.Failed && view.Text == line && !display.RequiresRefresh && Time.realtimeSinceStartup < view.RenewAt) return;
            view.Display = display;
            display.Show(player, line);
            view.Failed = false;
            view.Text = line;
            view.RenewAt = Time.realtimeSinceStartup + RenewSeconds;
        }
        catch (Exception ex)
        {
            Hide(player, view);
            if (view.Failed) return;
            view.Failed = true;
            Logger.Warn($"[ServerKeybinds] Ability strip for {player.PlayerId} failed: {ex.GetBaseException().Message}");
        }
    }

    private static bool OnDown(Player player, AbilityKey key, bool _) =>
        AbilityKeys.SlotIndex(key) >= 0 && Activate(player, AbilityKeys.SettingId(key));

    /// <summary>The equipment key's press for the held item; true when the item owned the key.</summary>
    internal static bool OnEquipmentKey(Player player)
    {
        int id = AbilityKeys.BlockSettingId(AbilityStripLayout.SpareLocal);
        return ConsumeStalePress(player, id) || Activate(player, id);
    }

    // Recheck the last assignment before priority dispatch. Leave unrelated presses
    // alone, including primary/secondary use and already reserved role shortcuts.
    internal static bool ConsumeStalePress(Player player, int id)
    {
        if (!Views.TryGetValue(player, out var view) || view.Item is not { } source ||
            view.Layout?.Matches(id) != true) return false;
        try
        {
            Render(player, view);
            return view.Item != source || view.Layout?.Matches(id) != true;
        }
        catch (Exception ex)
        {
            source.ReportProviderFailure(ex);
            return true;
        }
    }

    private static bool Activate(Player player, int id)
    {
        if (!Views.TryGetValue(player, out var view) || view.Item is not { } source ||
            view.Layout?.Matches(id) != true) return false;
        // A cooldown, rejected cast or stale display must never also fire a role ability.
        try
        {
            source._activate!(player);
        }
        catch (Exception ex)
        {
            Logger.Warn($"[ServerKeybinds] Item action for {source._owner} failed: {ex.GetBaseException().Message}");
        }
        return true;
    }

    private static void Hide(Player player, View view)
    {
        var display = view.Display;
        view.Display = null;
        view.Text = "";
        if (display == null || player.IsDestroyed) return;
        try { display.Hide(player); }
        catch (Exception ex) { Logger.Warn($"[ServerKeybinds] Removing ability strip failed: {ex.GetBaseException().Message}"); }
    }

    private static void Remove(Player player)
    {
        if (player == null || !Views.TryGetValue(player, out var view) || !Views.Remove(player)) return;
        view.Item = null;
        view.Layout = null;
        Hide(player, view);
    }

    private static void OnDeath(PlayerDeathEventArgs ev) => Remove(ev.Player);
    private static void OnLeft(PlayerLeftEventArgs ev) => Remove(ev.Player);
    private static void OnChangedRole(PlayerChangedRoleEventArgs ev)
    {
        // Another subscriber may already have equipped an item for the new life.
        if (ev.Player != null && Views.TryGetValue(ev.Player, out var view) && !view.IsCurrent(ev.Player)) Remove(ev.Player);
    }
    private static void Reset()
    {
        foreach (Player player in new List<Player>(Views.Keys)) Remove(player);
    }
}
