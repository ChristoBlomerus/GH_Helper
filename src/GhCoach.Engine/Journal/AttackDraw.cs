using System.Text.Json;
using System.Text.RegularExpressions;

namespace GhCoach.Engine.Journal;

/// <summary>
/// What an <c>SEventAttackModifier</c> says about the attack value. The event's <c>FinalAttackStrength</c> is already reduced by the
/// target's shield (checked on every attack in the recorded journals: <c>Final = max(0, modified − max(0, shield − pierce))</c>), so
/// the value the modifier cards gave has to be worked back out before it is compared with the deck's odds.
/// </summary>
public static class AttackDraw
{
    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex Multiplier = new(@"x\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Addition = new(@"([+\-−])\s*(\d+)", RegexOptions.Compiled);

    /// <summary>The attack value after the modifier cards and before the target's shield.</summary>
    public static int Modified(JournalEvent attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        var final = Math.Max(0, attack.Int("FinalAttackStrength"));
        var shield = Math.Max(0, attack.Int("TargetActorShield") - Math.Max(0, attack.Int("FinalPierce")));
        if (shield == 0)
            return final;
        if (final > 0)
            return final + shield;

        // The shield took everything, so the event only says the cards gave at most the shield: read the cards themselves, and never
        // claim more than the shield could have hidden.
        return Math.Min(FromCards(attack), shield);
    }

    /// <summary>(base + every addition) × every multiplier, never below 0. Cards with no number (a blank rolling card) add nothing.</summary>
    private static int FromCards(JournalEvent attack)
    {
        var additions = 0;
        var multiplier = 1;
        if (attack.Data.ValueKind == JsonValueKind.Object && attack.Data.TryGetProperty("UsedAttackModifierStrings", out var used) && used.ValueKind == JsonValueKind.Array)
        {
            foreach (var card in used.EnumerateArray())
            {
                if (card.ValueKind != JsonValueKind.String)
                    continue;
                var text = Tags.Replace(card.GetString() ?? "", "");
                if (Multiplier.Match(text) is { Success: true } times && int.TryParse(times.Groups[1].Value, out var factor))
                    multiplier *= factor;
                else if (Addition.Match(text) is { Success: true } plus && int.TryParse(plus.Groups[2].Value, out var amount))
                    additions += plus.Groups[1].Value == "+" ? amount : -amount;
            }
        }
        return Math.Max(0, (attack.Int("PreModifierAttackStrength") + additions) * multiplier);
    }
}
