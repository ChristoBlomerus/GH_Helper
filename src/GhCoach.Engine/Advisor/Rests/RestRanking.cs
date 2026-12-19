using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Rests;

/// <summary>What the rests of a card choice are judged from (§3r).</summary>
/// <param name="Cases">The starts of a lead at an initiative, as the pairs are weighed (<see cref="LeadStarts.AtChoice"/>).</param>
/// <param name="Stamina">The price the pairs of the hand are charged with, which says what a round is worth and how many are needed.</param>
internal sealed record RestQuestion(
    Func<int, ImmutableArray<LeadStart>> Cases,
    ImmutableArray<AbilityCard> Hand,
    ImmutableArray<AbilityCard> Discard,
    LivePlayer Player,
    RulesDatabase Rules,
    ImmutableArray<DeckGroup> Deck,
    CommandRules Commands,
    StaminaPrice Stamina)
{
    /// <summary>Finds the turns of the pairs a short rest opens; <see cref="TurnSearch"/>'s when left out.</summary>
    public TurnSearcher? Search { get; init; }
}

/// <summary>
/// The rests of a card choice, scored as a pair is, so that they can be ranked beside the pairs (docs/phase-3-completion-plan.md §3r).
/// </summary>
/// <remarks>
/// A <b>long rest</b> is a turn at initiative 99 that plays no card: the monsters all act first, it heals 2 or cures Poison, brings spent items
/// back (each worth what keeping it is worth, §3p) and loses the discarded card worth least. A <b>short rest</b> is a pair chosen from the hand
/// and the discard pile together; it loses what the random pick of the lost card is expected to cost that pair.
/// <para>
/// One thing differs from the design, which charged a rest the price of one lost card. A rest is charged the rounds it takes from those the
/// scenario would have used, against playing on. A long rest later loses that card anyway, so charging it again counts it twice; and resting
/// with a full hand also throws away the turns those cards could have been played first, which one card's price leaves out. A rest that is
/// forced, with a hand too small to play, takes nothing.
/// </para>
/// </remarks>
internal static class RestRanking
{
    /// <summary>Both rests need two cards or more in the discard pile.</summary>
    internal const int DiscardToRest = 2;

    private const int CardsInATurn = 2;
    private const int LongRestHeal = 2;

    /// <summary>The damage that buys another card from a short rest, once.</summary>
    private const double Redraw = 1.0;

    private const double Tie = 1e-9;

    /// <summary>The pairs through the discard pile that a short rest is weighed for; more took card choice past its 3 s.</summary>
    private const int ShortRestPairs = 6;

    /// <summary>The default attack and move any card may be played as, in the same terms.</summary>
    private const double DefaultAttack = 2.0;

    private const double DefaultMove = 2 * CardValues.MoveWorth;

    /// <summary>Whether a short rest is open to the character: two cards or more discarded, two left to play after it, and none yet this round.</summary>
    public static bool CanShortRest(LivePlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.DiscardCount >= DiscardToRest && player.ShortRested != true && player.HandCount + player.DiscardCount - 1 >= CardsInATurn;
    }

    public static ImmutableArray<RestOption> Of(RestQuestion question, RankedPairs handPairs, TimeSpan budget, int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(handPairs);

        if (question.Player.DiscardCount < DiscardToRest || question.Discard.Length < DiscardToRest)
            return [];

        var rests = ImmutableArray.CreateBuilder<RestOption>();
        if (LongRest(question) is { } longRest)
            rests.Add(longRest);
        if (ShortRest(question, handPairs, budget, workers) is { } shortRest)
            rests.Add(shortRest);
        return rests.ToImmutable();
    }

