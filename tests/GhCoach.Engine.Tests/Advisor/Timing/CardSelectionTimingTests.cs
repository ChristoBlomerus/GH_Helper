using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// Card choice with the monsters' timing (docs/phase-3-plan.md §3i, item 12): each pair is weighed with each of its cards leading, on the
/// board that lead starts the turn on, with the damage that comes first counted against it, and keeps the better.
/// </summary>
public sealed class CardSelectionTimingTests
{
    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Attack 3 on top, Move 1 below.</summary>
    private static readonly AbilityCard Quick = Card(31, 10, Half("Attack", 3), Half("Move", 1));

    /// <summary>Attack 3 on top, Move 1 below.</summary>
    private static readonly AbilityCard Slow = Card(32, 90, Half("Attack", 3), Half("Move", 1));

    /// <summary>Move 1 on both halves, so it only lets the default attack of 2 in.</summary>
    private static readonly AbilityCard Idle = Card(33, 80, Half("Move", 1), Half("Move", 1));

    [Fact]
    public void A_pair_that_kills_before_the_monsters_act_ranks_above_one_that_waits()
    {
        var ranked = CardSelection.RankByLead(ByLead(OozeAt(1), OozesAt50), [Quick, Slow, Idle], [], TimeSpan.MaxValue);

        Assert.Equal((3, 3), (ranked.Weighed, ranked.Possible));
        var waits = ranked.Pairs[^1];
        Assert.Equal([Slow.Id, Idle.Id], [waits.First.Id, waits.Second.Id]);
        Assert.Equal((Idle.Id, 3.0), (waits.Lead.Id, waits.TakenBefore)); // both leads come after the Ooze's 50, so the lower one leads
        Assert.Equal((0.0, 3.0, 80), (waits.Score, waits.Best.Exposure, waits.Initiative));
        Assert.All(ranked.Pairs.Take(2), pair =>
        {
            Assert.Equal((Quick.Id, 0.0), (pair.Lead.Id, pair.TakenBefore));
            Assert.Equal((3.0, 0.0, 10), (pair.Score, pair.Best.Exposure, pair.Initiative));
        });
        Assert.Equal(new DeckSplit(0, 1), ranked.Pairs[0].Timing["OozeID"]);
    }

    [Fact]
    public void With_monsters_that_come_on_their_low_cards_a_late_lead_that_can_then_hit_them_ranks_first()
    {
        // The Ooze starts out of reach and comes next to the knight on its cards below 50.
        ImmutableArray<LeadStart> At(int initiative) => initiative > 50
            ? [new LeadStart("late", OozeAt(1), Nobody)]
            : [new LeadStart("early", OozeAt(5), Nobody)];

        var ranked = CardSelection.RankByLead(At, [Quick, Slow], [], TimeSpan.MaxValue);

        var pair = Assert.Single(ranked.Pairs);
        Assert.Equal((Slow.Id, 3.0), (pair.Lead.Id, pair.Score));
    }

    [Fact]
    public void Between_leads_that_do_as_well_the_lower_one_leads()
    {
        var ranked = CardSelection.RankByLead(initiative => [new LeadStart($"{initiative}", OozeAt(1), Nobody)], [Slow, Quick], [], TimeSpan.MaxValue);

        Assert.Equal(Quick.Id, Assert.Single(ranked.Pairs).Lead.Id);
    }

    // ---- a lead's cases, each searched on its own board and weighed together (§3l, L5) ----

    [Fact]
    public void A_monster_in_reach_only_when_it_comes_first_counts_for_that_chance_alone()
    {
        // Whatever leads, the Ooze is next to the knight, on 1, one time in four, and otherwise out of reach on 5.
        ImmutableArray<LeadStart> Cases(int initiative) => [Case("later", 0.75, first: false, x: 5), Case("first", 0.25, first: true, x: 1)];

        var ranked = CardSelection.RankByLead(Cases, [Quick, Idle], [], TimeSpan.MaxValue);

        var pair = Assert.Single(ranked.Pairs);
        Assert.Equal((0.75, 0.25, 0.75), (pair.Best.Damage, pair.Best.Kills, pair.Score));
        Assert.Equal([(0.75, 0.0), (0.25, 3.0)], pair.Cases.Select(one => (one.Weight, one.Turn.Damage)));
        Assert.Equal([false, true], pair.Cases.Select(one => Assert.Single(one.Splits).First));
        Assert.Equal(pair.Cases[0].Turn.Halves, pair.Best.Halves); // the steps are the likeliest board's
    }

