using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>What another of your characters can get from one element (docs/phase-3-completion-plan.md §3o).</summary>
/// <param name="ClassId">The character who gets it.</param>
/// <param name="Health">What it is worth, in health: the whole bonus this round, half of it next round.</param>
/// <param name="NextRound">It is used next round.</param>
public sealed record ElementUse(string ClassId, double Health, bool NextRound);

/// <summary>What a turn does to an element another character would use.</summary>
public enum ElementNoteKind
{
    /// <summary>The turn leaves it there for them.</summary>
    Infused,

    /// <summary>The turn uses up what they would have used.</summary>
    Taken,

    /// <summary>The turn could have used it and keeps it for them.</summary>
    Left,
}

/// <summary>An element the turn leaves or takes, and the character it matters to (§3o, E6).</summary>
/// <param name="Health">What it is worth to them, in health: the whole bonus this round, half of it next round.</param>
/// <param name="NextRound">They would use it next round.</param>
public sealed record ElementNote(ElementNoteKind Kind, string Element, string ClassId, double Health, bool NextRound);

/// <summary>
/// What the elements left on the board are worth to your other characters (§3o, decision 3): for each element, the best bonus one of them
/// can get by using it. This round that is a character yet to act after you, from the two cards they chose, at the whole bonus. Next round
/// it is half the best bonus among the cards a character holds, if the element is still there then. One use takes an element up, so only
/// the best counts, not the sum.
/// </summary>
/// <remarks>
/// A bonus is worth what the half is worth in health with it less without (<see cref="CardValues.HealthOf"/>), so one that only adds a
/// condition, a target, range or a pierce counts nothing. A consume of two elements, or of any element, is not counted; no card of the
/// party's classes has one.
/// </remarks>
internal sealed class ElementWorth
{
    private const double NextRoundShare = 0.5;
    private const int CardsInATurn = 2;
    private const string StunCondition = "Stun";

    private readonly ImmutableDictionary<string, ElementUse> _now;
    private readonly ImmutableDictionary<string, ElementUse> _next;

    private ElementWorth(ImmutableDictionary<string, ElementUse> now, ImmutableDictionary<string, ElementUse> next)
    {
        _now = now;
        _next = next;
    }

    /// <summary>No one else to use an element.</summary>
    public static ElementWorth None { get; } = new(ImmutableDictionary<string, ElementUse>.Empty, ImmutableDictionary<string, ElementUse>.Empty);

