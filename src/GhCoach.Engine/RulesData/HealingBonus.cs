using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Finds the ability cards that leave a persistent bonus which heals. While such a card is on the board the game heals people with no card
/// to point at (a song at the start of each ally's turn, an aura at the end of its owner's), so the stats need the rules to say which active
/// cards can be behind a heal. In the export the heal sits under <c>AddActiveBonus</c> for most cards and under <c>Song</c> for a song, next
/// to the <c>ActiveBonus</c> that makes the ability persistent; a heal elsewhere in the ability is an ordinary one-off heal and doesn't count.
/// </summary>
public static class HealingBonus
{
    private const string Persistent = "ActiveBonus";
    private const string BonusAbility = "AddActiveBonus";
    private const string SongAbility = "Song";
    private const string Heal = "Heal";

    public static bool Has(AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return PersistentlyHeals(card.Top.Raw) || PersistentlyHeals(card.Bottom.Raw);
    }

    private static bool PersistentlyHeals(YNode node) => node switch
    {
        YMapping map => (map[Persistent] is not null && (Contains(map[BonusAbility]) || Contains(map[SongAbility]))) || map.Entries.Any(entry => PersistentlyHeals(entry.Value)),
        YSequence list => list.Items.Any(PersistentlyHeals),
        _ => false,
    };

    private static bool Contains(YNode? node) => node switch
    {
        YMapping map => map[Heal] is not null || map.Entries.Any(entry => Contains(entry.Value)),
        YSequence list => list.Items.Any(Contains),
        _ => false,
    };
}
