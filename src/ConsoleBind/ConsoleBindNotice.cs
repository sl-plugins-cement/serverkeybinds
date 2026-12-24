using System;
using LabApi.Features.Wrappers;

namespace ServerKeybinds;

/// <summary>
/// TEMPORARY (15.0 beta): the "use .binds" reminder. PlayerUI builds on this library, so it is PlayerUI that supplies
/// <see cref="Show"/>. Without it only the console line goes out.
/// </summary>
public static class ConsoleBindNotice
{
    internal const float DurationSeconds = 15f;

    // Onboarding: plain readouts that name the control and what to type.
    internal const string Text =
        "<color=#FFCB6B><b>主要 / 次要使用：双击潜行 / 冲刺，第二下可按住</b></color>\n" +
        "<color=#EAF6FF>按 ~ 输入 .kb p（主要）或 .kb s（次要） · 更多 <color=#FFCB6B><b>.binds</b></color>\n" +
        "技能硬币无需绑定：左键主要，潜行（默认 C）+ 左键次要</color>";

    /// <summary>Shows rich text to a player for some seconds, and says whether it could.</summary>
    public static Func<Player, string, float, bool>? Show { get; set; }

    internal static bool TryShow(Player player) => Show?.Invoke(player, Text, DurationSeconds) == true;
}
