// Only the native boundary is stubbed; preference lifecycle and disk persistence are production code.
namespace LabApi.Features.Wrappers
{
    public sealed class Player(string userId) { public string UserId { get; } = userId; }
    public static class Server { public static ushort Port => 7777; }
}
namespace LabApi.Loader.Features.Paths
{
    public static class PathManager { public static DirectoryInfo Configs { get; set; } = null!; }
}
namespace LabApi.Events.Arguments.PlayerEvents
{
    public sealed class PlayerLeftEventArgs(LabApi.Features.Wrappers.Player player)
    { public LabApi.Features.Wrappers.Player Player { get; } = player; }
}
namespace LabApi.Events.Handlers
{
    public static class PlayerEvents
    {
        public static event Action<LabApi.Events.Arguments.PlayerEvents.PlayerLeftEventArgs>? Left;
        public static void Disconnect(LabApi.Features.Wrappers.Player player) => Left?.Invoke(new(player));
    }
}
namespace UserSettings.ServerSpecific
{
    public class ServerSpecificSettingBase { }
    public sealed class SSSliderSetting(int id, string label, float min, float max, float initial, bool integer, string valueFormat, string displayFormat, string hint)
        : ServerSpecificSettingBase
    {
        public int Id => id;
        public float Min => min;
        public float Max => max;
        public float Initial => initial;
        public float SyncFloatValue { get; set; } = initial;
    }
}
namespace ServerKeybinds
{
    using UserSettings.ServerSpecific;
    using LabApi.Features.Wrappers;
    public enum SettingsCategory { Sound }
    public static class SssIdBlocks { public const int GlobalMusic = 24000; }
    public static class KeybindRegistry
    {
        public static string Language { get; set; } = "en";
        public static KeybindBlock? Active;
        public static KeybindBlock ClaimBlock(int id, string owner) => new();
    }
    public sealed class KeybindBlock
    {
        public bool Active;
        private Func<int, Player?, ServerSpecificSettingBase> _build = null!;
        private Action<Player, ServerSpecificSettingBase> _receive = null!;
        public int Local;
        public SSSliderSetting Sent(Player? player) => (SSSliderSetting)_build(24000 + Local, player);
        public void ReceiveVolume(Player player, float value)
        { var slider = Sent(player); slider.SyncFloatValue = value; _receive(player, slider); }
        public KeybindBlock InCategory(SettingsCategory category) => this;
        public KeybindBlock AddNative(int local, string label, Func<int, Player?, ServerSpecificSettingBase> build, Action<Player, ServerSpecificSettingBase> receive)
        { Local = local; _build = build; _receive = receive; return this; }
        public void Enable()
        {
            if (KeybindRegistry.Active != null) throw new InvalidOperationException("Duplicate setting");
            KeybindRegistry.Active = this;
            Active = true;
        }
        public void Disable() { if (KeybindRegistry.Active == this) KeybindRegistry.Active = null; Active = false; }
    }
}
