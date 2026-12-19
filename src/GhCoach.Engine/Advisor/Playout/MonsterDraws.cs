using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Playout;

/// <summary>
/// The monsters' ability decks a round played forward draws from (docs/phase-3-party-plan.md §3u): each deck with the cards it has left,
/// shared by the normal and elite monsters of a kind. It does not change; drawing gives a new one.
/// </summary>
internal sealed class MonsterDraws
{
    private readonly RulesDatabase _rules;
    private readonly ImmutableDictionary<string, string> _deckOfClass;
    private readonly ImmutableDictionary<string, ImmutableArray<int>> _full;
    private readonly ImmutableDictionary<string, ImmutableArray<int>> _left;

    private MonsterDraws(
        RulesDatabase rules,
        ImmutableDictionary<string, string> deckOfClass,
        ImmutableDictionary<string, ImmutableArray<int>> full,
        ImmutableDictionary<string, ImmutableArray<int>> left)
    {
        (_rules, _deckOfClass, _full, _left) = (rules, deckOfClass, full, left);
    }

    /// <summary>The cards each deck has left, by the class its normal and elite monsters share it under.</summary>
    public ImmutableDictionary<string, ImmutableArray<int>> Left => _left;

    /// <summary>The decks of the enemies on the board, as <paramref name="decks"/> leave them.</summary>
    public static MonsterDraws From(RulesDatabase rules, MonsterDeckTracker decks, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(decks);
        ArgumentNullException.ThrowIfNull(board);

        var deckOfClass = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        var full = ImmutableDictionary.CreateBuilder<string, ImmutableArray<int>>(StringComparer.Ordinal);
        var left = ImmutableDictionary.CreateBuilder<string, ImmutableArray<int>>(StringComparer.Ordinal);
        foreach (var figure in board.Figures.Where(figure => figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2"))
        {
            if (!rules.Monsters.TryGetValue(figure.ClassId, out var monster) || decks.StateOf(figure.ClassId) is not { Remaining.IsEmpty: false } state)
                continue;
            var deck = monster.NonEliteVariantId ?? monster.Id;
            deckOfClass[figure.ClassId] = deck;
            full[deck] = monster.AbilityCardIds;
            left[deck] = state.Remaining;
        }
        return new MonsterDraws(rules, deckOfClass.ToImmutable(), full.ToImmutable(), left.ToImmutable());
    }

    /// <summary>A card for each deck from those it has left, by the class of each monster on the board.</summary>
    public ImmutableDictionary<string, int> Draw(Random dice)
    {
        ArgumentNullException.ThrowIfNull(dice);
        var drawn = _left
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key, pair => pair.Value[dice.Next(pair.Value.Length)], StringComparer.Ordinal);
        return _deckOfClass.ToImmutableDictionary(pair => pair.Key, pair => drawn[pair.Value], StringComparer.Ordinal);
    }

    /// <summary>
    /// The decks after a round that drew <paramref name="cards"/> (by class): each card is out of its deck, and a deck whose card has the
    /// shuffle mark, or that has none left, has all its cards back.
    /// </summary>
    public MonsterDraws After(IReadOnlyDictionary<string, int> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var left = _left.ToBuilder();
        foreach (var (deck, card) in cards
                     .Where(pair => _deckOfClass.ContainsKey(pair.Key))
                     .Select(pair => (Deck: _deckOfClass[pair.Key], Card: pair.Value))
                     .Distinct())
        {
            var rest = left[deck].Remove(card);
            var shuffles = _rules.MonsterCards.TryGetValue(card, out var known) && known.Shuffle;
            left[deck] = shuffles || rest.IsEmpty ? _full[deck] : rest;
        }
        return new MonsterDraws(_rules, _deckOfClass, _full, left.ToImmutable());
    }

    /// <summary>
    /// <paramref name="count"/> draws of a card for every deck, each from all it has left: every plan compared at a card choice is valued on
    /// the same ones, so luck in the draws does not decide between them (§3u, decision 3).
    /// </summary>
    public ImmutableArray<ImmutableDictionary<string, int>> Samples(int count, int seed)
    {
        var dice = new Random(seed);
        return [.. Enumerable.Range(0, count).Select(_ => Draw(dice))];
    }
}
