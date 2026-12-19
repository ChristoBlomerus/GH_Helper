using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>A figure's usual attack, for what a Bless, a Curse or a Strengthen on it is worth (docs/phase-3-completion-plan.md §3q).</summary>
/// <param name="Strength">The median of the attacks it can make; 0 when it has none, which makes all three worth nothing.</param>
/// <param name="Drawn">What that attack is expected to do with its modifier deck as it stands.</param>
/// <param name="WithAdvantage">The same with advantage.</param>
internal readonly record struct AttackProfile(int Strength, double Drawn, double WithAdvantage)
{
    /// <summary>A ×2 card in place of the mean one.</summary>
    public double Bless => Strength > 0 ? (2 * Strength) - Drawn : 0;

    /// <summary>A ×0 card in place of the mean one: as much as a Bless gives a like figure.</summary>
    public double Curse => -Drawn;

    /// <summary>Advantage on one attack.</summary>
    public double Strengthen => WithAdvantage - Drawn;

    /// <summary>How many attacks the figure makes in a turn, as far as its cards say (§3q's songs).</summary>
    public double PerTurn { get; init; }
}

/// <summary>What a Bless, a Curse or a Strengthen a turn puts on a figure of your side is worth on its next attack.</summary>
public sealed record AllyNote(string ClassId, FigureRole Role, string Condition, double Worth);

/// <summary>Each party figure's usual attack, read once per question.</summary>
internal static class AllyAttacks
{
    private const string Attack = "Attack";

    /// <summary>
    /// A character's attacks are those on the cards in its hand and chosen for the round, a summon's is its own, with its owner's deck. A
    /// character whose cards are hidden goes by the cards of its class that its hand may hold (<see cref="KnownDeck"/>, §4d D3).
    /// </summary>
    /// <param name="board">Says each character's level, which reaches the cards of a hidden character's class; level 1 when left out.</param>
    public static Func<BoardFigure, AttackProfile> Of(
        IReadOnlyDictionary<int, AbilityCard> cards,
        IReadOnlyList<LivePlayer> players,
        CommandRules commands,
        Func<string, ImmutableArray<DeckGroup>> deckOf,
        LiveBoard? board = null)
    {
        var held = players.ToDictionary(
            player => player.ClassId,
            player => KnownDeck.Held(cards, player, KnownDeck.LevelOf(board, player.ClassId)),
            StringComparer.Ordinal);
        var characters = held.ToDictionary(
            entry => entry.Key,
            entry => Median(entry.Value
                .SelectMany(card => new[] { card.Top, card.Bottom })
                .SelectMany(half => CardEffects.Leaves(CardEffects.Of(half)))
                .Where(effect => effect.Type == Attack && effect.Amount > 0)
                .Select(effect => effect.Amount)),
            StringComparer.Ordinal);
        var perTurn = players.ToDictionary(player => player.ClassId, player => PerTurn(cards, player, held[player.ClassId]), StringComparer.Ordinal);
        return figure =>
        {
            var summoned = figure.Role == FigureRole.HeroSummon;
            var owner = summoned ? commands.Owners.GetValueOrDefault(figure.ClassId) : figure.ClassId;
            var strength = summoned
                ? commands.Summons.TryGetValue(figure.ClassId, out var summon) ? summon.Attack : 0
                : characters.GetValueOrDefault(figure.ClassId);
            var attacks = summoned ? strength > 0 ? 1 : 0 : perTurn.GetValueOrDefault(figure.ClassId);
            return Profile(strength, owner is null ? [] : deckOf(owner)) with { PerTurn = attacks };
        };
    }

    /// <summary>
    /// With two cards chosen for the round, the most attacks a top of one and a bottom of the other make; else one a turn for a character
    /// with an attack on a card in hand.
    /// </summary>
    private static double PerTurn(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, ImmutableArray<AbilityCard> held)
    {
        static int On(CardHalf half) => CardEffects.Leaves(CardEffects.Of(half)).Count(effect => effect.Type == Attack && effect.Amount > 0);

        var chosen = player.RoundCards.Where(cards.ContainsKey).Select(id => cards[id]).ToList();
        if (chosen.Count == 2)
            return Math.Max(On(chosen[0].Top) + On(chosen[1].Bottom), On(chosen[1].Top) + On(chosen[0].Bottom));

        return held.Any(card => On(card.Top) + On(card.Bottom) > 0) ? 1 : 0;
    }

    /// <summary>
    /// What the Bless, the curses and the Strengthen a play puts on your own side are worth: each on the figure's usual attack, when it
    /// still has one to make (a round after this one, or its turn still to come). The acting figure's own Strengthen is not counted here:
    /// the turn's attacks after it are priced with it.
    /// </summary>
    public static double Worth(TurnState state, IEnumerable<ConditionPut> puts) => puts.Where(put => put.OnParty).Sum(put => Worth(state, put));

    /// <summary>Each Bless, Curse and Strengthen of <see cref="Worth(TurnState, IEnumerable{ConditionPut})"/> that is worth something, for the words.</summary>
    public static ImmutableArray<AllyNote> Notes(TurnState state, IEnumerable<ConditionPut> puts) =>
    [
        .. puts.Where(put => put.OnParty)
            .Select(put => new AllyNote(state.Live.Figures[put.Figure].ClassId, state.Live.Figures[put.Figure].Role, put.Condition, Worth(state, put)))
            .Where(note => note.Worth != 0),
    ];

    private static double Worth(TurnState state, ConditionPut put)
    {
        if (put.Condition is not (CardConditions.Bless or CardConditions.Curse or CardConditions.Strengthen)
            || (put.Figure == state.ActorIndex && put.Condition == CardConditions.Strengthen))
        {
            return 0;
        }

        var figure = state.Live.Figures[put.Figure];
        var selecting = state.Live.Phase == ScenarioSegmenter.CardSelection;
        if (state.Stamina.RoundsNeeded < 1 && !SongPricing.TurnToCome(figure, state, state.Songs, selecting))
            return 0;

        var attack = state.AttackOf(figure);
        return put.Condition switch
        {
            CardConditions.Bless => attack.Bless,
            CardConditions.Curse => attack.Curse,
            _ => attack.Strengthen,
        };
    }

    /// <summary>The attack of a strength with a deck, printed as it is when the deck is not known.</summary>
    public static AttackProfile Profile(int strength, ImmutableArray<DeckGroup> deck) =>
        strength <= 0 ? default
        : deck.IsDefaultOrEmpty ? new AttackProfile(strength, strength, strength)
        : new AttackProfile(
            strength,
            ModifierDeckOdds.Attack(deck, strength, AttackAdvantage.None).Expected,
            ModifierDeckOdds.Attack(deck, strength, AttackAdvantage.Advantage).Expected);

    /// <summary>The lower of the two middle attacks when their number is even, as an attack is a whole number.</summary>
    private static int Median(IEnumerable<int> strengths)
    {
        var sorted = strengths.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[(sorted.Count - 1) / 2];
    }
}