    private static RestOption? LongRest(RestQuestion question)
    {
        var rested = question.Cases(RestOption.LongRestInitiative)
            .Select(start => (Start: start, Scored: Resting(start, question.Commands)))
            .ToList();
        if (rested.Count == 0)
            return null;

        var state = rested[0].Start.Start;
        var actor = state.Live.Figures[state.ActorIndex];
        var (names, refreshed) = Refreshed(question, state);
        var lost = question.Discard
            .OrderBy(card => CardValues.Worth(card, question.Deck, question.Player.HandCount, question.Player.DiscardCount))
            .ThenBy(card => card.Id)
            .First();

        var (hand, discard) = (question.Player.HandCount, question.Player.DiscardCount);
        var after = hand + discard - 1;
        var (rounds, turnsLeft) = PlayingOn(hand, discard);
        var stamina = question.Stamina.Shortened(rounds, StaminaMath.RoundsLeft(after, 0));

        var turn = CardSelection.Averaged([.. rested.Select(one => (one.Start, one.Scored.Turn))]);
        return new RestOption(
            RestKind.Long,
            turn with { NextRound = turn.NextRound + refreshed, StaminaCost = stamina, Score = turn.Score + refreshed - stamina })
        {
            Loses = lost,
            Heals = rested[0].Scored.Restored,
            CuresPoison = actor.IsPoisoned,
            CuresWound = actor.Has(Conditions.CardConditions.Wound),
            Refreshes = names,
            Beyond = refreshed - stamina,
            DiscardSize = discard,
            StaminaTurns = Math.Max(0, turnsLeft - StaminaMath.TurnsLeft(after, 0)),
        };
    }

    /// <summary>
    /// The turn of a long rest on one case's board: nothing played, the rest's heal, and what the monsters and your summons do, scored as a
    /// turn is, with the health the heal gave back.
    /// </summary>
    private static (TurnOption Turn, double Restored) Resting(LeadStart start, CommandRules commands)
    {
        var state = start.Start;
        var heal = PlayValues.Healed(state, [state.ActorIndex], LongRestHeal);
        var rested = HypotheticalBoard.Next(state, heal);
        var turn = GreedyTurn.Finish([], rested, rested.OpeningShields, new GreedyTurn.ExposureCache(start.Reply), commands);
        var restored = heal.Heals.Sum(gain => gain.Amount * gain.Share);
        return (CardSelection.Counting(turn with { Healing = turn.Healing + restored, Score = turn.Score + restored }, start.TakenBefore), restored);
    }

    /// <summary>The spent items a long rest brings back that the advisor plays, and what having them again is worth.</summary>
    private static (ImmutableArray<string> Names, double Worth) Refreshed(RestQuestion question, TurnState state)
    {
        if (question.Player.Items is not { IsDefaultOrEmpty: false } items)
            return ([], 0);

        var spent = items.Where(item => item.State == "Spent").Select(item => item.Id).ToHashSet();
        ImmutableArray<ItemKit> kits =
        [
            .. question.Rules.Items.Values
                .Where(card => spent.Contains(card.Id))
                .DistinctBy(card => card.Id)
                .OrderBy(card => card.Id)
                .Select(ItemKit.Read)
                .Where(kit => kit.IsPlayed && kit.Usage == ItemUsage.Spent),
        ];
        return ([.. kits.Select(kit => kit.Name)], kits.Sum(kit => ItemBelt.Keep(kit, state, question.Hand, question.Deck)));
    }

