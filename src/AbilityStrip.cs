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
    public HeldAbility(StripAction action, bool hasControl = true, AbilityKey? avoidShortcut = null)
    {
        Action = action;
        HasControl = hasControl;
        AvoidShortcut = avoidShortcut;
    }

    public StripAction Action { get; }
    public bool HasControl { get; }

    /// <summary>Skip a slot and its modified form when its suggested key conflicts with native controls.</summary>
    public AbilityKey? AvoidShortcut { get; }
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
        internal readonly HashSet<AbilityStrip> Members = new();
        internal IAbilityStripDisplay? Display;
        internal string Text = "";
        internal float RenewAt;
        internal bool Failed;
        internal AbilityStrip? Item;
        internal AbilityStripLayout? Layout;
    }

    private static readonly List<AbilityStrip> Sources = new();
    private static readonly Dictionary<Player, View> Views = new();
    private static CoroutineHandle _loop;
    private static IDisposable? _keys;
    private readonly string _owner;
    private readonly IAbilityStripDisplay _display;
    private readonly Action<Player, AbilityStripLayout>? _describe;
    private readonly Func<Player, HeldAbility?>? _item;
    private readonly Action<Player>? _activate;
    private bool _disposed;

    /// <summary>Fixed role, passive, worn and native use controls. Reserve every routed shortcut
    /// even if its label moves to the item section. Existing input handlers keep their releases.</summary>
    public static AbilityStrip Register(string owner, IAbilityStripDisplay display, Action<Player, AbilityStripLayout> describe)
        => new(owner, display, describe ?? throw new ArgumentNullException(nameof(describe)), null, null);

    /// <summary>Contributes a contextual item. Return null unless the player actually holds it.
    /// The allocator owns the key even when activation fails. Fire and aim are never candidates.</summary>
    public static AbilityStrip RegisterHeldItem(string owner, IAbilityStripDisplay display,
        Func<Player, HeldAbility?> describe, Action<Player> activate)
        => new(owner, display, null, describe ?? throw new ArgumentNullException(nameof(describe)),
            activate ?? throw new ArgumentNullException(nameof(activate)));

    private AbilityStrip(string owner, IAbilityStripDisplay display, Action<Player, AbilityStripLayout>? describe,
        Func<Player, HeldAbility?>? item, Action<Player>? activate)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _display = display ?? throw new ArgumentNullException(nameof(display));
        _describe = describe;
        _item = item;
        _activate = activate;
        if (item != null && _keys == null)
        {
            _keys = AbilityKeys.Acquire("AbilityStrip", OnDown, priority: 1, extras: extras =>
                extras.Add(AbilityStripLayout.SpareLocal, "装备备用键", KeyCode.Y,
                    "技能键和修饰组合都占用时，用这个键发动手中装备的技能。", OnSpare));
        }
        Sources.Add(this);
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
        if (!Views.TryGetValue(player, out View view)) Views.Add(player, view = new View());
        view.Members.Add(this);
        Render(player, view);
    }

    public void Forget(Player player)
    {
        if (player == null || !Views.TryGetValue(player, out View view) || !view.Members.Remove(this)) return;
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
                if (player.IsDestroyed || !player.IsAlive) Remove(player);
                else if (Views.TryGetValue(player, out View view)) Render(player, view);
            }
        }
    }

    internal static void ModifierChanged(Player player)
    {
        if (Views.TryGetValue(player, out View view)) Render(player, view);
    }

    private static void Render(Player player, View view)
    {
        try
        {
            var layout = new AbilityStripLayout();
            IAbilityStripDisplay? display = null;
            AbilityStrip? held = null;
            HeldAbility action = default;
            foreach (AbilityStrip source in Sources)
            {
                if (source._item == null || !view.Members.Contains(source) ||
                    source._item(player) is not { } ability) continue;
                held = source;
                action = ability;
                if (source._display.IsReady) display = source._display;
                break;
            }

            // Non-faction players can also carry gifted items or be near contextual controls.
            // Ask fixed providers for their live controls whenever an item needs a shortcut.
            foreach (AbilityStrip source in Sources)
            {
                if (source._describe == null) continue;
                bool tracked = view.Members.Contains(source);
                if (!tracked && held == null) continue;
                source._describe(player, layout);
                if (tracked && source._display.IsReady) display = source._display;
            }

            if (held != null)
            {
                if (action.HasControl)
                {
                    AbilityKeys.ReserveShortcuts(player, layout);
                    if (action.AvoidShortcut is { } key)
                    {
                        int slot = AbilityKeys.SlotIndex(key);
                        if (slot >= 0) layout.Reserve(slot);
                    }
                }
                layout.AddItem(action.Action, action.HasControl);
            }
            view.Layout = layout;
            view.Item = held;
            if (!layout.HasContent || display == null)
            {
                Hide(player, view);
                return;
            }

            string line = layout.Compose((id, fallback) => display.KeyToken(player, id, fallback),
                AbilityKeys.IsModifierHeld(player));
            if (!ReferenceEquals(view.Display, display)) Hide(player, view);
            if (!view.Failed && view.Text == line && !display.RequiresRefresh && Time.realtimeSinceStartup < view.RenewAt) return;
            display.Show(player, line);
            view.Failed = false;
            view.Display = display;
            view.Text = line;
            view.RenewAt = Time.realtimeSinceStartup + RenewSeconds;
        }
        catch (Exception ex)
        {
            view.Item = null;
            view.Layout = null;
            Hide(player, view);
            if (view.Failed) return;
            view.Failed = true;
            Logger.Warn($"[ServerKeybinds] Ability strip for {player.PlayerId} failed: {ex.GetBaseException().Message}");
        }
    }

    private static bool OnDown(Player player, AbilityKey key, bool modifier) =>
        AbilityKeys.SlotIndex(key) >= 0 && Activate(player, AbilityKeys.SettingId(key), modifier);

    private static void OnSpare(Player player) =>
        Activate(player, AbilityKeys.BlockSettingId(AbilityStripLayout.SpareLocal), AbilityKeys.IsModifierHeld(player));

    private static bool Activate(Player player, int id, bool modifier)
    {
        if (!Views.TryGetValue(player, out View view) || view.Item is not { } source ||
            view.Layout?.Matches(id, modifier) != true) return false;
        // A cooldown, rejected cast or stale display must never also fire a role ability.
        try
        {
            // An inventory change or promotion can land between the last two refreshes.
            // Consume the old key without casting if the displayed assignment has changed.
            if (!player.IsAlive) return true;
            Render(player, view);
            if (view.Item == source && view.Layout?.Matches(id, modifier) == true)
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
        if (player != null && Views.TryGetValue(player, out View view) && Views.Remove(player)) Hide(player, view);
    }

    private static void OnDeath(PlayerDeathEventArgs ev) => Remove(ev.Player);
    private static void OnLeft(PlayerLeftEventArgs ev) => Remove(ev.Player);
    private static void OnChangedRole(PlayerChangedRoleEventArgs ev) => Remove(ev.Player);
    private static void Reset()
    {
        foreach (Player player in new List<Player>(Views.Keys)) Remove(player);
    }
}
