using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi;

/// <summary>Where one monster ability deck stands.</summary>
/// <param name="Remaining">The cards that may still be drawn: the deck less what was drawn since its last reshuffle. When this round's card is known it is among them.</param>
/// <param name="DrawnThisRound">The card the deck's monsters are playing this round, once one of them has acted; otherwise null.</param>
public sealed record MonsterDeckState(ImmutableArray<int> Remaining, int? DrawnThisRound);

/// <summary>
/// Which cards of each monster ability deck are still to come. The game never shows the next card, but the card a class played each round
/// is in the events, so the cards drawn since the last reshuffle can be taken off its deck. A deck reshuffles at the end of a round in which a
/// card with the shuffle mark was drawn, or the last card was. Normal and elite monsters of a kind share one deck, so a draw by either counts.
/// A journal that starts in the middle of a scenario has no earlier draws, so its decks look fuller than they are until they reshuffle.
/// </summary>
public sealed class MonsterDeckTracker
{
    private const string MonsterCardType = "MonsterAbility";

    /// <summary>
    /// The events that show who plays a card: the ability events, whose actor is the monster performing it. A damage event carries the card of
    /// the attack too, but its actor is the victim (docs/phase-4-play-plan.md §4m M2), so a monster hurt by another class's card, such as a
    /// Living Bones in a Cultist's death attack, would otherwise count as having drawn that card.
    /// </summary>
    private const string AbilityEventPrefix = "SEventAbility";

    private readonly ImmutableDictionary<string, MonsterDeckState> _byClass;

    private MonsterDeckTracker(ImmutableDictionary<string, MonsterDeckState> byClass, int round)
    {
        _byClass = byClass;
        Round = round;
    }

    /// <summary>The round the decks are as of.</summary>
    public int Round { get; }

    /// <summary>The deck a monster class draws from, or null when the rules have no such monster or it has no deck.</summary>
    public MonsterDeckState? StateOf(string classId) => _byClass.GetValueOrDefault(classId);

    /// <summary>
    /// The card a monster's class plays this round: the one drawn, once one of them has acted, else the one the live line shows face up
    /// (docs/phase-3-completion-plan.md §3n); null when neither says. A card face up on a board of another round says nothing of this one,
    /// and does not make the class one that has acted: <see cref="MonsterDeckState.DrawnThisRound"/> still says that.
    /// </summary>
    public int? CardOf(BoardFigure monster, int boardRound)
    {
        ArgumentNullException.ThrowIfNull(monster);
        return StateOf(monster.ClassId)?.DrawnThisRound ?? (boardRound == Round ? monster.Card : null);
    }

    /// <summary>
    /// These decks as a round played forward finds them (docs/phase-3-party-plan.md §3u): <paramref name="drawn"/> names, by class, the card
    /// of each class that has had its turn; every other class has yet to act, whatever the journal says of it.
    /// </summary>
    internal MonsterDeckTracker WithDrawn(IReadOnlyDictionary<string, int> drawn) =>
        new(
            _byClass.ToImmutableDictionary(
                pair => pair.Key,
                pair => pair.Value with { DrawnThisRound = drawn.TryGetValue(pair.Key, out var card) ? card : null },
                StringComparer.Ordinal),
            Round);

    /// <param name="round">The round now under way; its draw, if any, is "this round's".</param>
    public static MonsterDeckTracker From(RulesDatabase rules, IReadOnlyList<JournalEvent> events, int round)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);

        var drawsByDeck = DrawsByDeck(rules, events);
        var states = ImmutableDictionary.CreateBuilder<string, MonsterDeckState>(StringComparer.Ordinal);
        foreach (var monster in rules.Monsters.Values.Where(m => !m.AbilityCardIds.IsDefaultOrEmpty))
        {
            var deckKey = monster.NonEliteVariantId ?? monster.Id;
            drawsByDeck.TryGetValue(deckKey, out var draws);
            states[monster.Id] = StateOf(rules, monster.AbilityCardIds, draws ?? [], round);
        }
        return new MonsterDeckTracker(states.ToImmutable(), round);
    }

    /// <summary>The first card each deck showed in each round, in round order.</summary>
    private static Dictionary<string, SortedDictionary<int, int>> DrawsByDeck(RulesDatabase rules, IReadOnlyList<JournalEvent> events)
    {
        var draws = new Dictionary<string, SortedDictionary<int, int>>(StringComparer.Ordinal);
        foreach (var entry in events)
        {
            if (entry.Kind != JournalKind.Event || entry.Type?.StartsWith(AbilityEventPrefix, StringComparison.Ordinal) != true
                || entry.Str("CardType") != MonsterCardType
                || entry.Str("ActorClassID") is not { Length: > 0 } classId
                || !rules.Monsters.TryGetValue(classId, out var monster))
                continue;

            var deckKey = monster.NonEliteVariantId ?? monster.Id;
            if (!draws.TryGetValue(deckKey, out var byRound))
                draws[deckKey] = byRound = [];
            byRound.TryAdd(entry.Round, entry.Int("CardID"));
        }
        return draws;
    }

    private static MonsterDeckState StateOf(RulesDatabase rules, ImmutableArray<int> deck, SortedDictionary<int, int> draws, int round)
    {
        var drawn = new HashSet<int>();
        foreach (var (_, card) in draws.Where(pair => pair.Key < round))
        {
            drawn.Add(card);
            var shuffles = rules.MonsterCards.TryGetValue(card, out var known) && known.Shuffle;
            if (shuffles || drawn.Count >= deck.Length)
                drawn.Clear();
        }

        int? thisRound = draws.TryGetValue(round, out var current) ? current : null;
        return new MonsterDeckState([.. deck.Where(card => !drawn.Contains(card))], thisRound);
    }
}
