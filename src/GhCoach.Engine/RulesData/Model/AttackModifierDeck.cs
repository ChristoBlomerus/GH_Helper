using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>One line of a deck list: a modifier card and how many copies.</summary>
public sealed record DeckEntry(string CardName, int Count);

/// <summary>A starting attack modifier deck (<c>Parser: AttackModifierDeck</c>).</summary>
/// <param name="IsReducedRandomness">The variant where null and crit are replaced by −2 and +2 shuffle cards.</param>
public sealed record AttackModifierDeck(string Name, bool IsMonsterDeck, bool IsReducedRandomness, ImmutableArray<DeckEntry> Cards)
{
    public int CardCount => Cards.Sum(entry => entry.Count);
}
