using System.Collections.Generic;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using PlayerRoles.FirstPersonControl;
using UnityEngine;

namespace ServerKeybinds;

// Stance edges support empty hands and tools that cannot be replaced with coins.
internal static class NativeUseFallback
{
    private static readonly Dictionary<Player, UseGesture> Gestures = new();

    internal static void Start()
    {
        PlayerEvents.MovementStateChanged += OnMovement;
        PlayerEvents.ChangedRole += OnRole;
        PlayerEvents.Left += OnLeft;
    }

    internal static void Stop()
    {
        PlayerEvents.MovementStateChanged -= OnMovement;
        PlayerEvents.ChangedRole -= OnRole;
        PlayerEvents.Left -= OnLeft;
        Gestures.Clear();
    }

    private static void OnRole(PlayerChangedRoleEventArgs ev) => Gestures.Remove(ev.Player);
    private static void OnLeft(PlayerLeftEventArgs ev) => Gestures.Remove(ev.Player);

    private static int ActionFor(PlayerMovementState state) => state switch
    {
        PlayerMovementState.Sneaking or PlayerMovementState.Crouching => AbilityKeys.PrimaryUseId,
        PlayerMovementState.Sprinting => AbilityKeys.SecondaryUseId,
        _ => 0
    };

    internal static bool Sneaking(Player player) =>
        Gestures.TryGetValue(player, out var gesture) && gesture.Sneaking;

    private static void OnMovement(PlayerMovementStateChangedEventArgs ev)
    {
        int old = ActionFor(ev.OldState);
        int next = ActionFor(ev.NewState);
        if (old == next) return;

        Player player = ev.Player;
        if (!Gestures.TryGetValue(player, out var gesture))
        {
            if (next == 0 || !player.IsAlive || !KeybindRegistry.UsesConsoleControls(player)) return;
            Gestures[player] = gesture = new UseGesture();
        }

        gesture.Sneaking = next == AbilityKeys.PrimaryUseId;
        if (gesture.Held != 0)
        {
            int release = gesture.Held;
            gesture.Held = 0;
            KeybindRegistry.InjectKeyEdge(player, release, false);
        }

        if (next == 0 || !player.IsAlive || !KeybindRegistry.UsesConsoleControls(player) ||
            !gesture.DoubleTap(next, Time.realtimeSinceStartup) || KeybindRegistry.IsLatched(player, next)) return;
        ConsoleBindFallback.CancelPendingRelease(player, next);
        KeybindRegistry.IsUseGesture = true;
        try
        {
            if (KeybindRegistry.InjectKeyEdge(player, next, true)) gesture.Held = next;
        }
        finally
        {
            KeybindRegistry.IsUseGesture = false;
        }
    }

    internal static void TakeOver(Player player, int id)
    {
        if (Gestures.TryGetValue(player, out var gesture) && gesture.Held == id)
            gesture.Held = 0;
    }
}
