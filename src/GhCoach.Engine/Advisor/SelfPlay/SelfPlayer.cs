using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>What one character does at a card choice: two cards, or a rest.</summary>
/// <param name="Lead">The card that sets its initiative; null for a long rest.</param>
internal sealed record CharacterPick(AbilityCard? Lead, AbilityCard? Other)
{
    /// <summary>Take a short rest first and then choose again; the two cards are those it meant to play after it.</summary>
    public bool ShortRests { get; init; }

    /// <summary>The discarded card a long rest loses; the one worth least when null.</summary>
    public AbilityCard? Loses { get; init; }

    public bool LongRests => Lead is null && !ShortRests;

    public static CharacterPick LongRest(AbilityCard? loses = null) => new(null, null) { Loses = loses };
}

/// <summary>
/// One of the players self-play compares (docs/phase-3-party-plan.md §3x, decision 4). What it is given is what a player at the table sees:
/// the board, the cards in the line and the monsters' cards drawn so far. No deck's order is part of it.
/// </summary>
internal interface ISelfPlayer
{
    string Name { get; }

    /// <summary>The time one character's turn may take to search.</summary>
    TimeSpan TurnBudget { get; }

    /// <summary>What each character on the board does in the round, by class id.</summary>
    ImmutableDictionary<string, CharacterPick> Choose(PartyAsk view);

    /// <summary>The turns a character's two cards allow as this player ranks them, best first: it takes the first.</summary>
    RankedTurns Turns(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands);
}

internal static class SelfPlayers
{
    private const int CardsInATurn = 2;

    /// <summary>The characters with cards to choose: those in the line that are on the board.</summary>
    public static IEnumerable<LivePlayer> Seated(PartyAsk view) =>
        view.Players.Where(player => view.Board.Figures.Any(figure => figure.Role == FigureRole.Player && figure.ClassId == player.ClassId));

    /// <summary>A card choice as the advice ranks it, as what the character does; the first cards of the hand when the advice had nothing.</summary>
    public static CharacterPick PickOf(CardChoiceOption? option, LivePlayer player, IReadOnlyDictionary<int, AbilityCard> cards)
    {
        if (option is null)
        {
            return player.HandCards.Length < CardsInATurn
                ? CharacterPick.LongRest()
                : new CharacterPick(cards[player.HandCards[0]], cards[player.HandCards[1]]);
        }
        if (option.Rest is not { } rest)
            return Playing(option.Pair!);
        return rest.Kind == RestKind.Long || rest.Pair is null
            ? CharacterPick.LongRest(rest.Loses)
            : Playing(rest.Pair) with { ShortRests = true };
    }

    private static CharacterPick Playing(CardPair pair) => new(pair.Lead, pair.Lead.Id == pair.First.Id ? pair.Second : pair.First);
}
