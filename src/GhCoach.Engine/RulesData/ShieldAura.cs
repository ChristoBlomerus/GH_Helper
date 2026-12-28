using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Finds the ability cards that give a shield to everyone around their owner for the round, such as a Flamethrower's bottom: a <c>Shield</c>
/// whose <c>ActiveBonus</c> is an aura (<c>IsAura</c>) that reaches allies. The game logs the shield of the owner alone: who else the aura
/// reaches is worked out when a hit needs it, and no event says, so the stats need the rules to know which cards leave one
/// (docs/phase-4-play-plan.md §4m M3). Only an aura that lasts a round is found: the export has no persistent one.
/// </summary>
public static class ShieldAura
{
    private const string Shield = "Shield";
    private const string Bonus = "ActiveBonus";
    private const string Aura = "IsAura";
    private const string Reach = "AuraFilter";
    private const string Duration = "Duration";
    private const string RoundLong = "Round";
    private const string AllyWord = "Ally";
    private const string SelfWord = "Self";

    public static bool Has(AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return Leaves(card.Top.Raw) || Leaves(card.Bottom.Raw);
    }

    private static bool Leaves(YNode node) => node switch
    {
        YMapping map => IsShieldAura(map) || map.Entries.Any(entry => Leaves(entry.Value)),
        YSequence list => list.Items.Any(Leaves),
        _ => false,
    };

    /// <summary>One ability: a shield, with a bonus that is an aura for the round whose filter reaches someone other than its owner.</summary>
    private static bool IsShieldAura(YMapping ability) =>
        ability[Shield] is not null
        && ability[Bonus] is YMapping bonus
        && IsText(bonus[Aura], "True")
        && IsText(bonus[Duration], RoundLong)
        && ReachesOthers(bonus[Reach]);

    /// <summary>Allies by name, or a filter written as a map (the Beast Tyrant's reaches its summons); a filter of the owner alone reaches no one else.</summary>
    private static bool ReachesOthers(YNode? filter) => filter switch
    {
        YMapping => true,
        YSequence list => list.Items.Any(item => IsText(item, AllyWord)),
        YScalar scalar => !scalar.Value.Trim().Equals(SelfWord, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private static bool IsText(YNode? node, string text) => node is YScalar scalar && scalar.Value.Trim().Equals(text, StringComparison.OrdinalIgnoreCase);
}
