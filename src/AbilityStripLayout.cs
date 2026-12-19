using System;
using System.Collections.Generic;
using System.Text;

namespace ServerKeybinds;

/// <summary>Short, localised text for one action. Ready labels are omitted when equipment is visible.</summary>
public readonly struct StripAction
{
    public StripAction(string name, string? state = null, bool positive = false, bool ready = false)
    {
        Name = name;
        State = state;
        Positive = positive;
        Ready = ready;
    }

    public string Name { get; }
    public string? State { get; }
    public bool Positive { get; }
    public bool Ready { get; }
}

/// <summary>One frame of a player's strip. Contribute fixed controls during the callback only.
/// The shared item allocator runs after every fixed provider, independently of registration order.</summary>
public sealed class AbilityStripLayout
{
    internal const int SpareLocal = 12;
    private const string Gold = "#FFD54A";
    private const string Muted = "#90A4AE";
    // The 14.x hint fonts lack a mouse glyph. Two semicircles form an 18px oval. The narrower
    // button inherits the key colour. Swapping the two advances moves it 4px left or right of
    // centre while keeping the palm, button divider and following text in the same place.
    private const string MouseTop = "<size=24><scale=0.75><#43546B>◓</color></scale>";
    private const string MouseButton = "<size=22><scale=0.36>◓</scale></size>";
    private const string MousePalm = "<scale=0.75><#C0D0E1>◒</color><space=-16.5><#182538><size=20>┸</size></color></scale></size><space=3>";
    private const string PrimaryIcon = MouseTop + "<space=-17>" + MouseButton + "<space=-9>" + MousePalm;
    private const string SecondaryIcon = MouseTop + "<space=-9>" + MouseButton + "<space=-17>" + MousePalm;


    private readonly List<(int Id, StripAction Action, StripAction Alternate)> _fixed = new();
    private readonly List<(int Id, StripAction Action)> _equipment = new();
    private int _occupied;
    private int _modified;
    private bool _alternateLayer;

    internal AbilityStripLayout() { }

    /// <summary>Reserve a shortcut that is routed elsewhere, including its modified form.</summary>
    public void Reserve(int slot)
    {
        CheckSlot(slot);
        _occupied |= 1 << slot;
        _modified |= 1 << slot;
    }

    /// <summary>A fixed role or inventory shortcut, numbered from zero. Reserve hidden alternate inputs too.</summary>
    public void Shortcut(int slot, StripAction action, StripAction alternate = default, bool reserveModifier = false)
    {
        CheckSlot(slot);
        _occupied |= 1 << slot;
        if (!string.IsNullOrEmpty(alternate.Name)) _alternateLayer = true;
        if (reserveModifier || !string.IsNullOrEmpty(alternate.Name)) _modified |= 1 << slot;
        _fixed.Add((AbilityKeys.FirstSlotId + slot, action, alternate));
    }

    private static void CheckSlot(int slot)
    {
        if ((uint)slot >= AbilityKeys.SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
    }

    public void Passive(StripAction action) => _fixed.Add((0, action, default));
    public void Worn(int settingId, StripAction action) => _fixed.Add((settingId, action, default));

    /// <summary>Only for an item whose existing input handler owns Primary or Secondary Use.</summary>
    public void Use(StripAction primary, StripAction? secondary = null)
    {
        _equipment.Add((AbilityKeys.PrimaryUseId, primary));
        if (secondary.HasValue) _equipment.Add((AbilityKeys.SecondaryUseId, secondary.Value));
    }

    // A gun keeps native fire and aim. Its extra action gets the first free unmodified shortcut,
    // then a free modifier combination, then the shared spare when all six are taken.
    internal int ItemSetting { get; private set; }
    internal bool ItemModified { get; private set; }
    internal bool HasContent => _fixed.Count + _equipment.Count > 0;

    internal void AddItem(StripAction action, bool hasControl)
    {
        if (hasControl)
        {
            int slot = FreeSlot(_occupied);
            if (slot < 0)
            {
                slot = FreeSlot(_modified);
                ItemModified = slot >= 0;
            }
            ItemSetting = slot < 0 ? AbilityKeys.BlockSettingId(SpareLocal) : AbilityKeys.FirstSlotId + slot;
        }
        _equipment.Add((ItemSetting, action));
    }

    private static int FreeSlot(int mask)
    {
        for (int i = 0; i < AbilityKeys.SlotCount; i++)
            if ((mask & (1 << i)) == 0) return i;
        return -1;
    }

    internal bool Matches(int id, bool modified) => id != 0 && ItemSetting == id && (!ItemModified || modified);

    internal string Compose(Func<int, string, string> key, bool held)
    {
        if (!HasContent) return string.Empty;
        bool compact = _equipment.Count > 0;
        bool alternate = held && _alternateLayer;
        string modifier = _alternateLayer || ItemModified ? key(AbilityKeys.ModifierId, "[修饰键]") : "";
        var line = new StringBuilder("<size=20>");
        if (!compact) Colour(line, Muted, "技能：");
        if (alternate) Colour(line, Gold, modifier + "+ ");
        bool any = false;
        foreach (var entry in _fixed)
        {
            if (alternate && string.IsNullOrEmpty(entry.Alternate.Name)) continue;
            if (any) line.Append(compact ? "   " : "     ");
            if (entry.Id != 0) Colour(line, Gold, key(entry.Id, Fallback(entry.Id)) + " ");
            WriteAction(line, alternate ? entry.Alternate : entry.Action, compact);
            any = true;
        }

        if (_alternateLayer && !held)
        {
            Colour(line, Muted, "     按住 ");
            Colour(line, Gold, modifier);
            Colour(line, Muted, " 切换");
        }

        if (compact && any) Colour(line, Muted, "    |    ");
        for (int i = 0; i < _equipment.Count; i++)
        {
            var (id, action) = _equipment[i];
            if (i > 0) line.Append("   ");
            if (id != 0)
            {
                string label;
                if (!held && id == AbilityKeys.PrimaryUseId) label = PrimaryIcon;
                else if (!held && id == AbilityKeys.SecondaryUseId) label = SecondaryIcon;
                else label = key(id, Fallback(id));
                if (ItemModified && id == ItemSetting) label = modifier + "+" + label;
                Colour(line, Gold, label + " ");
            }
            WriteAction(line, action, compact);
        }
        return line.Append("</size>").ToString();
    }

    private static string Fallback(int id)
    {
        if (id == AbilityKeys.PrimaryUseId) return "[主要使用]";
        if (id == AbilityKeys.SecondaryUseId) return "[次要使用]";
        int slot = id - AbilityKeys.FirstSlotId;
        return (uint)slot < AbilityKeys.SlotCount ? $"[技能{slot + 1}]" : "[未绑定]";
    }

    private static void WriteAction(StringBuilder line, StripAction action, bool compact)
    {
        line.Append(action.Name);
        if (!string.IsNullOrEmpty(action.State) && !(compact && action.Ready))
            Colour(line, action.Positive ? "#7CFC9A" : Muted, " " + action.State);
    }

    private static void Colour(StringBuilder line, string colour, string text) =>
        line.Append("<color=").Append(colour).Append('>').Append(text).Append("</color>");
}
