using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Poison that is already on the board (docs/phase-3-plan.md §3h, Step 0): an attack on a poisoned figure is 1 stronger, and a heal on one
/// restores no health but cures it, which is worth the 1 each later attack on it no longer does. A heal also cures Wound.
/// </summary>
public sealed class PoisonTests
{
    private const string Tank = "TankID";
    private const string Archer = "ArcherID";
    private const int MenderId = 31;
    private const int FillerId = 32;
    private const int HymnId = 360;

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static BoardFigure Medic(int x = 1) => BoardSketch.Player("MedicID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ally(string classId, int x, int health, params string[] conditions) =>
        BoardSketch.Player(classId, x, 0, conditions) with { Health = health, MaxHealth = 8, CardsPlayed = [30, 31] };

    private static BoardFigure Ooze(int x, int health = 10, params string[] conditions) =>
        BoardSketch.Monster("OozeID", x, 0, "enemy", conditions) with { Health = health, MaxHealth = 10 };

    private static readonly string OozeKey = MonsterReply.KeyOf(Ooze(7));

    private static readonly ImmutableArray<DeckGroup> Doubling =
        [new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 2), false), 1)];

    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static CardHalf Half(string type, int amount, string extra = "") =>
        new([new Ability("A", type, amount, extra.Length == 0 ? YMapping.Empty : SongCards.Body(extra))], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "MedicID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Heal 2 within 3, for one ally; the bottom moves 1.</summary>
    private static readonly AbilityCard Mender = Card(MenderId, Half("Heal", 2, "Range: 3\nTarget: 1\nFilter: Ally\n"), Half("Move", 1));

    private static readonly AbilityCard Filler = Card(FillerId, Half("Attack", 1), Half("Move", 1));

    /// <summary>A heal song: each ally is healed 1 at the start of its turn.</summary>
    private static readonly AbilityCard Hymn = SongCards.Card(HymnId, SongCards.HealSong(1), SongCards.Half("Move", 1));

    private static ImmutableDictionary<string, T> Of<T>(string key, T value) => ImmutableDictionary<string, T>.Empty.Add(key, value);

    /// <summary>The ooze makes <paramref name="attacks"/> attacks of 2 on the tank, each 1 stronger while the tank is poisoned, as the forecast has it.</summary>
    private static Func<LiveBoard, MonsterReply> OnTheTank(double attacks) => board =>
    {
        var damage = (board.Figures.Single(figure => figure.ClassId == Tank).Has("Poison") ? 3.0 : 2.0) * attacks;
        return new MonsterReply(Of(Tank, damage))
        {
            ByMonster = Of(OozeKey, Of(Tank, damage)),
            Attacks = Of(OozeKey, Of(Tank, ImmutableDictionary<int, double>.Empty.Add(1, attacks))),
        };
    };

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static bool Heals(TurnOption turn, string classId) =>
        turn.Halves.SelectMany(half => half.Steps).Any(step => step.StartsWith($"heal {classId} at", StringComparison.Ordinal));

    private static PlayValue Played(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck) =>
        PlayValues.Of(state, half, LegalPlays.Of(state, half).First(play => play.Steps.OfType<TargetStep>().All(step => !step.Targets.IsEmpty)), deck);

    private static ImmutableArray<CardEffect> HealFive => [BoardSketch.Effect("Heal", 5, range: 2, filter: ["Ally"])];

    // ---- attacks on a poisoned enemy ----

    [Fact]
    public void An_attack_on_a_poisoned_enemy_is_one_stronger()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(2, 10, "Poison"));

        var value = Played(state, [BoardSketch.Effect("Attack", 2)], []);

        Assert.Equal(3.0, value.Damage, precision: 9);
    }

    [Fact]
    public void Poison_is_added_before_the_modifier_so_a_doubling_card_doubles_it()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(2, 10, "Poison"));

        var value = Played(state, [BoardSketch.Effect("Attack", 2)], Doubling);

        Assert.Equal(6.0, value.Damage, precision: 9);
    }

    [Fact]
    public void Poison_raises_the_chance_to_kill()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(2, 3, "Poison"));

        var value = Played(state, [BoardSketch.Effect("Attack", 2)], CoinFlip);

        Assert.Equal(0.5, value.Kills, precision: 9);
        Assert.Equal(1.5, value.Damage, precision: 9);
    }

    // ---- heals ----

    [Fact]
    public void A_heal_on_a_poisoned_ally_restores_no_health_and_cures_it()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 6, "Poison"));

        var value = Played(state, HealFive, []);

        Assert.Equal(0.0, value.Healing);
        Assert.Equal([1], value.Cleansed);
    }

    [Fact]
    public void A_heal_on_a_wounded_ally_restores_health_and_cures_the_wound()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 6, "Wound"));

        var value = Played(state, HealFive, []);

        Assert.Equal(2.0, value.Healing);
        Assert.Equal([1], value.Cleansed);
    }

    [Fact]
    public void A_second_heal_on_an_ally_the_first_one_cured_restores_health()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 6, "Poison"));

        var value = Played(state, [.. HealFive, .. HealFive], []);

        Assert.Equal(2.0, value.Healing);
        Assert.Equal([1], value.Cleansed);
    }

    [Fact]
    public void The_board_after_a_cure_has_neither_poison_nor_wound_and_the_one_before_it_is_left_alone()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 6, "Poison", "Wound", "Muddle"));

        var next = HypotheticalBoard.Next(state, Played(state, HealFive, []));

        Assert.Equal(["Muddle"], next.Live.Figures[1].Conditions);
        Assert.Equal(["Poison", "Wound", "Muddle"], state.Live.Figures[1].Conditions);
    }

    [Fact]
    public void A_heal_that_would_cure_someone_is_offered_before_leaving_it_out()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison"));

        var first = LegalPlays.Of(state, HealFive)[0];

        Assert.Equal([1], Assert.IsType<TargetStep>(first.Steps[0]).Targets);
    }

    [Fact]
    public void A_heal_that_cures_no_one_is_still_offered_left_out_first()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8));

        var first = LegalPlays.Of(state, HealFive)[0];

        Assert.Empty(Assert.IsType<TargetStep>(first.Steps[0]).Targets);
    }

    [Fact]
    public void Boards_that_differ_only_in_a_party_figures_poison_are_told_apart()
    {
        var poisoned = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison")).Live;
        var clean = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8)).Live;

        Assert.NotEqual(GreedyTurn.ExposureCache.KeyOf(poisoned), GreedyTurn.ExposureCache.KeyOf(clean));
    }

    // ---- turns ----

    [Fact]
    public void A_heal_that_cures_an_ally_under_attack_is_played_and_lowers_the_damage_still_to_take()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison"), Ooze(7));

        var best = TurnSearch.Rank(state, Mender, Filler, [], OnTheTank(1))[0];

        Assert.True(Heals(best, Tank));
        Assert.Equal(2.0, best.Exposure, precision: 9);
        Assert.Contains("heal TankID at (2,0) (cures Poison)", best.Halves.SelectMany(half => half.Steps));
    }

    [Fact]
    public void A_cure_nothing_can_reach_adds_nothing_this_round_but_is_still_played()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison"), Ooze(7));

        var options = TurnSearch.Rank(state, Mender, Filler, [], NothingComing);

        Assert.True(Heals(options[0], Tank));
        Assert.Equal((0.0, 0.0), (options[0].Healing, options[0].Exposure));
        Assert.Equal(options.First(option => !Heals(option, Tank)).Score, options[0].Score, precision: 9);
    }

    [Fact]
    public void A_cure_is_worth_1_for_each_attack_expected_on_the_ally_next_round()
    {
        var start = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison"), Ooze(7));
        var state = start.WithAhead(new RoundAhead(OnTheTank(2), start.Live));

        var best = TurnSearch.Rank(state, Mender, Filler, [], NothingComing)[0];

        Assert.True(Heals(best, Tank));
        Assert.Equal(2.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Curing_is_chosen_over_a_little_health_when_the_attacks_to_come_cost_more_and_not_otherwise()
    {
        // The tank is poisoned and unhurt; the archer is 1 short. One heal, one target.
        var start = BoardSketch.State(Row, Medic(), Ally(Tank, 2, 8, "Poison"), Ally(Archer, 3, 7), Ooze(7));
        var attacked = start.WithAhead(new RoundAhead(OnTheTank(2), start.Live));

        Assert.True(Heals(TurnSearch.Rank(attacked, Mender, Filler, [], OnTheTank(1))[0], Tank));
        Assert.True(Heals(GreedyTurn.RankHalf(attacked, Mender, HalfSlot.Top, [], OnTheTank(1))[0], Tank));
        Assert.True(Heals(GreedyTurn.RankHalf(start, Mender, HalfSlot.Top, [], NothingComing)[0], Archer));
    }

    // ---- heal songs ----

    private static SongBoard HymnUp => SongBoard.Of([new BoardSong("MedicID", SongReader.Of(Hymn)!)]);

    private static TurnState Singing(BoardFigure tank, bool songUp = false) =>
        BoardSketch.State(Row, Medic(), tank, Ooze(7)).WithSongs(songUp ? HymnUp : SongBoard.None);

    [Fact]
    public void A_heal_song_gives_a_poisoned_ally_no_health_this_round_and_heals_it_next_round()
    {
        var state = Singing(Ally(Tank, 2, 4, "Poison"));

        Assert.Equal(0.0, SongPricing.Healed(HymnUp, state));
        Assert.Equal(1.0, SongPricing.Healed(HymnUp, state, nextRound: true));
    }

    [Fact]
    public void A_heal_song_that_cures_before_the_allys_turn_takes_the_poison_off_this_rounds_attacks()
    {
        var state = Singing(Ally(Tank, 2, 8, "Poison"));
        var coming = Coming.Of(OnTheTank(2)(state.Live), state.Live);
        var none = ImmutableDictionary<string, double>.Empty;

        Assert.Equal(6.0, SongPricing.Taken(coming, SongBoard.None, state, none), precision: 9);
        Assert.Equal(4.0, SongPricing.Taken(coming, HymnUp, state, none), precision: 9);
    }

    [Fact]
    public void A_heal_song_sung_takes_the_poison_off_next_rounds_attacks_too()
    {
        var start = Singing(Ally(Tank, 2, 8, "Poison"));
        var state = start.WithAhead(new RoundAhead(OnTheTank(2), start.Live));

        var best = TurnSearch.Rank(state, Hymn, Filler, [], NothingComing)[0];

        Assert.Equal(2.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_heal_adds_nothing_next_round_when_a_heal_song_already_up_would_have_cured_the_ally()
    {
        var start = Singing(Ally(Tank, 2, 8, "Poison"), songUp: true);
        var state = start.WithAhead(new RoundAhead(OnTheTank(2), start.Live));

        var options = TurnSearch.Rank(state, Mender, Filler, [], NothingComing);

        Assert.All(options, option => Assert.Equal(0.0, option.NextRound, precision: 9));
    }
}