    [Fact]
    public void A_lead_that_waits_no_longer_wins_only_because_the_monsters_were_moved()
    {
        // Leading early, the Ooze on 2 health is next to the knight. Leading late, it comes first 3 times in 5, next to the knight where an
        // attack of 3 does all of it, and is otherwise out of reach: on the likelier board alone the late lead did 3 to the early one's 2.
        ImmutableArray<LeadStart> Cases(int initiative) => initiative < 50
            ? [new LeadStart("early", OozeAt(1, health: 2), Nobody)]
            : [Case("late first", 0.6, first: true, x: 1), Case("late later", 0.4, first: false, x: 5)];

        var ranked = CardSelection.RankByLead(Cases, [Quick, Slow], [], TimeSpan.MaxValue);

        var pair = Assert.Single(ranked.Pairs);
        Assert.Equal((Quick.Id, 2.0), (pair.Lead.Id, pair.Score));
        Assert.Single(pair.Cases);
    }

    [Fact]
    public void The_weighed_score_is_still_damage_and_healing_less_the_damage_to_take_and_next_round()
    {
        // Later, the Ooze lives through the attack and does 3 after; first, it has done 4 before the turn.
        ImmutableArray<LeadStart> Cases(int initiative) =>
        [
            Case("later", 0.7, first: false, x: 1, health: 5, reply: OozeHits),
            Case("first", 0.3, first: true, x: 1, takenBefore: 4),
        ];

        var pair = Assert.Single(CardSelection.RankByLead(Cases, [Quick, Idle], [], TimeSpan.MaxValue).Pairs);

        var turn = pair.Best;
        Assert.Equal(turn.Damage + turn.Healing - turn.Exposure + turn.NextRound, pair.Score, precision: 9);
        Assert.Equal((3.0, 3.3, -0.3), (Math.Round(turn.Damage, 9), Math.Round(turn.Exposure, 9), Math.Round(pair.Score, 9)));
        Assert.Equal(0.3 * 4, pair.TakenBefore, precision: 9);
        Assert.Equal([(0.0, 3.0), (4.0, 4.0)], pair.Cases.Select(one => (one.TakenBefore, one.Turn.Exposure))); // each case's turn counts its own
    }

    [Theory]
    [InlineData(0, 0)] // every case's search finishes
    [InlineData(1600, 1)] // one case's forecast takes longer than its search's share of the time
    public void A_pair_is_cut_when_any_of_its_cases_searches_is(int milliseconds, int cut)
    {
        MonsterReply Slowly(LiveBoard board)
        {
            Thread.Sleep(milliseconds);
            return OozeHits(board);
        }

        ImmutableArray<LeadStart> Cases(int initiative) => initiative < 50
            ? [Case("first", 0.5, first: true, x: 1), Case("later", 0.5, first: false, x: 1, health: 5, reply: Slowly)]
            : [new LeadStart("slow", OozeAt(1), Nobody)];

        // On one thread the three searches run in turn, each for an equal share of the time that is left: at most 1.5 s for the second.
        var ranked = CardSelection.RankByLead(Cases, [Quick, Slow], [], TimeSpan.FromSeconds(3), workers: 1);

        Assert.Equal((1, cut), (ranked.Weighed, ranked.Cut));
    }

    /// <summary>One case of a lead, with the Ooze on <paramref name="x"/>.</summary>
    private static LeadStart Case(
        string signature, double weight, bool first, int x, int health = 3, double takenBefore = 0, Func<LiveBoard, MonsterReply>? reply = null) =>
        new(signature, OozeAt(x, health), reply ?? Nobody) { Weight = weight, Splits = [new DeckSide("OozeID", first)], TakenBefore = takenBefore };

    private static MonsterReply Nobody(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>While an Ooze lives, it does 3 to the knight.</summary>
    private static MonsterReply OozeHits(LiveBoard board) =>
        MonsterReply.Total(board.Figures.Any(figure => figure.Role == FigureRole.Monster)
            ? ImmutableDictionary<string, double>.Empty.Add("KnightID", 3)
            : ImmutableDictionary<string, double>.Empty);

    [Fact]
    public void A_pair_weighed_without_the_timing_leads_with_its_lower_card()
    {
        var pair = new CardPair(Slow, Quick, new TurnOption([], 0, 0, 0, 0, 0, []));

        Assert.Equal((Quick.Id, 10, 0.0), (pair.Lead.Id, pair.Initiative, pair.TakenBefore));
    }

    private static TurnState OozeAt(int x, int health = 3) => BoardSketch.State(
        Row,
        BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 },
        BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = health });

    /// <summary>Each living Ooze acts at 50 and does 3 to the knight, wherever either stands.</summary>
    private static MonsterReply OozesAt50(LiveBoard board)
    {
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        var three = ImmutableDictionary<string, double>.Empty.Add("KnightID", 3);
        return new MonsterReply(ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * oozes.Count))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => three),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", [new CardPart(901, 50, three)])),
        };
    }

    private static Func<int, ImmutableArray<LeadStart>> ByLead(TurnState start, Func<LiveBoard, MonsterReply> reply) => initiative =>
    {
        var lead = Lead.At(initiative, reply(start.Live));
        return
        [
            new LeadStart(lead.Signature, start, board => reply(board).After(lead))
            {
                TakenBefore = reply(start.Live).Before(lead).ToParty.Values.Sum(),
                Timing = lead.Decks,
            },
        ];
    };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);
}
