using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>
/// What a Stun, Disarm, Immobilize or Muddle a turn puts on a monster is worth (docs/phase-3-plan.md §3h, Step 2): the monster alone is
/// forecast again with the condition on it, and the difference counts this round for a monster yet to act and next round for one that has
/// had its turn.
/// </summary>
public sealed class ConditionDisablesTests
{
    private const string Tank = "TankID";
    private const string MedicClass = "MedicID";

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static BoardFigure Medic(int x = 1) => BoardSketch.Player(MedicClass, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ally(int x = 6) => BoardSketch.Player(Tank, x) with { Health = 8, MaxHealth = 8, CardsPlayed = [30, 31] };

    private static BoardFigure Ooze(int x = 3, params string[] conditions) => BoardSketch.Monster("OozeID", x, 0, "enemy", conditions) with { Health = 10, MaxHealth = 10 };

    private static string KeyOf(int x) => MonsterReply.KeyOf(Ooze(x));

    private static ImmutableDictionary<string, T> Of<T>(string key, T value) => ImmutableDictionary<string, T>.Empty.Add(key, value);

    /// <summary>
    /// Monsters that each make one attack, on the tank, from one hex away, as the forecaster would play them with the conditions on them: a
    /// stunned or disarmed one does nothing, an immobilized one only reaches a character beside it (the tank first), a muddled one does half.
    /// </summary>
    private static Func<LiveBoard, MonsterReply> Brutes(params (BoardFigure Monster, double Damage)[] brutes) => board => Reply(board, brutes, null) with
    {
        Alone = (key, added) => Reply(
            board with { Figures = [.. board.Figures.Select(figure => figure.Role == FigureRole.Monster && MonsterReply.KeyOf(figure) == key ? figure with { Conditions = [.. figure.Conditions.Union(added)] } : figure)] },
            brutes,
            key),
    };

    private static MonsterReply Reply(LiveBoard board, (BoardFigure Monster, double Damage)[] brutes, string? only)
    {
        var rows = new Dictionary<string, (string Target, double Damage)>(StringComparer.Ordinal);
        foreach (var (monster, damage) in brutes)
        {
            var key = MonsterReply.KeyOf(monster);
            var standing = board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Monster && MonsterReply.KeyOf(figure) == key);
            if ((only is not null && key != only) || standing is null || standing.Has("Stun") || standing.Has("Disarm"))
                continue;
            var target = standing.Has("Immobilize")
                ? board.Figures.Where(figure => figure.Role == FigureRole.Player && Math.Abs(figure.X - standing.X) == 1).OrderBy(figure => figure.ClassId == Tank ? 0 : 1).FirstOrDefault()?.ClassId
                : Tank;
            if (target is not null)
                rows[key] = (target, standing.Has("Muddle") ? damage / 2 : damage);
        }
        var toParty = new[] { Tank, MedicClass }.ToImmutableDictionary(classId => classId, classId => rows.Values.Where(row => row.Target == classId).Sum(row => row.Damage));
        return new MonsterReply(toParty)
        {
            ByMonster = rows.ToImmutableDictionary(pair => pair.Key, pair => Of(pair.Value.Target, pair.Value.Damage)),
            Attacks = rows.ToImmutableDictionary(pair => pair.Key, pair => Of(pair.Value.Target, ImmutableDictionary<int, double>.Empty.Add(1, 1.0))),
        };
    }

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static CardHalf Half(string type, int? amount, string yaml) =>
        new([new Ability("A", type, amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static CardHalf Move => Half("Move", 1, "Move: 1\n");

    private static AbilityCard Card(int id, CardHalf top, CardHalf? bottom = null) =>
        new(id, MedicClass, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom ?? Move);

    private static AbilityCard ConditionCard(string condition, int id = 51) =>
        Card(id, Half(condition, null, $"{condition}: True\nRange: 5\nFilter: Enemy\n"));

    private static CardHalf Attack(int amount, string extra = "") => Half("Attack", amount, $"Attack: {amount}\nRange: 5\n{extra}");

    /// <summary>The state with next round priced against <paramref name="next"/>.</summary>
    private static TurnState Ahead(Func<LiveBoard, MonsterReply> next, params BoardFigure[] figures)
    {
        var start = BoardSketch.State(Row, figures);
        return start.WithAhead(new RoundAhead(next, start.Live));
    }

    private static TurnState HavingActed(TurnState state, params int[] oozes) => state.WithActed([.. oozes.Select(KeyOf)]);

    /// <summary>The best way to play the card's own top half.</summary>
    private static TurnOption Top(TurnState state, AbilityCard card, Func<LiveBoard, MonsterReply> reply, ImmutableArray<DeckGroup> deck = default) =>
        GreedyTurn.RankHalf(state, card, HalfSlot.Top, deck.IsDefault ? [] : deck, reply).Single(option => !option.Halves[0].IsDefault);

    private static IEnumerable<int> TargetsOf(TurnOption turn) => turn.Halves[0].Play.Steps.OfType<TargetStep>().SelectMany(step => step.Targets);

    // ---- when it counts ----

    [Theory]
    [InlineData("Stun")]
    [InlineData("Disarm")]
    public void A_monster_yet_to_act_that_is_stopped_takes_its_whole_share_off_the_damage_still_to_take(string condition)
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()), ConditionCard(condition), brutes);

        Assert.Equal([1], TargetsOf(best));
        Assert.Equal(0.0, best.Exposure, precision: 9);
        Assert.Equal(0.0, best.NextRound, precision: 9);
        Assert.Equal(0.0, best.Score, precision: 9);
    }

