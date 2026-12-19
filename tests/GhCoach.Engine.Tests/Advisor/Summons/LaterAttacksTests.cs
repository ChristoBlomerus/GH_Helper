using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// The attacks that come after a summon's death go to whoever the monsters would attack without it (docs/phase-3-plan.md §3k): the monsters
/// are forecast again on the board without it, and each monster is weighed between the two by how much of what it has for the summon comes
/// after it dies. The summon itself takes no more than the health it has left, as before.
/// </summary>
public sealed class LaterAttacksTests
{
    private const string Knight = "KnightID";
    private const string Singer = "SoothsingerID";
    private const string Bear = "BeastTyrantBearID";
    private const string Rat = "RatSwarmID";
    private const string Ooze = "OozeID";
    private const string Hound = "HoundEliteID";

    private static readonly BoardMap Row = Map("..........");
    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    private static string At(string classId, int x) => $"{classId}@{x},0";

    private static BoardFigure Ally(string classId, int x, int health) =>
        (classId is Knight or Singer ? Player(classId, x) : Summon(classId, x)) with { Health = health, MaxHealth = 10 };

    private static BoardFigure Foe(string classId, int x, int health = 20) => Monster(classId, x) with { Health = health, MaxHealth = health };

    // ---- forecasts to order ----

    /// <summary>What one monster does to one class: the damage in all and the attacks it is made in, all from the next hex.</summary>
    private sealed record Does(string Monster, string Whom, double Damage, double Attacks);

    private static MonsterReply Reply(params Does[] does)
    {
        var monsters = does.GroupBy(one => one.Monster).ToList();
        return new MonsterReply(does.GroupBy(one => one.Whom).ToImmutableDictionary(group => group.Key, group => group.Sum(one => one.Damage)))
        {
            ByMonster = monsters.ToImmutableDictionary(
                monster => monster.Key,
                monster => monster.ToImmutableDictionary(one => one.Whom, one => one.Damage)),
            Attacks = monsters.ToImmutableDictionary(
                monster => monster.Key,
                monster => monster.ToImmutableDictionary(one => one.Whom, one => ImmutableDictionary<int, double>.Empty.Add(1, one.Attacks))),
        };
    }

    /// <summary>A monster that does the same to the first of the classes in <paramref name="For"/> that is on the board.</summary>
    private sealed record Goes(string Monster, double Damage, double Attacks, params string[] For);

    /// <summary>A forecast that follows the board: a monster on it goes for whom it can, and does nothing when none of them is there.</summary>
    private static Func<LiveBoard, MonsterReply> Following(params Goes[] monsters) => board => Reply(
    [
        .. monsters
            .Where(monster => board.Figures.Any(figure => figure.Role == FigureRole.Monster && MonsterReply.KeyOf(figure) == monster.Monster))
            .Select(monster => (Monster: monster, Whom: monster.For.FirstOrDefault(classId => board.Figures.Any(figure => figure.ClassId == classId))))
            .Where(pair => pair.Whom is not null)
            .Select(pair => new Does(pair.Monster.Monster, pair.Whom!, pair.Monster.Damage, pair.Monster.Attacks)),
    ]);

    /// <summary>The ooze makes 3 attacks, 9 in all, on the bear while it is there, and the same on the knight once it isn't.</summary>
    private static readonly Func<LiveBoard, MonsterReply> OnTheBearThenTheKnight = Following(new Goes(At(Ooze, 6), 9, 3, Bear, Knight));

    /// <summary>The same, with no one else for the ooze to go for once the bear isn't there.</summary>
    private static readonly Func<LiveBoard, MonsterReply> OnTheBearAlone = Following(new Goes(At(Ooze, 6), 9, 3, Bear));

    private static double Round(double value) => Math.Round(value, 9);

