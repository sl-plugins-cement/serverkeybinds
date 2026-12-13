using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;

internal sealed class ReferenceHub
{
    internal static event Action<ReferenceHub>? OnPlayerRemoved;
    internal void Leave() => OnPlayerRemoved?.Invoke(this);
    internal uint netId { get; init; }
    internal bool isLocalPlayer { get; set; }
    internal object? connectionToClient { get; set; } = new();
    internal Player? authManager { get; set; }
}

namespace LabApi.Features.Wrappers
{
    internal sealed class Player
    {
        internal Player(uint id)
        {
            ReferenceHub = new ReferenceHub { netId = id, authManager = this };
        }

        internal ReferenceHub ReferenceHub { get; }
        internal uint PlayerId => ReferenceHub.netId;
        internal string UserId => $"player{PlayerId}";
        internal string Nickname => UserId;
        internal bool IsHost => ReferenceHub.isLocalPlayer;
        internal bool IsReady { get; set; }
        internal bool IsDummy { get; set; }
        internal bool IsDestroyed { get; set; }

        // Mirror-backed type checks in LabAPI require the connection to still be present.
        internal bool IsNpc => ReferenceHub.connectionToClient!.GetType() != typeof(object);
        internal bool IsPlayer => !IsNpc;
        internal static Player? Get(ReferenceHub hub) => hub.authManager;
        internal static Player[] ReadyList => Array.Empty<Player>();
    }
}

namespace LabApi.Events.Arguments.PlayerEvents
{
    internal record PlayerJoinedEventArgs(Player Player);
}

namespace LabApi.Events.Handlers
{
    internal static class PlayerEvents
    {
        internal static event Action<PlayerJoinedEventArgs>? Joined;
        internal static void Join(Player player) => Joined?.Invoke(new(player));
    }
}

namespace LabApi.Features.Console
{
    internal static class Logger
    {
        internal static readonly List<string> Warnings = new();
        internal static void Warn(string message) => Warnings.Add(message);
        internal static void Debug(string message, bool enabled) { }
    }
}

namespace UserSettings.ServerSpecific
{
    internal record SSSUserStatusReport(int Version);
    internal static class ServerSpecificSettingsSync
    {
        internal static event Action<ReferenceHub, SSSUserStatusReport>? ServerOnStatusReceived;
        internal static void Report(ReferenceHub hub, int version) => ServerOnStatusReceived?.Invoke(hub, new(version));
        internal static int GetUserVersion(ReferenceHub hub) => 0;
        internal static bool IsTabOpenForUser(ReferenceHub hub) => false;
    }
}

namespace MEC
{
    internal struct CoroutineHandle { internal bool IsRunning => false; }
    internal static class Timing
    {
        private static readonly Queue<Action> Delayed = new();
        internal static int Count => Delayed.Count;
        internal static void CallDelayed(float seconds, Action action) => Delayed.Enqueue(action);
        internal static void Tick() => Delayed.Dequeue()();
        internal static float WaitForSeconds(float seconds) => seconds;
        internal static CoroutineHandle RunCoroutine(IEnumerator<float> loop) => default;
        internal static void KillCoroutines(CoroutineHandle handle) { }
    }
}

namespace ServerKeybinds
{
    internal static class KeybindRegistry { internal static bool Debug => false; }
}