    [Fact]
    public void Stunning_a_monster_that_has_had_its_turn_changes_next_round_alone()
    {
        // This round's reply lists the ooze still, which the real one would not, to show that nothing comes off this round for it.
        var brutes = Brutes((Ooze(), 4));

        var best = Top(HavingActed(Ahead(brutes, Medic(), Ooze(), Ally()), 3), ConditionCard("Stun"), brutes);

        Assert.Equal([1], TargetsOf(best));
        Assert.Equal(4.0, best.Exposure, precision: 9);
        Assert.Equal(4.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Immobilizing_a_monster_that_has_had_its_turn_is_priced_on_next_rounds_forecast_of_it_alone()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(HavingActed(Ahead(brutes, Medic(), Ooze(), Ally()), 3), ConditionCard("Immobilize"), NothingComing);

        Assert.Equal(0.0, best.Exposure, precision: 9);
        Assert.Equal(4.0, best.NextRound, precision: 9);
    }

    // ---- what the monster does with it ----

    [Fact]
    public void An_immobilized_monster_that_cannot_reach_anyone_takes_nothing()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()), ConditionCard("Immobilize"), brutes);

        Assert.Equal(0.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void An_immobilized_monster_beside_the_actor_still_attacks()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(2), Ooze(), Ally()), ConditionCard("Immobilize"), brutes);

        Assert.Equal(4.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void An_immobilized_monster_the_actor_steps_beside_still_attacks_in_the_turn_it_ends_on()
    {
        // The charge moves up and hits for 6, which is worth the 4 the immobilized ooze then does to the medic beside it.
        var brutes = Brutes((Ooze(), 4));
        var charge = new CardHalf([new Ability("A", "Move", 1, SongCards.Body("Move: 1\n")), new Ability("B", "Attack", 6, SongCards.Body("Attack: 6\n"))], 0, [], YMapping.Empty);
        var state = Ahead(brutes, Medic(), Ooze(), Ally());

        var best = TurnSearch.Rank(state, ConditionCard("Immobilize"), Card(52, Move, charge), [], brutes)
            .First(turn => turn.Halves.Any(half => half.Value.Inflicted.Any(put => put.Condition == "Immobilize")) && turn.Damage > 0);

        Assert.Equal(2, state.Board.TileOf(best.Halves[^1].Value.EndHex).X);
        Assert.Equal(6.0, best.Damage, precision: 9);
        Assert.Equal(4.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void A_muddled_monster_is_forecast_again_and_does_what_it_does_then()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()), ConditionCard("Muddle"), brutes);

        Assert.Equal(2.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void The_condition_goes_on_the_monster_it_stops_the_most_of_and_the_others_still_act()
    {
        var brutes = Brutes((Ooze(3), 2), (Ooze(4), 5));

        var best = Top(Ahead(brutes, Medic(), Ooze(3), Ooze(4), Ally()), ConditionCard("Disarm"), brutes);

        Assert.Equal([2], TargetsOf(best));
        Assert.Equal(2.0, best.Exposure, precision: 9);
    }

    // ---- when it does nothing ----

    [Fact]
    public void A_monster_immune_to_the_condition_does_not_take_it()
    {
        var brutes = Brutes((Ooze(), 4));
        var immune = ConditionRules.None with { IsImmune = (_, condition) => condition == "Stun" };

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()).WithConditionRules(immune), ConditionCard("Stun"), brutes);

        Assert.Empty(best.Halves[0].Value.Inflicted);
        Assert.Equal(4.0, best.Exposure, precision: 9);
    }

    [Theory]
    [InlineData("Stun")]
    [InlineData("Muddle")]
    public void A_monster_that_has_the_condition_already_takes_no_second_one(string condition)
    {
        var brutes = Brutes((Ooze(), 4));
        var state = Ahead(brutes, Medic(), Ooze(3, condition), Ally());

        var plays = LegalPlays.Of(state, CardEffects.Of(ConditionCard(condition).Top))
            .Select(play => PlayValues.Of(state, CardEffects.Of(ConditionCard(condition).Top), play, []));

        Assert.All(plays, value => Assert.Empty(value.Inflicted));
    }

    [Fact]
    public void A_stun_on_a_monster_the_turn_may_kill_counts_for_the_chance_it_lives()
    {
        // Half the time the attack takes all 10, and half the time nothing: the stunned monster does nothing either way, and next round it
        // is there half the time.
        var card = Card(54, Attack(10, "Condition: Stun\n"));
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()), card, brutes, CoinFlip);

        Assert.Equal(0.0, best.Exposure, precision: 9);
        Assert.Equal(2.0, best.NextRound, precision: 9);
    }

    // ---- the second half and the songs ----

    [Fact]
    public void A_shield_after_a_stun_takes_nothing_off_the_attacks_of_the_stunned_monster()
    {
        var brutes = Brutes((Ooze(), 4));
        var start = Ahead(brutes, Medic(), Ooze(), Ally());
        var stunned = start.WithApplied(Of(KeyOf(3), ImmutableArray.Create("Stun")));
        var shieldTheTank = new PlayValue([], [], [new Gain(2, 2)], start.ActorHex, []);
        var reply = new GreedyTurn.ExposureCache(brutes).On(start.Live);
        var none = ImmutableDictionary<string, double>.Empty;

        Assert.Equal(2.0, GreedyTurn.Benefit(start, shieldTheTank, reply, none), precision: 9);
        Assert.Equal(0.0, GreedyTurn.Benefit(stunned, shieldTheTank, reply, none), precision: 9);
    }

    [Fact]
    public void A_stun_gives_up_what_a_retaliate_song_would_have_done_to_the_stunned_monsters_attacks()
    {
        var retaliate = new BoardSong(MedicClass, new Song(SongCards.AriaId, SongKind.Retaliate, 2, 2, SongCover.Allies));
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()).WithSongs(SongBoard.Of([retaliate])), ConditionCard("Stun"), brutes);

        Assert.Equal([1], TargetsOf(best));
        Assert.Equal(-2.0, best.Damage, precision: 9);
        Assert.Equal(0.0, best.Exposure, precision: 9);
    }

    // ---- what the play saves ----

    [Fact]
    public void A_turn_says_what_each_monster_it_stops_saves()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(), Ooze(), Ally()), ConditionCard("Stun"), brutes);

        var saving = Assert.Single(best.Savings);
        Assert.Equal(("OozeID", false), (saving.Monster, saving.NextRound));
        Assert.Equal(["Stun"], saving.Conditions);
        Assert.Equal(4.0, saving.Damage, precision: 9);
    }

    [Fact]
    public void A_saving_next_round_is_marked_as_next_rounds()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(HavingActed(Ahead(brutes, Medic(), Ooze(), Ally()), 3), ConditionCard("Immobilize"), NothingComing);

        var saving = Assert.Single(best.Savings);
        Assert.True(saving.NextRound);
        Assert.Equal(4.0, saving.Damage, precision: 9);
    }

    [Fact]
    public void A_condition_that_saves_nothing_is_not_listed_as_a_saving()
    {
        var brutes = Brutes((Ooze(), 4));

        var best = Top(Ahead(brutes, Medic(2), Ooze(), Ally()), ConditionCard("Immobilize"), brutes);

        Assert.Empty(best.Savings);
    }

    private static LivePlay Saves(ConditionSaving? saving) =>
        new("Card", [], 0, 0, 0, 3, 0, -3, "") { Saving = saving };

    [Theory]
    [InlineData(false, "Stunning the Hound saves 3.1 damage.")]
    [InlineData(true, "Stunning the Hound saves 3.1 damage next round.")]
    public void The_why_line_names_the_saving(bool nextRound, string sentence)
    {
        var why = PlayWhy.Of(1, Saves(new ConditionSaving("Hound", ["Stun"], 3.1, nextRound)), Saves(null), null);

        Assert.Contains(sentence, why, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_conditions_on_one_monster_are_named_together_below_the_best_play_too()
    {
        var best = Saves(null) with { Score = 0 };

        var why = PlayWhy.Of(2, Saves(new ConditionSaving("Hound", ["Immobilize", "Muddle"], 2, false)), best, null);

        Assert.EndsWith("Immobilizing and muddling the Hound saves 2 damage.", why, StringComparison.Ordinal);
    }
}