    private static string Written(MonsterComing monster) =>
        string.Create(CultureInfo.InvariantCulture, $"{monster.Key} {Round(monster.Alive)} {monster.Health} ")
        + string.Join(',', monster.DamageByClass.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={Round(pair.Value)}"))
        + " "
        + string.Join(',', monster.Attacks.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .SelectMany(byClass => byClass.Value.OrderBy(pair => pair.Key).Select(pair => $"{byClass.Key}@{pair.Key}={Round(pair.Value)}")));

    private static void AssertSame(Coming expected, Coming actual)
    {
        var classes = expected.Damage.Keys.Union(actual.Damage.Keys).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(classes.Select(classId => Round(expected.Damage.GetValueOrDefault(classId))), classes.Select(classId => Round(actual.Damage.GetValueOrDefault(classId))));
        Assert.Equal(classes.Select(classId => Round(expected.AttacksOn(classId))), classes.Select(classId => Round(actual.AttacksOn(classId))));
        Assert.Equal(expected.Monsters.Select(Written).Order(StringComparer.Ordinal), actual.Monsters.Select(Written).Order(StringComparer.Ordinal));
    }

    // ---- a forecast that can be made again without a figure (K2) ----

    /// <summary>The ooze goes for the bear and then the knight, and the hound for the knight alone.</summary>
    private static readonly Func<LiveBoard, MonsterReply> TwoMonsters =
        Following(new Goes(At(Ooze, 6), 9, 3, Bear, Knight), new Goes(At(Hound, 8), 4, 1, Knight));

    private static TurnState WithTheBear() => State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, 3), Foe(Ooze, 6), Foe(Hound, 8));

    private static TurnState WithoutTheBear() => State(Row, Ally(Knight, 0, 8), Foe(Ooze, 6), Foe(Hound, 8));

    private static ImmutableDictionary<string, ImmutableArray<string>> Stunned(string monster) =>
        ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add(monster, ["Stun"]);

    private static ImmutableDictionary<string, Casualty> MayBeDead(TurnState state, string monster, double chance) =>
        ImmutableDictionary<string, Casualty>.Empty.Add(
            monster,
            new Casualty(state.Live.Figures.Single(figure => MonsterReply.KeyOf(figure) == monster), chance, false));

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // a stun on one forecast is a stun on the other
    public void A_forecast_made_again_without_a_summon_is_the_one_made_on_the_board_without_it(bool stun)
    {
        var (with, without) = (WithTheBear(), WithoutTheBear());
        var applied = stun ? Stunned(At(Ooze, 6)) : with.Applied;
        var cache = new GreedyTurn.ExposureCache(TwoMonsters);

        var again = cache.On(with.Live).With(with, applied).Without([1]);

        AssertSame(new GreedyTurn.ExposureCache(TwoMonsters).On(without.Live).With(without, applied), again!);
    }

    [Fact]
    public void A_forecast_after_plays_that_may_have_killed_keeps_each_monsters_chance_without_the_summon()
    {
        var with = WithTheBear().WithCasualties(MayBeDead(WithTheBear(), At(Hound, 8), 0.25));
        var without = WithoutTheBear().WithCasualties(MayBeDead(WithoutTheBear(), At(Hound, 8), 0.25));
        var cache = new GreedyTurn.ExposureCache(TwoMonsters);

        var again = cache.ComingAfter(with).Without([1]);

        AssertSame(new GreedyTurn.ExposureCache(TwoMonsters).ComingAfter(without), again!);
        Assert.Equal(0.75, again!.Monsters.Single(monster => monster.Key == At(Hound, 8)).Alive, precision: 9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    public void Next_rounds_forecast_can_be_made_again_without_a_summon_too(double chance)
    {
        TurnState MaybeKilled(TurnState state) => chance > 0 ? state.WithCasualties(MayBeDead(state, At(Hound, 8), chance)) : state;
        var (with, without) = (MaybeKilled(WithTheBear()), MaybeKilled(WithoutTheBear()));
        var ahead = new RoundAhead(TwoMonsters, WithTheBear().Live);

        var again = ahead.NextAfter(with)!.Without([1]);

        AssertSame(new RoundAhead(TwoMonsters, WithoutTheBear().Live).NextAfter(without)!, again!);
    }

    [Fact]
    public void The_forecast_without_a_figure_is_made_once()
    {
        var asked = 0;
        var cache = new GreedyTurn.ExposureCache(board =>
        {
            Interlocked.Increment(ref asked);
            return TwoMonsters(board);
        });
        var state = WithTheBear();
        var coming = cache.On(state.Live).With(state, state.Applied);

        Assert.Same(coming.Without([1]), coming.Without([1]));
        Assert.Equal(2, asked); // the board, and the board without the bear
    }

    [Fact]
    public void A_forecast_that_does_not_say_which_monster_does_what_cant_be_made_again()
    {
        var state = WithTheBear();
        var cache = new GreedyTurn.ExposureCache(_ => MonsterReply.Total(NoShields.Add(Bear, 9.0)));

        Assert.Null(cache.On(state.Live).With(state, state.Applied).Without([1]));
    }

    // ---- passing the attacks on (K3) ----

    /// <summary>A forecast that, made again without figures, gives <paramref name="without"/>; every set asked is noted.</summary>
    private static Coming Remade(MonsterReply full, MonsterReply without, List<string> asked, TurnState state, ImmutableDictionary<string, Casualty>? casualties = null) =>
        Coming.Of(full, state.Live, casualties).RemadeBy(figures =>
        {
            asked.Add(string.Join(',', figures));
            return Coming.Of(without, state.Live, casualties);
        });

    private static TurnState Corridor() =>
        State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, 3), Ally(Rat, 3, 3), Foe(Ooze, 6), Foe(Hound, 8));

    private static (double Damage, double Attacks) On(Coming coming, string classId) => (Round(coming.Damage.GetValueOrDefault(classId)), Round(coming.AttacksOn(classId)));

    [Fact]
    public void A_doomed_summon_passes_on_the_share_of_the_monsters_attacks_that_come_after_it_dies()
    {
        var asked = new List<string>();
        var coming = Remade(Reply(new Does(At(Ooze, 6), Bear, 9, 3)), Reply(new Does(At(Ooze, 6), Knight, 9, 3)), asked, Corridor());

        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.25)]);

        Assert.Equal((2.25, 0.75), On(landed, Bear));
        Assert.Equal((6.75, 2.25), On(landed, Knight));
        var ooze = Assert.Single(landed.Monsters);
        Assert.Equal((1.0, 6.75), (ooze.Alive, Round(ooze.DamageByClass[Knight])));
        Assert.Equal(2.25, ooze.Attacks[Knight][1], precision: 9);
        Assert.Equal(["1"], asked);
    }

    [Fact]
    public void Two_doomed_summons_are_taken_off_together_and_each_monster_is_weighed_by_its_attacks_on_each()
    {
        var asked = new List<string>();
        var coming = Remade(
            Reply(new Does(At(Ooze, 6), Bear, 4, 2), new Does(At(Ooze, 6), Rat, 4, 2)),
            Reply(new Does(At(Ooze, 6), Knight, 8, 4)),
            asked,
            Corridor());

        // Half the bear's come after it dies, and all the rat's: 3 of the 4 attacks.
        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.5), new DoomedSummon(2, Rat, 1, 0.0)]);

        Assert.Equal((1.0, 0.5), On(landed, Bear));
        Assert.Equal((1.0, 0.5), On(landed, Rat));
        Assert.Equal((6.0, 3.0), On(landed, Knight));
        Assert.Equal(["1,2"], asked);
    }

    [Fact]
    public void Of_two_summons_of_a_class_only_the_doomed_one_is_taken_off()
    {
        var state = State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, 1), Ally(Bear, 3, 9), Foe(Ooze, 6));
        var asked = new List<string>();
        var coming = Remade(
            Reply(new Does(At(Ooze, 6), Bear, 9, 3)),
            Reply(new Does(At(Ooze, 6), Bear, 6, 2), new Does(At(Ooze, 6), Knight, 3, 1)),
            asked,
            state);

        // The doomed one has half the class's attacks, and the monster is weighed by that summon's share, 0.6.
        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 2, 0.4)]);

        Assert.Equal((7.2, 2.4), On(landed, Bear));
        Assert.Equal((1.8, 0.6), On(landed, Knight));
        Assert.Equal(["1"], asked);
    }

    [Fact]
    public void A_monster_found_only_without_them_adds_nothing()
    {
        var coming = Remade(
            Reply(new Does(At(Ooze, 6), Bear, 9, 3)),
            Reply(new Does(At(Ooze, 6), Knight, 9, 3), new Does(At(Hound, 8), Knight, 50, 5)),
            [],
            Corridor());

        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.0)]);

        Assert.Equal((9.0, 3.0), On(landed, Knight));
        Assert.Equal([At(Ooze, 6)], landed.Monsters.Select(monster => monster.Key));
    }

    [Fact]
    public void A_monster_that_attacks_no_doomed_summon_is_unchanged()
    {
        var coming = Remade(
            Reply(new Does(At(Ooze, 6), Bear, 9, 3), new Does(At(Hound, 8), Knight, 4, 1)),
            Reply(new Does(At(Ooze, 6), Knight, 9, 3), new Does(At(Hound, 8), Knight, 100, 10)),
            [],
            Corridor());

        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.25)]);

        Assert.Equal((10.75, 3.25), On(landed, Knight));
        Assert.Equal(4.0, landed.Monsters.Single(monster => monster.Key == At(Hound, 8)).DamageByClass[Knight], precision: 9);
    }

    [Fact]
    public void A_monster_that_may_be_dead_keeps_its_chance_when_its_attacks_are_passed_on()
    {
        var state = Corridor();
        var coming = Remade(
            Reply(new Does(At(Ooze, 6), Bear, 9, 3)),
            Reply(new Does(At(Ooze, 6), Knight, 9, 3)),
            [],
            state,
            MayBeDead(state, At(Ooze, 6), 0.4));

        var landed = LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.25)]);

        Assert.Equal((4.05, 1.35), On(landed, Knight));
        Assert.Equal((1.35, 0.45), On(landed, Bear));
        Assert.Equal(0.6, Assert.Single(landed.Monsters).Alive, precision: 9);
    }

    [Fact]
    public void With_nothing_to_pass_on_the_forecast_is_the_same_one_and_the_board_without_is_never_asked_about()
    {
        var asked = new List<string>();
        var coming = Remade(Reply(new Does(At(Ooze, 6), Bear, 9, 3)), Reply(new Does(At(Ooze, 6), Knight, 9, 3)), asked, Corridor());

        Assert.Same(coming, LaterAttacks.Landed(coming, []));
        Assert.Same(coming, LaterAttacks.Landed(coming, [new DoomedSummon(2, Rat, 1, 0.0)])); // nothing attacks the rat
        Assert.Empty(asked);
    }

    [Fact]
    public void A_reply_that_does_not_say_which_monster_does_what_passes_nothing_on()
    {
        var reply = Reply(new Does(At(Ooze, 6), Bear, 9, 3)) with { ByMonster = null };
        var coming = Remade(reply, Reply(), [], Corridor());

        Assert.Same(coming, LaterAttacks.Landed(coming, [new DoomedSummon(1, Bear, 1, 0.25)]));
    }

    // ---- the damage still to take (K4) ----

    private static ImmutableDictionary<string, double> LeftToEach(TurnState state, Func<LiveBoard, MonsterReply> reply, ImmutableDictionary<string, double>? shields = null) =>
        SongPricing.TakenByClass(new GreedyTurn.ExposureCache(reply).ComingAfter(state), state.Songs, state, shields ?? NoShields)
            .ToImmutableDictionary(damage => damage.ClassId, damage => Round(damage.Taken));

    private static TurnState KnightAndBear(int bearHealth) => State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, bearHealth), Foe(Ooze, 6));

    [Fact]
    public void The_attacks_after_a_summons_death_hurt_whoever_the_monsters_would_attack_without_it()
    {
        // 3 attacks of 3 on a bear on 1: one of them takes it, and the other two go to the knight.
        var left = LeftToEach(KnightAndBear(1), OnTheBearThenTheKnight);

        Assert.Equal((1.0, 6.0), (left[Bear], left[Knight]));
    }

    [Fact]
    public void With_no_one_else_in_reach_the_summon_takes_what_its_health_allows_and_no_one_else_anything()
    {
        var left = LeftToEach(KnightAndBear(1), OnTheBearAlone);

        Assert.Equal(1.0, left.Values.Sum(), precision: 9);
    }

    [Theory]
    [InlineData(9, 6.0)] // the rats live, and take both attacks passed on
    [InlineData(4, 4.0)] // they take no more than their health, and nothing is passed on from them in turn
    public void A_summon_that_lives_takes_the_attacks_passed_on_to_it_up_to_its_health(int ratHealth, double rats)
    {
        var state = State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, 1), Ally(Rat, 3, ratHealth), Foe(Ooze, 6));

        // 3 attacks of 3 on a bear on 1: one of them takes it, and the other two go to the rats.
        var left = LeftToEach(state, Following(new Goes(At(Ooze, 6), 9, 3, Bear, Rat)));

        Assert.Equal((1.0, rats, 0.0), (left[Bear], left[Rat], left.GetValueOrDefault(Knight)));
    }

    [Fact]
    public void A_summon_the_monsters_leave_alone_once_the_doomed_one_is_gone_takes_less()
    {
        // With the bear there the ooze hits it and the rats at once; without it, only the knight.
        MonsterReply Both(LiveBoard board) => board.Figures.Any(figure => figure.ClassId == Bear)
            ? Reply(new Does(At(Ooze, 6), Bear, 9, 3), new Does(At(Ooze, 6), Rat, 3, 1))
            : Reply(new Does(At(Ooze, 6), Knight, 9, 3));
        var state = State(Row, Ally(Knight, 0, 8), Ally(Bear, 2, 1), Ally(Rat, 3, 9), Foe(Ooze, 6));

        var left = LeftToEach(state, Both);

        // Two thirds of the ooze's turn comes after the bear dies: that share of what it has for the rats goes too.
        Assert.Equal((1.0, 1.0, 6.0), (left[Bear], left[Rat], left[Knight]));
    }

    [Fact]
    public void With_one_attack_coming_nothing_is_passed_on()
    {
        var left = LeftToEach(KnightAndBear(1), Following(new Goes(At(Ooze, 6), 9, 1, Bear, Knight)));

        Assert.Equal(1.0, left.Values.Sum(), precision: 9);
        Assert.Equal(0.0, left.GetValueOrDefault(Knight), precision: 9);
    }

    [Fact]
    public void A_shield_on_the_knight_comes_off_each_attack_passed_on_to_it()
    {
        var left = LeftToEach(KnightAndBear(1), OnTheBearThenTheKnight, NoShields.Add(Knight, 2));

        Assert.Equal((1.0, 2.0), (left[Bear], left[Knight]));
    }

    [Fact]
    public void A_shield_that_keeps_the_summon_alive_passes_nothing_on_and_the_board_without_it_is_never_asked_about()
    {
        var withoutTheBear = 0;
        var left = LeftToEach(
            KnightAndBear(4),
            board =>
            {
                if (board.Figures.All(figure => figure.ClassId != Bear))
                    withoutTheBear++;
                return OnTheBearThenTheKnight(board);
            },
            NoShields.Add(Bear, 2));

        Assert.Equal(3.0, left.Values.Sum(), precision: 9);
        Assert.Equal(0, withoutTheBear);
    }

    [Fact]
    public void A_heal_of_a_summon_is_worth_all_it_heals_when_the_attacks_it_lives_through_would_have_gone_to_someone_else()
    {
        var (hurt, healed) = (LeftToEach(KnightAndBear(3), OnTheBearThenTheKnight), LeftToEach(KnightAndBear(5), OnTheBearThenTheKnight));

        Assert.Equal((3.0, 4.5), (hurt[Bear], hurt[Knight]));
        Assert.Equal((5.0, 2.5), (healed[Bear], healed[Knight]));

        var start = State(Row, Ally(Bear, 1, 3), Player(Knight, 2) with { Health = 8, MaxHealth = 8 }, Foe(Ooze, 6));
        var knight = start.WithLive(start.Live, 1);
        var heal = PlayValues.Of(knight, [Effect("Heal", 2, filter: ["Ally"])], new Play([new TargetStep("Heal", 2, [0])], knight.ActorHex), []);

        Assert.Equal(2.0, GreedyTurn.Benefit(knight, heal, new GreedyTurn.ExposureCache(OnTheBearThenTheKnight).On(knight.Live), NoShields), precision: 9);
    }

    /// <summary>Hounds retaliate 3 on the figures next to them; the ooze does not.</summary>
    private static readonly MonsterDefences Retaliating =
        new(figure => figure.ClassId == Hound ? new MonsterDefence(0, [new Retaliation(3, 1)]) : MonsterDefence.None);

    /// <summary>17 cards that add nothing and 3 that double: an attack 2 kills a monster on 4 health 15 times in 100.</summary>
    private static readonly ImmutableArray<DeckGroup> RarelyDouble =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 17),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 2), false), 3),
    ];

    [Fact]
    public void A_summon_retaliate_may_have_killed_passes_on_the_attacks_for_that_chance()
    {
        // The bear on 4 attacks a retaliating hound on each side: it is there 0.0225 of the time unhurt, 0.255 left with 1, and gone otherwise.
        var state = State(Row, Ally(Bear, 1, 4), Ally(Knight, 4, 8), Foe(Hound, 0, 4), Foe(Hound, 2, 4), Foe(Ooze, 6)).WithDefences(Retaliating);
        PlayValue Strikes(TurnState at, int target) =>
            PlayValues.Of(at, [Effect("Attack", 2) with { MultiPass = true }], new Play([new TargetStep("Attack", 2, [target])], at.ActorHex), RarelyDouble);
        var once = HypotheticalBoard.Next(state, Strikes(state, 2));
        var twice = HypotheticalBoard.Next(once, Strikes(once, 3));

        var left = LeftToEach(twice, OnTheBearThenTheKnight);

        // Unhurt it lasts 4 × 3/9 + ½ of the 3 attacks, and with 1 left just one of them.
        var lives = 0.0225 * (4.0 * 3 / 9 + 0.5) / 3 + 0.255 / 3;
        Assert.Equal(9 * (1 - lives), left[Knight], precision: 9);
        Assert.Equal(0.0225 * 4 + 0.255, left[Bear], precision: 9);
    }

    // ---- retaliate songs and curses (K5) ----

    private static BoardSong Aria() => new(Singer, new Song(362, SongKind.Retaliate, 2, 2, SongCover.Allies));

    /// <summary>The singer on 0, the knight on 4, the bear on 1 health on 2 and the ooze on 6.</summary>
    private static TurnState SingerAndBear() => State(Row, Ally(Singer, 0, 8), Ally(Knight, 4, 8), Ally(Bear, 2, 1), Foe(Ooze, 6));

    private static TurnOption Finished(TurnState state, Func<LiveBoard, MonsterReply> reply) =>
        GreedyTurn.Finish([], state, NoShields, new GreedyTurn.ExposureCache(reply), null);

    [Theory]
    [InlineData(true, 6.0)] // the bear takes one of the ooze's three attacks and the knight the other two: all three are answered
    [InlineData(false, 2.0)] // with no one else in reach, only the one attack that comes while the bear lives is answered
    public void A_retaliate_song_answers_the_attacks_as_they_land(bool someoneElse, double damage)
    {
        var state = SingerAndBear().WithSongs(SongBoard.None.Sung(Singer, Aria().Song, 0));

        var turn = Finished(state, someoneElse ? OnTheBearThenTheKnight : OnTheBearAlone);

        Assert.Equal(damage, turn.Damage, precision: 9);
    }

    [Fact]
    public void Singing_a_retaliate_song_is_worth_the_attacks_passed_on_too()
    {
        var state = SingerAndBear();
        var sung = new PlayValue([], [], [], state.ActorHex, []) { Sung = Aria().Song };

        var worth = GreedyTurn.Benefit(state, sung, new GreedyTurn.ExposureCache(OnTheBearThenTheKnight).On(state.Live), NoShields);

        Assert.Equal(6.0, worth, precision: 9);
    }

    [Theory]
    [InlineData(true, 9.0)] // all 3 attacks land: 1 on the bear while it lives and 2 on the knight
    [InlineData(false, 3.0)] // with no one else, only the attack that comes while the bear lives
    public void A_curse_counts_the_attacks_as_they_land(bool someoneElse, double drawn)
    {
        var reply = someoneElse ? OnTheBearThenTheKnight : OnTheBearAlone;
        var state = State(Row, Ally(Knight, 4, 8), Ally(Bear, 2, 1), Foe(Ooze, 6));
        var cursed = state.WithApplied(ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add(At(Ooze, 6), [CardConditions.Curse]));

        var kept = Finished(state, reply).Exposure - Finished(cursed, reply).Exposure;

        var share = 1.0 / (ConditionRules.None.MonsterDeckSize + 1); // one curse among the deck's cards
        Assert.Equal(share * drawn, kept, precision: 9);
    }

    // ---- next round (K6) ----

    private static readonly ImmutableHashSet<string> OozeHasActed = [At(Ooze, 6)];

    [Fact]
    public void Next_round_a_monster_that_mostly_hits_a_doomed_summon_is_worth_what_it_would_do_to_the_others()
    {
        var state = KnightAndBear(1);
        state = state.WithAhead(new RoundAhead(OnTheBearThenTheKnight, state.Live));
        var killed = state.WithLive(state.Live with { Figures = state.Live.Figures.RemoveAt(2) }, 0);

        // The bear takes 1 of it and the knight 6: what the party is spared by killing the ooze.
        Assert.Equal(7.0, state.Ahead.Worth(killed, []), precision: 9);
    }

    [Fact]
    public void Next_round_stunning_a_monster_that_has_acted_saves_what_it_would_pass_on_too()
    {
        var state = KnightAndBear(1).WithActed(OozeHasActed);
        state = state.WithAhead(new RoundAhead(OnTheBearThenTheKnight, state.Live, acted: OozeHasActed));

        var saved = state.Ahead.Change(state, state.Songs, state.Live, Stunned(At(Ooze, 6)));

        Assert.Equal(7.0, saved, precision: 9);
    }
}
