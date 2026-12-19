using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>The time the advisor is given for each of its questions in self-play.</summary>
/// <param name="CardChoice">One character's own pairs and rests.</param>
/// <param name="Turn">One character's turn.</param>
/// <param name="PlanTurn">One character's turn in a round the party's plan plays forward, and the passes and time the plan has.</param>
/// <param name="Workers">Threads the card choice and the plan weigh on.</param>
internal sealed record AdvisorBudgets(TimeSpan CardChoice, TimeSpan Turn, TimeSpan PlanTurn, int PlanPasses, TimeSpan PlanLimit, int Workers)
{
    /// <summary>§3x, decision 4: cut so that the episodes run in about an hour, one thread for each.</summary>
    public static AdvisorBudgets SelfPlay { get; } = new(
        TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(50), 1, PartyFollowUp.ChoiceLimit, 1);

    /// <summary>The budgets the advice has in play: four characters share the card choice's 3 s, and the plan runs on half the machine.</summary>
    public static AdvisorBudgets Advice { get; } = new(
        TimeSpan.FromMilliseconds(750), TurnAdvisor.DefaultBudget, TimeSpan.FromMilliseconds(100), 2, PartyFollowUp.ChoiceLimit, CardSelection.DefaultWorkers);
}

/// <summary>
/// The advisor as a player: card choice and rests as the card advice ranks them, then the party's plan, and turns by the turn search
/// (§3x, decision 4). With <c>greedySearch</c> it is instead today's card choice with §3c's greedy turn: the same prices, without the search
/// across both halves, and without the plan.
/// </summary>
internal sealed class AdvisorPlayer(AdvisorBudgets budgets, bool greedySearch = false) : ISelfPlayer
{
    public string Name => greedySearch ? "greedy search" : "advisor";

    public TimeSpan TurnBudget => budgets.Turn;

    public ImmutableDictionary<string, CharacterPick> Choose(PartyAsk view)
    {
        TurnSearcher? search = greedySearch ? Greedy : null;
        var seated = SelfPlayers.Seated(view)
            .Select(player => (Player: player, Advice: CardSelectionAdvisor.For(view, player.ClassId, budget: budgets.CardChoice, workers: budgets.Workers, search: search)))
            .ToList();
        var picks = seated.ToDictionary(
            entry => entry.Player.ClassId,
            entry => SelfPlayers.PickOf(entry.Advice.Ranked.Choices.FirstOrDefault(), entry.Player, view.Rules.AbilityCards),
            StringComparer.Ordinal);

        var planned = seated.Where(entry => entry.Advice.Unavailable is null && !entry.Advice.Ranked.Choices.IsEmpty).ToList();
        if (!greedySearch && planned.Count >= 2)
        {
            var weighed = PartyFollowUp.Choose(view, planned, budgets.PlanLimit, budgets.PlanTurn, budgets.PlanPasses, budgets.Workers);
            for (var seat = 0; seat < planned.Count; seat++)
            {
                var player = planned[seat].Player;
                picks[player.ClassId] = SelfPlayers.PickOf(weighed.Options[seat][weighed.Result.Picks[seat]], player, view.Rules.AbilityCards);
            }
        }
        return picks.ToImmutableDictionary(StringComparer.Ordinal);
    }

    public RankedTurns Turns(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands) =>
        greedySearch
            ? Greedy(start, first, second, deck, monstersReply, budget, commands)
            : TurnSearch.RankWithin(start, first, second, deck, monstersReply, budget, commands, twoOutcomes: true);

    private static RankedTurns Greedy(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands) =>
        GreedyTurn.RankWithin(start, first, second, deck, monstersReply, budget, commands);
}
