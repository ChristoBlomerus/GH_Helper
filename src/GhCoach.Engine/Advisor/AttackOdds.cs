using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// The damage distributions of a question's attacks (<see cref="ModifierDeckOdds.Attack"/>), each worked out once. A search prices thousands
/// of plays against one deck with a handful of attack strengths, and with disadvantage or rolling cards one distribution takes milliseconds.
/// The pairs of a hand are weighed on several threads, which share it.
/// </summary>
internal sealed class AttackOdds
{
    // A deck is told apart by the array behind it, which never changes: two decks of the same cards are only worked out twice.
    private readonly ConcurrentDictionary<(DeckGroup[] Deck, int Strength, AttackAdvantage Advantage), ImmutableSortedDictionary<int, double>> _known = new();

    public ImmutableSortedDictionary<int, double> Of(ImmutableArray<DeckGroup> deck, int strength, AttackAdvantage advantage) =>
        _known.GetOrAdd(
            (ImmutableCollectionsMarshal.AsArray(deck)!, strength, advantage),
            static (key, cards) => ModifierDeckOdds.Attack(cards, key.Strength, key.Advantage).Probabilities,
            deck);
}
