using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.RoundPlayoutTests;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The party's cards chosen together (docs/phase-3-party-plan.md §3v), on a straight corridor.</summary>
public sealed class PartyPlanTests
{
    /// <summary>
    /// A monster that neither moves nor attacks, whose card is at initiative 40. It has a move of 1 that its card takes off: a kind with a
    /// move of 0 is one the party walks to (§3s), which these tests are not about.
    /// </summary>
    private const string Post = "PostID";

    private const int PostCard = 890;

    /// <summary>An attack of 5 on what stands next to a post. The post's deck does not hold it, so it tells of no round but one it is named for.</summary>
    private const int SwingCard = 891;

    private static readonly TimeSpan Unhurried = TimeSpan.FromSeconds(10);

    /// <summary>A weaker attack than Shot's with a move long enough to reach a post five hexes along.</summary>
    private static readonly AbilityCard Lunge = Card(25, Bow, 25, Half("Attack", 2), Half("Move", 4));

    private static readonly AbilityCard Stride = Card(41, Knight, 31, Half("Move", 3), Half("Move", 3));
    private static readonly AbilityCard March = Card(42, Knight, 32, Half("Move", 3), Half("Move", 3));
    private static readonly AbilityCard Trot = Card(43, Knight, 33, Half("Move", 3), Half("Move", 3));

    private static readonly RulesDatabase Extended = Rules with
    {
        AbilityCards = Rules.AbilityCards.Add(Lunge.Id, Lunge).Add(Stride.Id, Stride).Add(March.Id, March).Add(Trot.Id, Trot),
        Monsters = Rules.Monsters.Add(Post, MonsterParser.Parse(YamlReader.Parse(
            $"Parser: Enemy\nID: {Post}\nLocKey: ${Post}$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [{PostCard}]\nLevel1:\n    Health: 6\n    Move: 1\n    Attack: 0\n    Range: 0\n    Target: 1\n").Root)),
        MonsterCards = Rules.MonsterCards.Add(PostCard, PostsCard(PostCard, 0)).Add(SwingCard, PostsCard(SwingCard, 5)),
    };

    private static MonsterAbilityCard PostsCard(int id, int attack) => MonsterCardParser.Parse(YamlReader.Parse(
        $"Parser: EnemyCard\nID: {id}\nInitiative: 40\nShuffle: False\nData:\n    Abilities:\n        Move1:\n            Move: -1\n        Attack1:\n            Attack: {attack}\n").Root);

    private static PlanSeat Seat(string classId, params (AbilityCard Lead, AbilityCard Other)[] pairs) =>
        new(classId, [.. pairs.Select(pair => new PlanCandidate(new RoundChoice(pair.Lead, pair.Other)))]);

    private static RoundPlayout Playout(IEnumerable<BoardFigure> figures, BoardMap map, IReadOnlyList<LivePlayer>? players = null)
    {
        var board = new LiveBoard(1, "ActionSelection", [.. figures]);
        var listed = players ?? [.. board.Figures.Where(figure => figure.Role == FigureRole.Player).Select(figure => Listed(figure.ClassId))];
        return new RoundPlayout(new PlayoutRound(map, board, Extended, listed, []) { Choosing = true }, TimeSpan.FromSeconds(5));
    }

    private static PartyPlanResult Choose(IEnumerable<BoardFigure> figures, Dictionary<string, int> cards, TimeSpan limit, params PlanSeat[] seats) =>
        PartyPlan.Choose(Playout(figures, Corridor()), [.. seats], [cards.ToImmutableDictionary()], limit);

    private static readonly BoardFigure[] TwoPosts = [Player(Knight, 0), Player(Bow, 2), Foe(Post, 1, 3), Foe(Post, 7, 6)];

    private static PlanSeat[] KnightAndBow() =>
    [
        Seat(Knight, (QuickStrike, KnightWait)),
        Seat(Bow, (Shot, BowWait), (Lunge, BowWait)),
    ];

    [Fact]
    public void A_character_is_given_another_pair_when_the_one_before_it_kills_its_target()
    {
        var plan = Choose(TwoPosts, new() { [Post] = PostCard }, Unhurried, KnightAndBow());

        Assert.Equal([0, 1], plan.Picks);
        Assert.False(plan.TimedOut);
        Assert.Equal(3.0, plan.OwnValue, precision: 6);
        Assert.Equal(5.0, plan.Value, precision: 6);
    }