    /// <summary>
    /// The pair of the hand and the discard pile together that does the most after its loss, when it does better than any pair of the hand:
    /// a short rest is taken for a card the hand does not hold.
    /// </summary>
    private static RestOption? ShortRest(RestQuestion question, RankedPairs handPairs, TimeSpan budget, int? workers)
    {
        var (hand, discard) = (question.Player.HandCount, question.Player.DiscardCount);
        if (!CanShortRest(question.Player))
            return null;

        var inDiscard = question.Discard.Select(card => card.Id).ToHashSet();
        var pairs = Shortlist(question, inDiscard);
        var left = Math.Max(0, hand + discard - 1 - CardsInATurn);
        var price = question.Stamina with { Hand = left, Discard = CardsInATurn };
        var through = CardSelection.RankPairs(
            initiative => [.. question.Cases(initiative).Select(one => one with { Start = one.Start.WithStamina(price) })],
            pairs,
            question.Deck,
            budget,
            question.Commands,
            workers,
            question.Search);

        ImmutableArray<AbilityCard> AtRisk(CardPair pair) => [.. new[] { pair.First, pair.Second }.Where(card => inDiscard.Contains(card.Id))];
        var bestInHand = handPairs.Pairs.Select(pair => pair.Score).DefaultIfEmpty(double.NegativeInfinity).Max();
        // A pair that holds the whole discard pile can't be played: one of its cards is always the one lost, redraw or not.
        var better = through.Pairs.Where(pair => pair.Score > bestInHand + Tie && AtRisk(pair).Length < discard).ToList();
        if (better.Count == 0)
            return null;

        var all = handPairs.Pairs.AddRange(through.Pairs);
        double BestWithout(AbilityCard card) =>
            all.Where(pair => pair.First.Id != card.Id && pair.Second.Id != card.Id).Select(pair => pair.Score).DefaultIfEmpty(double.NegativeInfinity).Max();
        // Each card of the pair from the discard is the one lost one time in the discard's size; the redraw's damage caps what that costs.
        double Penalty(CardPair pair) => AtRisk(pair).Sum(card => Math.Min(Redraw, Math.Max(0, pair.Score - BestWithout(card))) / discard);

        // Of pairs that do as well after their loss, the one that leaves less to the pick.
        var (chosen, penalty) = better
            .Select(pair => (Pair: pair, Penalty: Penalty(pair)))
            .OrderByDescending(found => found.Pair.Score - found.Penalty)
            .ThenBy(found => AtRisk(found.Pair).Length)
            .First();
        var (rounds, turnsLeft) = PlayingOn(hand, discard);
        var stamina = question.Stamina.Shortened(rounds, StaminaMath.RoundsLeft(left, CardsInATurn));
        var best = chosen.Best with { Score = chosen.Best.Score - penalty - stamina, StaminaCost = chosen.Best.StaminaCost + stamina };
        return new RestOption(RestKind.Short, best)
        {
            Pair = chosen,
            Beyond = -penalty - stamina,
            AtRisk = AtRisk(chosen),
            DiscardSize = discard,
            StaminaTurns = Math.Max(0, turnsLeft - (1 + StaminaMath.TurnsLeft(left, CardsInATurn))) + StaminaMath.TurnsLostTo(chosen.Best.CardsLost, left, CardsInATurn),
        };
    }

    /// <summary>
    /// The pairs through the discard pile worth searching, by the cards' printed worth: each discarded card with its best partner first, so
    /// that each is looked at, then the best of the others.
    /// </summary>
    private static List<(AbilityCard First, AbilityCard Second)> Shortlist(RestQuestion question, HashSet<int> inDiscard)
    {
        var union = question.Hand.Concat(question.Discard).DistinctBy(card => card.Id).ToList();
        var halves = union.ToDictionary(card => card.Id, card => CardValues.Of(card, question.Deck, question.Player.HandCount, question.Player.DiscardCount));
        double Top(AbilityCard card) => Math.Max(DefaultAttack, CardValues.Rough(halves[card.Id].Top));
        double Bottom(AbilityCard card) => Math.Max(DefaultMove, CardValues.Rough(halves[card.Id].Bottom));

        var ranked = CardSelection.PairsOf(union)
            .Where(pair => inDiscard.Contains(pair.First.Id) || inDiscard.Contains(pair.Second.Id))
            .OrderByDescending(pair => Math.Max(Top(pair.First) + Bottom(pair.Second), Bottom(pair.First) + Top(pair.Second)))
            .ToList();
        var each = question.Discard
            .Select(card => ranked.FindIndex(pair => pair.First.Id == card.Id || pair.Second.Id == card.Id))
            .Where(index => index >= 0)
            .Distinct()
            .Order();
        return [.. each.Concat(Enumerable.Range(0, ranked.Count)).Distinct().Take(ShortRestPairs).Select(index => ranked[index])];
    }

    /// <summary>
    /// The rounds and the card-playing turns left when the character does not rest now: with a hand to play, this round's turn and what comes
    /// after it; with one too small, what a long rest leaves, since there is nothing else to do.
    /// </summary>
    private static (int Rounds, int Turns) PlayingOn(int hand, int discard)
    {
        if (hand < CardsInATurn)
            return (StaminaMath.RoundsLeft(hand + discard - 1, 0), StaminaMath.TurnsLeft(hand + discard - 1, 0));

        var (left, played) = (hand - CardsInATurn, discard + CardsInATurn);
        return (StaminaMath.RoundsLeft(left, played), 1 + StaminaMath.TurnsLeft(left, played));
    }
}
