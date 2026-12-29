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

        // Older consumers' three extras must remain usable alongside the shared keys.
        using var role = AbilityKeys.Acquire("role", (_, _, _) => false, extras: x => x
            .Add(3, "boost", KeyCode.None, "", _ => { })
            .AddTextArea(10, "help")
            .AddTwoButtons(11, "mode", "a", "b", false, "", (_, _) => { }));
        if (KeybindRegistry.Live.Settings.ContainsKey(Base + Equipment))
            throw new Exception("Spare registered without an item provider");

        using var gun = AbilityStrip.RegisterHeldItem("item", new Display(), _ => null, _ => { });
        var ids = KeybindRegistry.Live.Settings.Keys.Select(id => id - Base).ToHashSet();
        if (ids.Contains(RetiredVoice)) throw new Exception("1090012 is retired (saved proximity voice)");
        if (!ids.SetEquals([1, 2, 3, 4, 5, 6, 7, 9, 10, 11, Equipment]))
            throw new Exception($"Review saved ability settings: unexpected locals {string.Join(", ", ids.Order())}");

        foreach (int id in ids.Except([3, 10, 11]).Append(RetiredVoice).Append(0))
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

    // One key for the jetpack and the item in hand: the air decides.
    internal static void CheckEquipmentKey()
    {
        var player = new Player();
        bool worn = true, airborne = false, holding = true;
        int casts = 0, boosts = 0, releases = 0, asked = 0;
        using var item = AbilityStrip.RegisterHeldItem("item", new Display(),
            _ => holding ? new HeldAbility(new("item")) : null, _ => casts++);
        using var fixedKeys = AbilityStrip.Register("fixed", new Display(), (_, layout) => { layout.Reserve(0); layout.Reserve(1); });
        using (AbilityKeys.Acquire("jetpack", (_, _, _) => false, extras: x => x.UseEquipmentKey(
            _ => airborne, _ => { asked++; if (worn) boosts++; return worn; }, _ => releases++)))
        {
            item.Track(player);
            void Press()
            {
                var binding = KeybindRegistry.Live.Settings[Base + Equipment];
                binding.Down!(player);
                binding.Up!(player);
            }

            Press();
            if ((casts, boosts, releases) != (1, 0, 0)) throw new Exception("On the ground the held item takes the key");
            airborne = true;
            Press();
            if ((casts, boosts, releases) != (1, 1, 1)) throw new Exception("In the air the jetpack takes the key");
            airborne = false;
            holding = false;
            item.Track(player);
            Press();
            if ((casts, boosts, releases) != (1, 2, 2)) throw new Exception("With empty hands the jetpack takes the key");
            worn = false;
            Press();
            if ((casts, boosts, releases) != (1, 2, 2)) throw new Exception("A player without equipment triggered something");
            airborne = true;
            asked = 0;
            Press();
            if (asked != 1 || releases != 2) throw new Exception("Equipment that declined a press was asked again");
        }

        if (!KeybindRegistry.Live.Settings.ContainsKey(Base + Equipment)) throw new Exception("The item lost its key with the jetpack's lease");
        item.Dispose();
    }

    internal static void CheckModifierTap()
    {
        var player = new Player();
        var display = new Display();
        int casts = 0, alternates = 0, boosts = 0;
        using var role = AbilityKeys.Acquire("role", (_, _, modified) =>
        {
            if (modified) alternates++;
            return true;
        }, extras: x => x.UseEquipmentKey(_ => true, _ => { boosts++; return true; }, _ => { }));
        using var gun = AbilityStrip.RegisterHeldItem("gun", display,
            _ => HeldAbility.OnModifierTap(new("gun")), _ => casts++);
        gun.Track(player);
        if (!display.Keys.SequenceEqual([7])) throw new Exception("Expected only the modifier on the gun");
        var keys = KeybindRegistry.Live.Settings;
        var ctrl = keys[Base + 7];
        ctrl.Down!(player);
        if (casts != 0) throw new Exception("Cannot cast before a possible chord");
        ctrl.Up!(player);
        if (casts != 1) throw new Exception("Standalone modifier did not cast");
        foreach (int local in new[] { 4, Equipment })
        {
            ctrl.Down!(player);
            keys[Base + local].Down!(player);
            keys[Base + local].Up!(player);
            ctrl.Up!(player);
        }
        ctrl.Down!(player);
        gun.Forget(player);
        gun.Track(player);
        ctrl.Up!(player);
        if ((casts, alternates, boosts) != (1, 1, 1)) throw new Exception("A chord or re-equip leaked a cast");
    }

    internal static void CheckOverlap()
    {
        foreach (bool temporaryFirst in new[] { false, true })
        {
            var player = new Player();
            var regular = new Display();
            var temporary = new Display();
            bool granted = false;
            int casts = 0, regularPresses = 0, grantPresses = 0;
            const int grantPriority = 101;
            // Model an already-loaded air support lease competing for a temporary role's first key.
            using var air = AbilityKeys.Acquire("air", (_, key, _) =>
            {
                if (key != AbilityKey.Ability1) return false;
                regularPresses++;
                return true;
            }, priority: 100);
            using var lent = AbilityKeys.Acquire("grant", (_, key, _) =>
            {
                if (!granted || AbilityKeys.SlotIndex(key) < 0) return false;
                grantPresses++;
                return true;
            }, priority: grantPriority);
            AbilityStrip RegisterGrant() => AbilityStrip.Register("grant", temporary, (_, layout) =>
            {
                if (!granted) return;
                for (int i = 0; i < 3; i++) layout.Shortcut(i, new("lent"));
            }, priority: grantPriority);
            AbilityStrip RegisterRole() => AbilityStrip.Register("role", regular, (_, layout) =>
            {
                layout.Shortcut(0, new("original"), new("alternate"));
                layout.Worn(Base + 3, new("worn"));
            });
            using var first = temporaryFirst ? RegisterGrant() : RegisterRole();
            using var last = temporaryFirst ? RegisterRole() : RegisterGrant();
            var grant = temporaryFirst ? first : last;
            var role = temporaryFirst ? last : first;
            using var gun = AbilityStrip.RegisterHeldItem("item", new Display(),
                _ => new HeldAbility(new("item")), _ => casts++);
            role.Track(player);
            gun.Track(player);
            granted = true;
            grant.Track(player);
            // The old alternate is shadowed too. Each key is resolved exactly once.
            if (regular.Visible || !temporary.Visible || !temporary.Keys.Order().SequenceEqual([3, 4, 5, 6, Equipment]))
                throw new Exception("Overlapping roles advertised duplicate or inactive bindings");
            var firstKey = KeybindRegistry.Live.Settings[Base + 4];
            firstKey.Down!(player);
            firstKey.Up!(player);
            if ((regularPresses, grantPresses) != (0, 1)) throw new Exception("Higher-priority grant lost the key");
            KeybindRegistry.Live.Settings[Base + Equipment].Down!(player);
            granted = false;
            grant.Forget(player);
            firstKey.Down!(player);
            firstKey.Up!(player);
            if ((regularPresses, grantPresses) != (1, 1)) throw new Exception("Previous handler did not regain its key");
            if (temporary.Visible || !regular.Visible || !regular.Keys.Order().SequenceEqual([3, 4, 5, 7]))
                throw new Exception("Underlying shortcut, modifier and item were not restored");
            KeybindRegistry.Live.Settings[Base + Equipment].Down!(player);
            if (casts != 1) throw new Exception("Spare remained live after the grant ended");
            KeybindRegistry.Live.Settings[Base + 5].Down!(player);
            if (casts != 2) throw new Exception("Item did not return to the free shortcut");
        }
    }

    internal static void CheckInventoryUnload()
    {
        var player = new Player();
        var display = new Display();
        int casts = 0;
        using var gun = AbilityStrip.RegisterHeldItem("gun", display,
            _ => new HeldAbility(new("item")), _ => casts++);
        // Inventory shortcuts also apply to players outside the provider's roster.
        using (AbilityStrip.Register("inventory", new Display(), (_, layout) => layout.Reserve(0)))
        {
            gun.Track(player);
            if (!display.Keys.SequenceEqual([5])) throw new Exception("Inventory did not reserve the first slot");
            LabApi.Events.Handlers.PlayerEvents.ChangedRole?.Invoke(new(null!));
        }
        if (!display.Keys.SequenceEqual([4])) throw new Exception("Item display still uses the old key after unload");
        KeybindRegistry.Live.Settings[Base + 5].Down!(player);
        if (casts != 0) throw new Exception("Old key still activated the item");
        KeybindRegistry.Live.Settings[Base + 4].Down!(player);
        if (casts != 1) throw new Exception("New key did not activate the item");
    }

    private sealed class Display : IAbilityStripDisplay
    {
        public bool Fail, Visible;
        public readonly List<int> Keys = new();
        private readonly List<int> _pending = new();
        public bool IsReady => true;
        public bool RequiresRefresh => true;
        public string KeyToken(Player player, int id, string fallback)
        {
            _pending.Add(id - Base);
            return fallback;
        }
        public void Hide(Player player) => Visible = false;
        public void Show(Player player, string line)
        {
            Keys.Clear();
            Keys.AddRange(_pending);
            _pending.Clear();
            if (Fail) throw new InvalidOperationException("simulated display failure");
            Visible = true;
        }
    }
}
