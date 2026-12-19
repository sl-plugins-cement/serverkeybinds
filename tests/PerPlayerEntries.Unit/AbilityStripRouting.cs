using LabApi.Features.Wrappers;
using ServerKeybinds;
using UnityEngine;

internal static class AbilityStripRouting
{
    // These are saved identities, independent of the implementation's current constants.
    private const int Base = 1090000 + KeybindRegistry.IdOffset;
    private const int RetiredVoice = 12;
    private const int Equipment = 13;

    internal static void CheckSettings()
    {
        var blocks = new Dictionary<int, string>();
        foreach (var field in typeof(SssIdBlocks).GetFields())
        {
            if (!field.IsLiteral || field.FieldType != typeof(int) || field.Name == nameof(SssIdBlocks.BlockWidth)
                || field.IsDefined(typeof(ObsoleteAttribute), false)) continue;
            int id = (int)field.GetRawConstantValue()!;
            if (id <= 0 || id % SssIdBlocks.BlockWidth != 0)
                throw new Exception($"Unaligned block {field.Name} at {id}");
            if (!blocks.TryAdd(id, field.Name))
                throw new Exception($"Block {id} shared by {blocks[id]} and {field.Name}");
        }

        // Reinforcements' three existing extras must remain usable alongside the shared keys.
        using var role = AbilityKeys.Acquire("role", (_, _, _) => false, extras: x => x
            .Add(3, "boost", KeyCode.None, "", _ => { })
            .AddTextArea(10, "help")
            .AddTwoButtons(11, "mode", "a", "b", false, "", (_, _) => { }));
        if (KeybindRegistry.Live.Settings.ContainsKey(Base + Equipment))
            throw new Exception("Spare registered without an item provider");

        using var gun = AbilityStrip.RegisterHeldItem("item", new Display(), _ => null, _ => { });
        var ids = KeybindRegistry.Live.Settings.Keys.Select(id => id - Base).ToHashSet();
        if (ids.Contains(RetiredVoice)) throw new Exception("1090012 is retired (saved proximity voice)");
        if (!ids.SetEquals([0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, Equipment]))
            throw new Exception($"Review saved ability settings: unexpected locals {string.Join(", ", ids.Order())}");

        foreach (int id in ids.Except([3, 10, 11]).Append(RetiredVoice))
        {
            try { new AbilityKeyExtras("other").Add(id, "other", KeyCode.None, "", _ => { }); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new Exception($"Consumer can claim protected ability local {id}");
        }
    }

    internal static void Check()
    {
        var player = new Player();
        var display = new Display();
        int casts = 0, presses = 0, releases = 0;
        bool reserved = false, second = false, active = true;
        using var role = AbilityKeys.Acquire("role", (_, key, _) =>
        {
            if (!reserved || key != AbilityKey.Ability1) return false;
            presses++;
            return true;
        }, (_, _) => releases++, x => x.ReserveShortcut(AbilityKey.Ability1, _ => reserved), priority: 100);
        using var slots = AbilityStrip.Register("fixed", display, (_, layout) =>
        {
            if (second) layout.Shortcut(1, new("role"), new("alternate"));
        });
        using var item = AbilityStrip.RegisterHeldItem("item", display,
            _ => new HeldAbility(new("item"), active), _ => casts++);
        item.Track(player);

        void Press(int local)
        {
            var binding = KeybindRegistry.Live.Settings[Base + local];
            binding.Down!(player);
            binding.Up?.Invoke(player);
        }

        Press(4);
        reserved = true; // GOC / Nu-7 becomes available before the next strip tick.
        Press(4);
        if ((casts, presses, releases) != (1, 0, 0)) throw new Exception("Stale key reached a handler");
        Press(4);
        Press(5);
        if ((casts, presses, releases) != (2, 1, 1)) throw new Exception("Fresh press/release routed incorrectly");

        second = true;
        Press(5); // Item moves off the second shortcut.
        foreach (int local in new[] { 1, 2, 4, 5, 6, 7 }) Press(local);
        if (casts != 2) throw new Exception("Occupied or native key triggered the item");
        Press(Equipment);
        if (casts != 3) throw new Exception("Spare did not activate the item");
        reserved = false;
        Press(Equipment);
        if (casts != 3) throw new Exception("Old spare still active");
        display.Fail = true;
        Press(4);
        if (casts != 4) throw new Exception("HUD failure lost the assignment");
        active = false;
        display.Fail = false;
        item.Track(player);
        foreach (int local in new[] { 4, 5, 6, Equipment }) Press(local);
        if (casts != 4) throw new Exception("Passive item claimed a key");
    }

    private sealed class Display : IAbilityStripDisplay
    {
        public bool Fail;
        public bool IsReady => true;
        public bool RequiresRefresh => true;
        public string KeyToken(Player player, int id, string fallback) => fallback;
        public void Hide(Player player) { }
        public void Show(Player player, string line)
        {
            if (Fail) throw new InvalidOperationException("simulated display failure");
        }
    }
}
