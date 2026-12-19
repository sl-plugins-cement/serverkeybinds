using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using UnityEngine;

// Run the real shared menu registration, dispatch, layout and strip against an in-memory
// settings block. No Unity player, native settings sync or background ticking is needed.
namespace ServerKeybinds
{
    internal static class KeybindRegistry
    {
        public const int IdOffset = 2000;
        public static bool PressTrace => false;
        public static void RequestPlayerRefresh(Player player, string reason) { }
        public static KeybindBlock Live { get; private set; } = null!;
        public static KeybindBlock ClaimBlock(int id, string owner) => Live = new(id + IdOffset);
    }

    internal sealed class KeybindBlock(int baseId)
    {
        public bool Active { get; private set; }
        public readonly Dictionary<int, (Action<Player>? Down, Action<Player>? Up)> Settings = new();

        public KeybindBlock InCategory(SettingsCategory category) => this;
        public KeybindBlock Order(int order) => this;
        public KeybindBlock Header(string label) => AddTextArea(0, label);
        public KeybindBlock AddTextArea(int local, string text)
        {
            Settings.Add(baseId + local, default);
            return this;
        }
        public KeybindBlock AddTwoButtons(int local, string label, string a, string b, bool defaultB,
            string hint, Action<Player, bool> change) => AddTextArea(local, label);
        public KeybindBlock Add(int local, string label, KeyCode key, string hint, Action<Player> down,
            Action<Player>? up = null, Func<Player?, bool>? gui = null)
        {
            Settings.Add(baseId + local, (down, up));
            return this;
        }
        public void Enable() => Active = true;
        public void Disable() => Active = false;
    }
}

namespace LabApi.Features.Wrappers
{
    public sealed class Player
    {
        public int LifeId { get; set; } = 1;
        public int PlayerId => 1;
        public bool IsAlive => true;
        public bool IsDestroyed => false;
        public bool IsReady => true;
        public static Player[] ReadyList => [];
        public static Player? Get(int id) => null;
    }
}

namespace LabApi.Events.Arguments.PlayerEvents
{
    public record PlayerDeathEventArgs(Player Player);
    public record PlayerDyingEventArgs(Player Player);
    public record PlayerLeftEventArgs(Player Player);
    public record PlayerChangedRoleEventArgs(Player Player);
}

namespace LabApi.Events.Handlers
{
    public static class ServerEvents { public static Action? RoundRestarted; }
    public static class PlayerEvents
    {
        public static Action<PlayerDeathEventArgs>? Death;
        public static Action<PlayerDyingEventArgs>? Dying;
        public static Action<PlayerLeftEventArgs>? Left;
        public static Action<PlayerChangedRoleEventArgs>? ChangedRole;
    }
}

namespace LabApi.Features.Console
{
    public static class Logger
    {
        public static void Warn(string message) => System.Console.Error.WriteLine(message);
        public static void Debug(string message, bool enabled) { }
    }
}

namespace UnityEngine { public static class Time { public static float realtimeSinceStartup => 1; } }
namespace MEC
{
    public struct CoroutineHandle { }
    public static class Timing
    {
        public static float WaitForSeconds(float seconds) => seconds;
        public static CoroutineHandle RunCoroutine(IEnumerator<float> loop) => default;
        public static void KillCoroutines(CoroutineHandle handle) { }
    }
}
