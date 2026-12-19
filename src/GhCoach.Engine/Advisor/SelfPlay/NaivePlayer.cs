using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>
/// The fixed naive player the advisor has to beat (docs/phase-3-party-plan.md §3x, decision 4). It scores a play by the damage it deals and
/// the healing it does this turn and by nothing else: no damage still to come, no next round, no prices. It picks each half in turn, takes
/// the pair whose turn scores most, leads with its lower initiative, and long rests when its hand has fewer than two cards. Of plays that
/// score the same it takes the one that ends nearest an enemy, so that it closes on them rather than standing where it is.
/// </summary>
internal sealed class NaivePlayer : ISelfPlayer
{
    private const int CardsInATurn = 2;
    private const int ScoreDigits = 9;

    public string Name => "greedy";

    /// <summary>It weighs every turn and asks no forecast, so no limit applies.</summary>
    public TimeSpan TurnBudget => TimeSpan.MaxValue;

    public ImmutableDictionary<string, CharacterPick> Choose(PartyAsk view)
    {
        var commands = CommandRules.From(view.Rules);
        var map = PlacedTraps.Complete(view.Map, view.Before, view.Rules);
        var picks = ImmutableDictionary.CreateBuilder<string, CharacterPick>(StringComparer.Ordinal);
        foreach (var player in SelfPlayers.Seated(view))
        {
            var hand = player.HandCards.Select(id => view.Rules.AbilityCards[id]).ToList();
            if (hand.Count < CardsInATurn)
            {
                picks[player.ClassId] = CharacterPick.LongRest();
                continue;
            }

            var actor = view.Board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == player.ClassId);
            var deck = TurnAdvisor.DeckOf(view.Rules, view.Players, player.ClassId);
            var best = CardSelection.PairsOf(hand)
                .Select(pair => pair.Second.Initiative < pair.First.Initiative ? (Lead: pair.Second, Other: pair.First) : (Lead: pair.First, Other: pair.Second))
                .Select(pair => (pair.Lead, pair.Other, Score: Turns(StartOf(view, map, actor, pair.Lead.Initiative, commands, deck), pair.Lead, pair.Other, deck, Nothing, TurnBudget, commands).Options[0].Score))
                .OrderByDescending(found => Math.Round(found.Score, ScoreDigits))
                .ThenBy(found => found.Lead.Initiative)
                .ThenBy(found => found.Lead.Id)
                .ThenBy(found => found.Other.Id)
                .First();
            picks[player.ClassId] = new CharacterPick(best.Lead, best.Other);
        }
        return picks.ToImmutable();
    }

    public RankedTurns Turns(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands)
    {
        // Nothing is coming for this player, whatever the monsters would do: it does not look.
        var nobody = new GreedyTurn.ExposureCache(Nothing);
        var plain = start.WithAhead(RoundAhead.None).WithStamina(StaminaPrice.Free);
        var options = GreedyTurn.Plans(first, second).Select(slots => Play(plain, slots, deck, nobody, commands)).ToList();
        return new RankedTurns([.. GreedyTurn.BestFirst(options, option => option)], options.Count, options.Count);
    }

    private static TurnOption Play(TurnState start, GreedyTurn.Slot[] slots, ImmutableArray<DeckGroup> deck, GreedyTurn.ExposureCache nobody, CommandRules? commands)
    {
        var state = start;
        var played = ImmutableArray.CreateBuilder<TurnHalf>();
        var shields = start.OpeningShields;
        foreach (var slot in slots)
        {
            var (play, value) = Most(state, ElementPlays.Of(state, slot, deck));
            var reached = GreedyTurn.Advance(state, slot, play, value, shields, deck, nobody, commands);
            played.Add(reached.Half);
            (state, shields) = (reached.State, reached.Shields);
        }
        var option = GreedyTurn.Finish(played.ToImmutable(), state, shields, nobody, commands);
        return option with { Score = option.Damage + option.Healing };
    }

    private static (Play Play, PlayValue Value) Most(TurnState state, IEnumerable<(Play Play, PlayValue Value)> plays)
    {
        var fromFoes = GreedyTurn.FarFromFoes(state);
        return plays
            .OrderByDescending(found => Math.Round(found.Value.Damage + found.Value.Healing, ScoreDigits))
            .ThenBy(found => fromFoes(found.Play.EndHex))
            .ThenBy(found => found.Value.Used.Length)
            .First();
    }

    private static MonsterReply Nothing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>The turn of the character at <paramref name="actor"/> on the board of the card choice, its summons having had theirs.</summary>
    private static TurnState StartOf(PartyAsk view, BoardMap map, int actor, int initiative, CommandRules commands, ImmutableArray<DeckGroup> deck)
    {
        var state = TurnAdvisor.WithLasting(
            TurnState.For(map, view.Board, actor), view.Rules, view.Players, commands, Nothing, null, view.Before, view.Round, stamina: StaminaPrice.Free, initiative: initiative);
        return OpeningSummons.Play(state, OpeningSummons.BeforeChoice(state, commands), commands, deck, new GreedyTurn.ExposureCache(Nothing));
    }
}
