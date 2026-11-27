using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>
/// A movement song adds to what the figures it covers do (docs/phase-3-plan.md §3j): Song of Speed gives every ally of the singer one more
/// hex on each move and one more range on each ranged attack, their summons' turns and commanded moves included. The singer gets neither.
/// </summary>
public sealed class SongBonusTests
{
    private const string Singer = "SoothsingerID";
    private const string Tyrant = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";

    private static readonly BoardMap Row = Map("..........");

    private static SongBoard Speed => SongBoard.Of(
        [new BoardSong(Singer, new Song(350, SongKind.Other, 0, 0, SongCover.Allies) { MoveBonus = 1, RangeBonus = 1 })]);

    private static (int X, int Y)[] MovesTo(TurnState state, ImmutableArray<CardEffect> half) =>
        Tiles(state, LegalPlays.Of(state, half).Select(play => play.EndHex).Distinct());

    private static int FarthestMove(TurnState state, ImmutableArray<CardEffect> half) => MovesTo(state, half).Max(tile => tile.X);

    private static string[] Reached(TurnState state, CardEffect attack) =>
    [
        .. LegalPlays.Of(state, [attack])
            .SelectMany(play => play.Steps.OfType<TargetStep>().SelectMany(step => step.Targets))
            .Distinct()
            .Select(target => $"{state.Live.Figures[target].ClassId}@{state.Live.Figures[target].X}"),
    ];

    [Fact]
    public void The_songs_bonus_goes_to_the_singers_allies_and_their_summons_but_not_to_the_singer()
    {
        var songs = Speed;

        Assert.Equal(new SongBonus(1, 1), songs.BonusFor(Tyrant));
        Assert.Equal(new SongBonus(1, 1), songs.BonusFor(Bear));
        Assert.Equal(new SongBonus(0, 0), songs.BonusFor(Singer));
        Assert.Equal(new SongBonus(0, 0), SongBoard.None.BonusFor(Tyrant));
    }

    [Fact]
    public void A_covered_figure_moves_one_hex_further()
    {
        var plain = State(Row, Player(Tyrant, 0));
        var sung = plain.WithSongs(Speed);

        Assert.Equal(3, FarthestMove(plain, [Effect("Move", 3)]));
        Assert.Equal(4, FarthestMove(sung, [Effect("Move", 3)]));
        Assert.Equal(3, FarthestMove(sung, LegalPlays.DefaultBottom));
    }

    [Fact]
    public void The_singer_herself_moves_no_further()
    {
        var sung = State(Row, Player(Singer, 0)).WithSongs(Speed);

        Assert.Equal(3, FarthestMove(sung, [Effect("Move", 3)]));
    }

    [Fact]
    public void A_ranged_attack_reaches_one_hex_further_and_a_melee_one_does_not()
    {
        var plain = State(Row, Player(Tyrant, 0), Monster("OozeID", 4), Monster("BatID", 2));
        var sung = plain.WithSongs(Speed);

        Assert.Equal(["BatID@2"], Reached(plain, Effect("Attack", 2, range: 3)));
        Assert.Equal(["BatID@2", "OozeID@4"], Reached(sung, Effect("Attack", 2, range: 3)).Order(StringComparer.Ordinal));
        Assert.Empty(Reached(sung, Effect("Attack", 2)));
    }

    // ---- summons ----

    private static HeroSummon Stats(string stats) =>
        CatalogueParser.ParseHeroSummon(Samples.Root($"""
            Parser: HeroSummon
            ID: BeastID
            LocKey: $Beast$
            Model: Beast
            Health: 8
            {stats}
            """));

    private static CommandRules Rules(string bearStats) =>
        new(new Dictionary<string, HeroSummon> { [Bear] = Stats(bearStats) }, new Dictionary<string, string> { [Bear] = Tyrant });

    private static BoardFigure Master(int x) => Player(Tyrant, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Beast(int x) => Summon(Bear, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Foe(int x) => Monster("StrongID", x) with { Health = 10, MaxHealth = 10 };

    private static GreedyTurn.ExposureCache Quiet() => new(_ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

    private static double OpeningDamage(TurnState state, CommandRules rules) =>
        OpeningSummons.Play(state, OpeningSummons.BeforeChoice(state, rules), rules, [], Quiet()).Openings.Sum(opening => opening.Value.Damage);

    [Theory]
    [InlineData("Move: 3\nAttack: 2\nRange: 1", 6)] // it needs 4 hexes to stand next to the monster
    [InlineData("Move: 0\nAttack: 2\nRange: 3", 5)] // it can't move, and the monster is 4 away
    public void A_summons_own_turn_gets_the_bonus(string stats, int foeAt)
    {
        var plain = State(Row, Master(0), Beast(1), Foe(foeAt));
        var rules = Rules(stats);

        Assert.Equal(0.0, OpeningDamage(plain, rules), precision: 9);
        Assert.Equal(2.0, OpeningDamage(plain.WithSongs(Speed), rules), precision: 9);
    }

    [Fact]
    public void A_commanded_move_gets_the_bonus()
    {
        var rules = Rules("Move: 3\nAttack: 2\nRange: 1") with { Companions = new Dictionary<string, string> { [Tyrant] = Bear } };
        var command = AbilityCardParser.Parse(Samples.Root("""
            Parser: AbilityCard
            Name: $ABILITY_CARD_Charge$
            Character: BeastTyrantID
            ID: 909
            Level: 1
            Initiative: 29
            Discard: [Discard,Discard]
            Data:
                Top:
                    Abilities:
                        TAlly:
                            ControlActor:
                                Abilities:
                                    TAllyMove:
                                        Move: 2
                                        StrengthIsBase: True
                                    TAllyAttack:
                                        Attack: 2
                                        StrengthIsBase: True
                                        RangeIsBase: True
                                ControlActorType: Player
                            Target: -1
                            Targeting: All
                            Filter: Companion
                Bottom:
                    Abilities:
                        BHeal:
                            Heal: 1
                            Filter: Self
            """));
        var state = State(Row, Master(0), Beast(1), Foe(5)).WithSongs(Speed); // 3 hexes to stand next to it
        var slot = new GreedyTurn.Slot(command, HalfSlot.Top, false);
        var play = LegalPlays.Of(state, slot.Effects).Single();

        var reached = GreedyTurn.Advance(
            state, slot, play, PlayValues.Of(state, slot.Effects, play, []), ImmutableDictionary<string, double>.Empty, [], Quiet(), rules);

        Assert.Equal(2.0, Assert.Single(reached.Half.Commanded).Value.Damage, precision: 9);
    }
}
