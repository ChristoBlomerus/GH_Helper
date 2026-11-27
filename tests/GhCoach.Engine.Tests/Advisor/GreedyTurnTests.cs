using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The greedy baseline of the turn search: every way to play two cards, each half played as well as it can be at that moment (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class GreedyTurnTests
{
    private const int First = 11;
    private const int Second = 12;

    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 2) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom, CardPile bottomPile = CardPile.Discard) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, bottomPile, top, bottom);

    /// <summary>Each living ooze would hit the knight for 3 once the party's turn is over.</summary>
    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    private static ImmutableArray<TurnOption> Rank(TurnState state, AbilityCard first, AbilityCard second) =>
        GreedyTurn.Rank(state, first, second, [], ThreeEach);

    [Fact]
    public void The_best_turn_kills_what_it_can_so_nothing_is_left_to_hit_back()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var attack2 = Card(First, Half("Attack", 2), Half("Move", 1));
        var attack1 = Card(Second, Half("Attack", 1), Half("Move", 2));

        var best = Rank(state, attack2, attack1)[0];

        Assert.Equal(2.0, best.Score, precision: 9);
        Assert.Equal((2.0, 1.0, 0.0), (best.Damage, best.Kills, best.Exposure));
        Assert.Contains(best.Halves, half => half.CardId == First && half.Slot == HalfSlot.Top && !half.IsDefault);
    }

    [Fact]
    public void Every_turn_uses_each_card_once_in_a_top_slot_and_a_bottom_slot()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        var options = Rank(state, Card(First, Half("Attack", 2), Half("Move", 1)), Card(Second, Half("Attack", 1), Half("Move", 2)));

        Assert.All(options, option =>
        {
            Assert.Equal([First, Second], option.Halves.Select(half => half.CardId).Order());
            Assert.Equal([HalfSlot.Top, HalfSlot.Bottom], option.Halves.Select(half => half.Slot).Order());
        });
    }

    [Fact]
    public void Options_come_best_first()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        var options = Rank(state, Card(First, Half("Attack", 2), Half("Move", 1)), Card(Second, Half("Attack", 1), Half("Move", 2)));

        Assert.Equal(options.OrderByDescending(option => option.Score), options);
    }

    [Fact]
    public void The_second_half_is_played_on_the_board_the_first_left()
    {
        // Two oozes next to the knight, one attack per half: the second must go to the one the first did not kill.
        var state = BoardSketch.State(Row, Knight(1), Ooze(0), Ooze(2));
        var top = Card(First, Half("Attack", 2), Half("Move", 1));
        var bottom = Card(Second, Half("Move", 1), Half("Attack", 2));

        var best = Rank(state, top, bottom)[0];

        Assert.Equal((4.0, 2.0, 0.0), (best.Damage, best.Kills, best.Exposure));
    }

    [Fact]
    public void A_shield_is_worth_the_damage_it_takes_off_the_hit_that_is_coming()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var shield = Card(First, Half("Shield", 2), Half("Move", 1));
        var idle = Card(Second, Half("Attack", 1), Half("Move", 1));

        var best = Rank(state, shield, idle)[0];

        Assert.Equal(-1.0, best.Score, precision: 9);
        Assert.Equal(1.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void A_shield_cannot_take_off_more_damage_than_is_coming()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var shield = Card(First, Half("Shield", 9), Half("Move", 1));
        var idle = Card(Second, Half("Attack", 1), Half("Move", 1));

        var best = Rank(state, shield, idle)[0];

        Assert.Equal(0.0, best.Exposure, precision: 9);
    }

    /// <summary>No monster is expected to hurt anyone: whatever is played, nothing is coming.</summary>
    private static ImmutableDictionary<string, double> NothingComing(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 0.0);

    [Fact]
    public void A_shield_that_nothing_is_expected_to_need_is_still_played_not_left_out()
    {
        // The shield is worth nothing when nothing is coming, and it costs nothing, so playing it is no worse than leaving it out: a tie
        // must not read as "skip the shield".
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var shields = Card(First, Half("Shield", 2), Half("Shield", 2));
        var more = Card(Second, Half("Shield", 1), Half("Shield", 1));

        var options = GreedyTurn.Rank(state, shields, more, [], NothingComing);

        var steps = options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("shield KnightID at (0,0)", steps);
        Assert.DoesNotContain("skip the shield", steps);
    }

    [Fact]
    public void A_heal_that_nobody_needs_is_left_out()
    {
        // Unlike a shield, a heal on someone with nothing missing does nothing at all, and leaving it out is the honest answer.
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var heals = Card(First, Half("Heal", 2), Half("Heal", 2));
        var more = Card(Second, Half("Heal", 1), Half("Heal", 1));

        var options = GreedyTurn.Rank(state, heals, more, [], NothingComing);

        var steps = options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("skip the heal", steps);
        Assert.DoesNotContain("heal KnightID at (0,0)", steps);
    }

    // ---- the one half a turn has left ----

    [Fact]
    public void The_one_half_left_is_the_cards_own_half_in_the_free_slot_or_the_default_of_that_slot()
    {
        // Attack 1 would leave the ooze with 1 health; the default attack of 2 kills it.
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var card = Card(First, Half("Attack", 1), Half("Move", 3));

        var options = GreedyTurn.RankHalf(state, card, HalfSlot.Top, [], ThreeEach);

        Assert.Equal(2, options.Length);
        var best = Assert.Single(options[0].Halves);
        Assert.Equal((First, HalfSlot.Top, true), (best.CardId, best.Slot, best.IsDefault));
        Assert.Equal((2.0, 1.0), (options[0].Damage, options[0].Kills));
        var own = Assert.Single(options[1].Halves);
        Assert.Equal((First, HalfSlot.Top, false), (own.CardId, own.Slot, own.IsDefault));
        Assert.Equal(1.0, options[1].Damage, precision: 9);
    }

    [Fact]
    public void The_free_slot_is_the_one_asked_for_so_a_bottom_half_never_attacks()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var card = Card(First, Half("Attack", 3), Half("Move", 1));

        var options = GreedyTurn.RankHalf(state, card, HalfSlot.Bottom, [], ThreeEach);

        Assert.All(options, option => Assert.All(option.Halves, half => Assert.Equal(HalfSlot.Bottom, half.Slot)));
        Assert.All(options, option => Assert.Equal(0.0, option.Damage));
        Assert.Contains(options, option => option.Halves[0].Steps.Any(step => step.StartsWith("move to", StringComparison.Ordinal) || step == "stay put"));
    }

    [Fact]
    public void A_default_half_never_loses_the_card_and_the_cards_own_half_does_when_it_is_printed_to_be_lost()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var card = Card(First, Half("Attack", 1), Half("Move", 3), bottomPile: CardPile.Lost);

        var options = GreedyTurn.RankHalf(state, card, HalfSlot.Bottom, [], ThreeEach);

        var own = Assert.Single(options, option => !option.Halves[0].IsDefault);
        var standard = Assert.Single(options, option => option.Halves[0].IsDefault);
        Assert.True(own.Halves[0].Loses);
        Assert.False(standard.Halves[0].Loses);
    }

    [Fact]
    public void The_default_attack_and_move_are_turns_too()
    {
        // Neither card has an attack, so killing the ooze takes the default attack 2 in a top slot.
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var shields = Card(First, Half("Shield", 1), Half("Shield", 1));
        var more = Card(Second, Half("Shield", 1), Half("Shield", 1));

        var best = Rank(state, shields, more)[0];

        Assert.Contains(best.Halves, half => half.IsDefault && half.Slot == HalfSlot.Top);
        Assert.Equal(1.0, best.Kills, precision: 9);
    }

    [Fact]
    public void Each_half_says_what_it_does_in_words_from_the_board_it_was_played_on()
    {
        // The second half's targets are numbered on the board the first left, so only the half itself can name them.
        var state = BoardSketch.State(Row, Knight(1), Ooze(0), Ooze(2) with { Health = 4 });
        var top = Card(First, Half("Attack", 2), Half("Move", 1));
        var bottom = Card(Second, Half("Move", 1), Half("Attack", 2));

        var best = Rank(state, top, bottom)[0];

        var descriptions = best.Halves.Select(half => string.Join("; ", half.Steps)).ToList();
        Assert.Contains(descriptions, text => text.Contains("attack OozeID at (0,0)", StringComparison.Ordinal));
        Assert.Contains(descriptions, text => text.Contains("attack OozeID at (2,0)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_move_is_described_by_where_it_ends()
    {
        // The ooze reaches the knight only on the first tile, so a move off it is what the greedy half picks.
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var shield = Card(First, Half("Shield", 2), Half("Move", 1));
        var idle = Card(Second, Half("Attack", 1), Half("Move", 1));
        static ImmutableDictionary<string, double> HitsOnTheFirstTile(LiveBoard board) =>
            ImmutableDictionary<string, double>.Empty.Add("KnightID", board.Figures[0].X == 0 ? 3.0 : 0.0);

        var options = GreedyTurn.Rank(state, shield, idle, [], HitsOnTheFirstTile);

        var steps = options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("move to (1,0)", steps);
    }

    [Fact]
    public void A_move_that_nothing_favours_stays_put()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var shield = Card(First, Half("Shield", 2), Half("Move", 1));
        var idle = Card(Second, Half("Attack", 1), Half("Move", 1));

        var options = Rank(state, shield, idle);

        Assert.Contains("stay put", options.SelectMany(option => option.Halves).SelectMany(half => half.Steps));
    }

    // ---- the time budget ----

    private static ImmutableDictionary<string, double> SlowThreeEach(LiveBoard board)
    {
        Thread.Sleep(60);
        return ThreeEach(board);
    }

    [Fact]
    public void A_turn_search_that_runs_out_of_time_returns_the_turns_weighed_so_far_and_says_how_many_were_left()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var attack2 = Card(First, Half("Attack", 2), Half("Move", 1));
        var attack1 = Card(Second, Half("Attack", 1), Half("Move", 2));

        var ranked = GreedyTurn.RankWithin(state, attack2, attack1, [], SlowThreeEach, TimeSpan.FromMilliseconds(100));

        Assert.NotEmpty(ranked.Options);
        Assert.True(ranked.Weighed < ranked.Possible, $"{ranked.Weighed} of {ranked.Possible}");
        Assert.False(ranked.Complete);
        Assert.Equal(ranked.Weighed, ranked.Options.Length);
    }

    [Fact]
    public void The_turns_that_do_the_most_before_the_monsters_answer_are_weighed_first()
    {
        // With time for one turn only, it is the one that kills the ooze, not the first one listed.
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var attack2 = Card(First, Half("Move", 1), Half("Move", 1));
        var attack1 = Card(Second, Half("Attack", 2), Half("Move", 2));

        var ranked = GreedyTurn.RankWithin(state, attack2, attack1, [], ThreeEach, TimeSpan.Zero);

        var only = Assert.Single(ranked.Options);
        Assert.Equal((2.0, 1.0), (only.Damage, only.Kills));
    }

    [Fact]
    public void Without_a_limit_every_turn_is_weighed()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        var ranked = GreedyTurn.RankWithin(state, Card(First, Half("Attack", 2), Half("Move", 1)), Card(Second, Half("Attack", 1), Half("Move", 2)), [], ThreeEach, TimeSpan.MaxValue);

        Assert.True(ranked.Complete);
        Assert.Equal(ranked.Possible, ranked.Options.Length);
    }

    [Fact]
    public void A_figure_with_nothing_coming_stays_put_without_the_monsters_being_asked_where_else_to_go()
    {
        // The ooze is out of reach, so no tile is safer than the one the knight is on: asking the monsters about each tile would learn nothing.
        var state = BoardSketch.State(Row, Knight(), Ooze(5));
        var calls = 0;
        ImmutableDictionary<string, double> Nothing(LiveBoard board)
        {
            calls++;
            return ImmutableDictionary<string, double>.Empty.Add("KnightID", 0.0);
        }
        var idle = Card(First, Half("Move", 3), Half("Move", 3));
        var also = Card(Second, Half("Move", 3), Half("Move", 3));

        var ranked = GreedyTurn.RankWithin(state, idle, also, [], Nothing, TimeSpan.MaxValue);

        var steps = ranked.Options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("stay put", steps);
        Assert.DoesNotContain(steps, step => step.StartsWith("move to", StringComparison.Ordinal));
        Assert.True(calls <= 2, $"the monsters were asked {calls} times");
    }

    [Fact]
    public void A_half_that_sends_its_card_to_the_lost_pile_says_so()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var lossy = Card(First, Half("Attack", 2), Half("Attack", 3), bottomPile: CardPile.Lost);
        var plain = Card(Second, Half("Attack", 1), Half("Move", 2));

        var options = Rank(state, lossy, plain);

        Assert.Contains(options, option => option.Halves.Any(half => half.CardId == First && half.Slot == HalfSlot.Bottom && half.Loses));
        Assert.All(options.SelectMany(option => option.Halves).Where(half => half.CardId == First && half.Slot == HalfSlot.Top), half => Assert.False(half.Loses));
    }

    [Fact]
    public void What_a_turn_includes_that_is_not_priced_is_listed()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var poison = Card(First, Half("Poison", 0), Half("Move", 1));
        var plain = Card(Second, Half("Attack", 1), Half("Move", 2));

        var options = Rank(state, poison, plain);

        Assert.Contains(options, option => option.Unpriced.Contains("Poison"));
    }
}