    [Fact]
    public void A_shield_that_comes_before_an_attack_on_an_ally_is_taken_for_the_ally()
    {
        // The knight stands by the ooze, which acts at 30; the song is sung at 20 by a character out of reach of it.
        var plan = Choose(
            [Player(Singer, 6), Player(Knight, 1), Foe(Ooze, 2, 20)],
            new() { [Ooze] = OozeCard },
            Unhurried,
            Seat(Knight, (QuickStrike, KnightWait)),
            Seat(Singer, (Silence, Hum), (Ditty, Hum)));

        Assert.Equal([0, 1], plan.Picks);
        Assert.True(plan.Value > plan.OwnValue, $"{plan.Value} against {plan.OwnValue}");
    }

    [Fact]
    public void A_change_that_does_not_hold_on_further_draws_is_not_made()
    {
        // The lunge ends next to the far post. On the draws it was chosen on the post does nothing; on the further one it hits for 5.
        var plan = PartyPlan.Choose(
            Playout(TwoPosts, Corridor()),
            [.. KnightAndBow()],
            [ImmutableDictionary<string, int>.Empty.Add(Post, PostCard)],
            Unhurried,
            check: [ImmutableDictionary<string, int>.Empty.Add(Post, SwingCard)],
            cancel: TestContext.Current.CancellationToken);

        Assert.Equal([0, 0], plan.Picks);
        Assert.Equal(3.0, plan.OwnValue, precision: 6);
        Assert.Equal(plan.OwnValue, plan.Value, precision: 9);
    }

    /// <summary>The singer and a knight next to an ooze, chosen for on the draw the ooze attacks in, and checked on others.</summary>
    private static double ShieldGain(params ImmutableDictionary<string, int>[] check)
    {
        var plan = PartyPlan.Choose(
            Playout([Player(Singer, 6), Player(Knight, 1), Foe(Ooze, 2, 20)], Corridor()),
            [Seat(Knight, (QuickStrike, KnightWait)), Seat(Singer, (Silence, Hum), (Ditty, Hum))],
            [ImmutableDictionary<string, int>.Empty.Add(Ooze, OozeCard)],
            Unhurried,
            [.. check],
            cancel: TestContext.Current.CancellationToken);
        Assert.Equal([0, 1], plan.Picks);
        return plan.Value - plan.OwnValue;
    }

    [Fact]
    public void What_the_plan_gains_is_read_on_the_further_draws_not_on_those_it_was_chosen_on()
    {
        var attacks = ImmutableDictionary<string, int>.Empty.Add(Ooze, OozeCard);
        // Dealt no card, the ooze does nothing this round, so the song is worth less: only what it may keep off next round.
        var waits = ImmutableDictionary<string, int>.Empty;

        var attacked = ShieldGain(attacks);
        var waited = ShieldGain(waits);

        Assert.True(waited < attacked, $"{waited} against {attacked}");
        Assert.Equal((attacked + waited) / 2, ShieldGain(attacks, waits), precision: 6);
    }

    [Fact]
    public void Characters_whose_plays_cannot_touch_keep_their_own_best()
    {
        var plan = Choose(
            [Player(Knight, 0), Player(Bow, 7), Foe(Post, 1, 6), Foe(Post, 6, 6)],
            new() { [Post] = PostCard },
            Unhurried,
            Seat(Knight, (QuickStrike, KnightWait), (KnightWait, Hum)),
            Seat(Bow, (Shot, BowWait), (BowWait, Hum)));

        Assert.Equal([0, 0], plan.Picks);
        Assert.Equal(plan.OwnValue, plan.Value, precision: 9);
    }

    [Fact]
    public void At_the_time_limit_the_plan_keeps_what_it_has_and_says_so()
    {
        var plan = Choose(TwoPosts, new() { [Post] = PostCard }, TimeSpan.Zero, KnightAndBow());

        Assert.True(plan.TimedOut);
        Assert.Equal([0, 0], plan.Picks);
        Assert.Equal(plan.OwnValue, plan.Value, precision: 9);
    }

