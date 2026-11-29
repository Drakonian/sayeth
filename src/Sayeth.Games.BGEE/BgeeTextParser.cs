using System.Text.RegularExpressions;

namespace Sayeth.Games.BGEE;

/// <summary>Filters combat, casting, and status messages out of the dialog stream.</summary>
public static partial class BgeeTextParser
{
    // Combat/mechanical patterns to filter
    [GeneratedRegex(@"has died|damage|attack|THAC0|saving throw|experience|gold piece|Spell disrupted|Rest.*interrupted|Resting|You must be|You cannot|Pickpocket|Disarmed trap|Detected trap|Acquired Item", RegexOptions.IgnoreCase)]
    private static partial Regex CombatLineRegex();

    // Casting/status log format: "Cure Light Wounds : Drakonian" — a short
    // phrase without sentence punctuation, then " : ", then the target
    [GeneratedRegex(@"^[^.!?]{1,40} : \S")]
    private static partial Regex MechanicalColonRegex();

    /// <summary>Combat, casting, and status messages that shouldn't be spoken.</summary>
    public static bool IsMechanicalLine(string speaker, string text)
    {
        if (MechanicalColonRegex().IsMatch(text)) return true;

        // Combat-log lines are terse; long punctuated prose mentioning
        // "attack" or "THAC0" is real dialogue (e.g. the tutor explaining
        // combat mechanics) and must be spoken
        if (text.Length >= 60) return false;

        var full = string.IsNullOrEmpty(speaker) ? text : $"{speaker}: {text}";
        return CombatLineRegex().IsMatch(full);
    }
}
