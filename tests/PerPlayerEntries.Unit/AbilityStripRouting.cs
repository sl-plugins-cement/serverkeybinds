using ServerKeybinds;

internal static class AbilityStripRouting
{
    internal static void Check()
    {
        // Check which presses reach the item. The client walkthrough covers the HUD.
        static void ExpectItemKey(AbilityStripLayout layout, int? expected)
        {
            foreach (int key in new[] { 0, 101, 102, 104, 105, 106, 107, 112 })
            {
                if (layout.Matches(key) != (expected == key))
                    throw new Exception($"Incorrect routing for setting {key}, expected item key {expected?.ToString() ?? "none"}");
            }
        }

        var gun = new StripAction("嗜血");
        var role = new StripAction("区域");

        var free = new AbilityStripLayout();
        free.AddItem(gun, true);
        ExpectItemKey(free, 104);

        var reserved = new AbilityStripLayout();
        reserved.Reserve(0);
        reserved.AddItem(gun, true);
        ExpectItemKey(reserved, 105);

        // Even when the third slot is free, neither native drop nor the modifier is safe.
        var occupied = new AbilityStripLayout();
        occupied.Shortcut(0, role, new StripAction("抄写"));
        occupied.Shortcut(1, new StripAction("翻页"));
        occupied.AddItem(gun, true);
        ExpectItemKey(occupied, 112);

        var passive = new AbilityStripLayout();
        passive.AddItem(new StripAction("活铠"), false);
        ExpectItemKey(passive, null);
    }
}

// Nonzero offset catches accidental use of local numbers during input routing.
namespace ServerKeybinds
{
    internal static class AbilityKeys
    {
        public const int SlotCount = 3, FirstSlotId = 104, ModifierId = 107, PrimaryUseId = 101, SecondaryUseId = 102;
        public static int BlockSettingId(int local) => 100 + local;
    }
}