    [Fact]
    public void A_kill_an_ally_after_you_would_make_anyway_ranks_below_another()
    {
        // The knight can reach either post; the bow, after it, only the one at 2.
        var playout = Playout([Player(Knight, 1), Player(Bow, 3), Foe(Post, 2, 3), Foe(Post, 0, 3)], Corridor());
        var cards = new Dictionary<string, int> { [Post] = PostCard };
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(QuickStrike, KnightWait), [Bow] = new(Shot, BowWait) };
        RankedTurns? ranked = null;
        playout.Play(choices, cards, pick: (classId, options) =>
        {
            if (classId == Knight)
                ranked = options;
            return null;
        });

        var rankedByRound = PartyTurn.Rank(playout, Knight, QuickStrike.Initiative, PartyTurn.Candidates(ranked!.Options, ranked.Variants), choices, cards);

        Assert.Equal(6.0, rankedByRound[0].Value, precision: 6);
        var played = playout.Play(choices, cards, from: new PlayoutStart(Knight, QuickStrike.Initiative, rankedByRound[0].Option));
        Assert.DoesNotContain(played.End.Figures, figure => figure.Role == FigureRole.Monster);
        Assert.Contains(rankedByRound, turn => turn.Value < 6 - 1e-6);
    }

    [Fact]
    public void A_round_picked_up_at_a_turn_leaves_the_figures_before_it_alone()
    {
        // The ooze acts at 30, before a knight at 50: picked up at the knight's turn, it has acted and does nothing more.
        var playout = Playout([Player(Knight, 0), Foe(Ooze, 1, 20)], Corridor());
        var cards = new Dictionary<string, int> { [Ooze] = OozeCard };
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(SlowStrike, KnightWait) };
        TurnOption? turn = null;
        var whole = playout.Play(choices, cards, pick: (_, ranked) => turn = ranked.Options[0]);

        var picked = playout.Play(choices, cards, from: new PlayoutStart(Knight, SlowStrike.Initiative, turn!));

        Assert.Equal(2.0, whole.Taken[Knight], precision: 6);
        Assert.Empty(picked.Taken);
    }

    [Fact]
    public void What_a_rest_costs_beyond_its_turn_counts()
    {
        var pair = new PlanCandidate(new RoundChoice(QuickStrike, KnightWait));
        var cheap = new PlanSeat(Knight, [pair, new PlanCandidate(RoundChoice.LongRest, Extra: -5)]);
        var worthIt = new PlanSeat(Knight, [pair, new PlanCandidate(RoundChoice.LongRest, Extra: 10)]);
        BoardFigure[] figures = [Player(Knight, 0), Foe(Post, 1, 3)];

        Assert.Equal([0], Choose(figures, new() { [Post] = PostCard }, Unhurried, cheap).Picks);
        Assert.Equal([1], Choose(figures, new() { [Post] = PostCard }, Unhurried, worthIt).Picks);
    }

    [Theory]
    [InlineData(31, 33, Knight)]
    [InlineData(33, 31, Bow)]
    public void A_door_two_characters_can_reach_is_opened_by_the_one_that_acts_first_only(int knightLead, int bowLead, string opener)
    {
        var map = BoardSketch.Map("+..........");
        var hand = ImmutableArray.Create(Stride.Id, March.Id, Trot.Id);
        List<LivePlayer> players = [.. new[] { Knight, Bow }.Select(classId => Listed(classId) with { HandCards = hand })];
        var playout = Playout([Player(Knight, 1), Player(Bow, 2)], map, players);
        var choices = new Dictionary<string, RoundChoice>
        {
            [Knight] = new(Extended.AbilityCards[knightLead == 31 ? Stride.Id : Trot.Id], March),
            [Bow] = new(Extended.AbilityCards[bowLead == 31 ? Stride.Id : Trot.Id], March),
        };

        var result = playout.Play(choices, new Dictionary<string, int>());

        var opened = Assert.Single(result.Chosen, turn => turn.Value.Opens is not null);
        Assert.Equal(opener, opened.Key);
        // The one after it is not heading there any more, so it gets nothing for walking that way.
        Assert.Equal(0, result.Chosen[opener == Knight ? Bow : Knight].Progress);
    }
}