    /// <summary>What the characters other than <paramref name="actor"/> who are on the board can get from each element.</summary>
    /// <param name="initiative">The initiative you act at; null while the cards are chosen, when no one's cards for this round are known.</param>
    /// <param name="deckOf">The cards a character's next draw comes from, by class id.</param>
    public static ElementWorth Of(
        IReadOnlyDictionary<int, AbilityCard> cards,
        IEnumerable<LivePlayer> players,
        LiveBoard board,
        string actor,
        int? initiative,
        Func<string, ImmutableArray<DeckGroup>> deckOf)
    {
        var now = new Dictionary<string, ElementUse>(StringComparer.Ordinal);
        var next = new Dictionary<string, ElementUse>(StringComparer.Ordinal);
        foreach (var player in players.Where(player => player.ClassId != actor))
        {
            if (board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == player.ClassId) is not { } figure)
                continue;

            var deck = new Lazy<ImmutableArray<DeckGroup>>(() => deckOf(player.ClassId));
            if (initiative is { } mine && !figure.Has(StunCondition) && ActsAfter(cards, player, mine))
                Take(now, player.ClassId, Bonuses(cards, player.RoundCards, deck), 1, nextRound: false);
            // The cards its hand may hold; a hidden character's are the candidates, each as likely to be in hand as its hand is large (§4d D3).
            var held = KnownDeck.InHand(cards, player, KnownDeck.LevelOf(board, player.ClassId));
            Take(next, player.ClassId, Bonuses(cards, [.. held.Select(card => card.Id)], deck), NextRoundShare * KnownDeck.ChanceInHand(player, held.Length), nextRound: true);
        }
        return now.Count == 0 && next.Count == 0
            ? None
            : new ElementWorth(now.ToImmutableDictionary(StringComparer.Ordinal), next.ToImmutableDictionary(StringComparer.Ordinal));
    }

    /// <summary>The use one element is worth most to, on a board as your turn leaves it; null when no one would use it.</summary>
    public ElementUse? BestUse(string element, ElementBoard board)
    {
        var after = board.EndTurn();
        var thisRound = after.IsAvailable(element) ? _now.GetValueOrDefault(element) : null;
        var nextRound = after.EndRound().IsAvailable(element) ? _next.GetValueOrDefault(element) : null;
        return (thisRound?.Health ?? 0) >= (nextRound?.Health ?? 0) ? thisRound ?? nextRound : nextRound;
    }

    /// <summary>What the elements on a board are worth to the others, this round and next; one your turn infuses counts as there.</summary>
    public (double Now, double Later) On(ElementBoard board)
    {
        double now = 0, later = 0;
        if (ReferenceEquals(this, None))
            return (now, later);

        foreach (var element in ElementBoard.Names)
        {
            if (BestUse(element, board) is not { } use)
                continue;
            if (use.NextRound)
                later += use.Health;
            else
                now += use.Health;
        }
        return (now, later);
    }

    /// <summary>What going from one element board to another gives the others, or takes from them, this round and next.</summary>
    public (double Now, double Later) Change(ElementBoard from, ElementBoard to)
    {
        if (from == to)
            return (0, 0);

        var (before, after) = (On(from), On(to));
        return (after.Now - before.Now, after.Later - before.Later);
    }

    /// <summary>What the turn's halves did to the elements others would use, one note for each element it matters for.</summary>
    /// <param name="start">The elements the turn started with.</param>
    /// <param name="end">The elements it leaves.</param>
    public ImmutableArray<ElementNote> Notes(ElementBoard start, ElementBoard end, ImmutableArray<TurnHalf> halves)
    {
        if (ReferenceEquals(this, None))
            return [];

        var notes = ImmutableArray.CreateBuilder<ElementNote>();
        foreach (var element in ElementBoard.Names)
        {
            var before = BestUse(element, start);
            var after = BestUse(element, end);
            var infused = halves.Any(half => half.Value.Infused.Contains(element));
            var used = halves.Any(half => half.Value.Consumed?.Elements.Contains(element) == true);
            if (infused && after is not null && after.Health > (before?.Health ?? 0))
                notes.Add(Note(ElementNoteKind.Infused, element, after, after.Health));
            else if (used && before is not null && before.Health > (after?.Health ?? 0))
                notes.Add(Note(ElementNoteKind.Taken, element, before, before.Health - (after?.Health ?? 0)));
            else if (!used && after is not null && halves.Any(half => half.CouldUse.Contains(element)))
                notes.Add(Note(ElementNoteKind.Left, element, after, after.Health));
        }
        return notes.ToImmutable();
    }

    private static ElementNote Note(ElementNoteKind kind, string element, ElementUse use, double health) =>
        new(kind, element, use.ClassId, health, use.NextRound);

    /// <summary>Whether the character still has both cards of this round to play, at your initiative or later.</summary>
    private static bool ActsAfter(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, int initiative) =>
        !player.LongResting
        && player.RoundCards.Length == CardsInATurn
        && (cards.TryGetValue(player.RoundCards[0], out var lead) ? lead.Initiative : FigureInitiative.Last) >= initiative;

    /// <summary>The bonus of each consume of one element on either half of these cards, in health.</summary>
    private static IEnumerable<(string Element, double Health)> Bonuses(
        IReadOnlyDictionary<int, AbilityCard> cards, ImmutableArray<int> ids, Lazy<ImmutableArray<DeckGroup>> deck)
    {
        foreach (var id in ids)
        {
            if (!cards.TryGetValue(id, out var card))
                continue;
            foreach (var half in new[] { card.Top, card.Bottom })
            {
                foreach (var consume in half.Consumes)
                {
                    if (consume.Elements is not [var element] || element == ElementBoard.Any)
                        continue;
                    var printed = CardEffects.Of(half);
                    var bonus = CardValues.HealthOf(ConsumedEffects.Apply(printed, consume).Effects, deck.Value) - CardValues.HealthOf(printed, deck.Value);
                    if (bonus > 0)
                        yield return (element, bonus);
                }
            }
        }
    }

    private static void Take(
        Dictionary<string, ElementUse> best, string classId, IEnumerable<(string Element, double Health)> bonuses, double share, bool nextRound)
    {
        foreach (var (element, health) in bonuses)
        {
            if (!best.TryGetValue(element, out var kept) || health * share > kept.Health)
                best[element] = new ElementUse(classId, health * share, nextRound);
        }
    }
}
