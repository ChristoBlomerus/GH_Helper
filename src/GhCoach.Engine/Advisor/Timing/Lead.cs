using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Timing;

/// <summary>How a monster deck splits around an initiative.</summary>
/// <param name="Below">The cards it may still draw with an initiative below it.</param>
/// <param name="Left">All the cards it may still draw.</param>
public sealed record DeckSplit(int Below, int Left)
{
    /// <summary>The chance the kind acts before a character at that initiative; 0 for an empty deck.</summary>
    public double Chance => Left == 0 ? 0 : (double)Below / Left;
}

/// <summary>An initiative a character may lead with, and how each monster deck with a monster yet to act splits around it.</summary>
/// <param name="Decks">By the kind whose deck it is (its normal variant).</param>
public sealed record Lead(int Initiative, ImmutableSortedDictionary<string, DeckSplit> Decks)
{
    /// <summary>The split of the decks <paramref name="reply"/> forecasts card by card; no decks when it does not say. A card at the lead's initiative comes after it, since players go first on a tie.</summary>
    public static Lead At(int initiative, MonsterReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var decks = (reply.Cards?.Values ?? [])
            .GroupBy(monster => monster.Deck, StringComparer.Ordinal)
            .ToImmutableSortedDictionary(
                deck => deck.Key,
                deck => new DeckSplit(deck.First().Parts.Count(part => part.Initiative < initiative), deck.First().Parts.Length),
                StringComparer.Ordinal);
        return new Lead(initiative, decks);
    }

    /// <summary>
    /// The same for the leads that split every deck's cards the same way, and so give the same monsters before and after: a deck's cards
    /// below a lead are the lowest of them, so how many there are says which.
    /// </summary>
    public string Signature => string.Join(';', Decks.Select(deck => $"{deck.Key}:{deck.Value.Below}/{deck.Value.Left}"));

    /// <summary>The chance the kind whose deck <paramref name="deck"/> is acts before this lead; 0 for one with no deck here.</summary>
    public double ChanceOf(string deck) => Decks.TryGetValue(deck, out var split) ? split.Chance : 0;
}
