using System.Collections.Immutable;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Journal;

/// <summary>
/// Who owns each ability card, so the stats can tell when a character's card is played by someone else (a Medical Pack on an ally, a
/// persistent song, a card given to an ally). Taken from the rules export, so it covers every card without a list of special cases.
/// </summary>
/// <param name="Owners">Ability card ID to the class ID of the character it belongs to.</param>
/// <param name="Characters">The playable character classes. A summon is not one, so its actions are never an assist.</param>
public sealed record CardOwnership(ImmutableDictionary<int, string> Owners, ImmutableHashSet<string> Characters)
{
    /// <summary>
    /// A summon class to the character who owns it (see <see cref="SummonOwners"/>): a companion such as the Beast Tyrant's Bear, or a summon
    /// that one class's cards make. A summon draws from its owner's attack modifier deck, so its modifier cards are the owner's. A summon that
    /// several classes can make is not listed.
    /// </summary>
    public ImmutableDictionary<string, string> Companions { get; init; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// The ability cards whose persistent bonus heals (see <see cref="HealingBonus"/>). While one is on the board, heals the game logs with no
    /// card can be its owner's doing.
    /// </summary>
    public ImmutableHashSet<int> HealingBonusCards { get; init; } = [];

    /// <summary>
    /// The ability cards that leave a shield aura for the round (see <see cref="ShieldAura"/>). The game logs the owner's shield only, so a hit
    /// an ally's shield cannot explain is the aura's while one of these has been played this round.
    /// </summary>
    public ImmutableHashSet<int> ShieldAuraCards { get; init; } = [];

    public static CardOwnership Empty { get; } = new(ImmutableDictionary<int, string>.Empty, ImmutableHashSet<string>.Empty);

    public static CardOwnership From(RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new(
            rules.AbilityCards.ToImmutableDictionary(pair => pair.Key, pair => pair.Value.ClassId),
            [.. rules.Classes.Keys])
        {
            Companions = SummonOwners.Of(rules),
            HealingBonusCards = [.. rules.AbilityCards.Values.Where(HealingBonus.Has).Select(card => card.Id)],
            ShieldAuraCards = [.. rules.AbilityCards.Values.Where(ShieldAura.Has).Select(card => card.Id)],
        };
    }
}
