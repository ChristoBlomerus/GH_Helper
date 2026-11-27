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
        LeadStart At(int initiative) => initiative > 50
            ? new LeadStart("late", OozeAt(1), _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty))
            : new LeadStart("early", OozeAt(5), _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        var ranked = CardSelection.RankByLead(At, [Quick, Slow], [], TimeSpan.MaxValue);

        var pair = Assert.Single(ranked.Pairs);
        Assert.Equal((Slow.Id, 3.0), (pair.Lead.Id, pair.Score));
    }

    [Fact]
    public void Between_leads_that_do_as_well_the_lower_one_leads()
    {
        var nobody = (LiveBoard _) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

        var ranked = CardSelection.RankByLead(initiative => new LeadStart($"{initiative}", OozeAt(1), nobody), [Slow, Quick], [], TimeSpan.MaxValue);

        Assert.Equal(Quick.Id, Assert.Single(ranked.Pairs).Lead.Id);
    }

    [Fact]
    public void A_pair_weighed_without_the_timing_leads_with_its_lower_card()
    {
        var pair = new CardPair(Slow, Quick, new TurnOption([], 0, 0, 0, 0, 0, []));

        Assert.Equal((Quick.Id, 10, 0.0), (pair.Lead.Id, pair.Initiative, pair.TakenBefore));
    }

    private static TurnState OozeAt(int x) => BoardSketch.State(
        Row,
        BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 },
        BoardSketch.Monster("OozeID", x) with { Health = 3, MaxHealth = 3 });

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

    private static Func<int, LeadStart> ByLead(TurnState start, Func<LiveBoard, MonsterReply> reply) => initiative =>
    {
        var lead = Lead.At(initiative, reply(start.Live));
        return new LeadStart(lead.Signature, start, board => reply(board).After(lead))
        {
            TakenBefore = reply(start.Live).Before(lead).ToParty.Values.Sum(),
            Timing = lead.Decks,
        };
    };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);
}
