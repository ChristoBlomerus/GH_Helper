using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>A summon a card places: on the board at once for the monsters to go for, and worth its own turns after (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class PlacedSummonTests
{
    private const string Beast = "IronBeastID";
    private const int SummonCardId = 907;
    private const int PlainCardId = 12;

    private static readonly BoardMap Row = Map("..........");

    /// <summary>6 health, moves 3, attacks 2 up close.</summary>
    private static readonly CommandRules Rules = new(
        new Dictionary<string, HeroSummon> { [Beast] = new HeroSummon(Beast, "$beast$", [], 6, 3, 2, 0, YMapping.Empty) },
        new Dictionary<string, string> { [Beast] = "SummonerID" });

    /// <summary>Top: summon the beast, a lost card. Bottom: move 1.</summary>
    private static readonly AbilityCard SummonCard = AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Forge$
        Character: SummonerID
        ID: {SummonCardId}
        Level: 1
        Initiative: 22
        Discard: [Lost,Discard]
        Data:
            Top:
                Abilities:
                    TSummon:
                        Summon: {Beast}
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """));

    private static readonly AbilityCard PlainCard =
        new(PlainCardId, "SummonerID", "$plain$", "1", 40, CardPile.Discard, CardPile.Discard, Half("Heal", 1), Half("Move", 1));

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static BoardFigure Summoner(int x = 1) => Player("SummonerID", x) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze(int x) => Monster("OozeID", x) with { Health = 9, MaxHealth = 9 };

    /// <summary>Priced for <paramref name="rounds"/> rounds still to come after this one.</summary>
    private static TurnState Start(int rounds = 20) =>
        State(Row, Summoner(), Ooze(3)).WithSummonRules(Rules).WithStamina(new StaminaPrice(4, 4, 4.8, rounds));

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    /// <summary>Every attack goes to the beast once it is there, else to the Summoner.</summary>
    private static ImmutableDictionary<string, double> ThreeAt(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add(board.Figures.Any(figure => figure.ClassId == Beast) ? Beast : "SummonerID", 3);

    private static TurnOption Summoning(TurnState state, Func<LiveBoard, ImmutableDictionary<string, double>> reply) =>
        GreedyTurn.Rank(state, SummonCard, PlainCard, [], reply, Rules)
            .First(option => option.Halves.Any(half => half.CardId == SummonCardId && half.Slot == HalfSlot.Top && !half.IsDefault));

    [Fact]
    public void A_melee_summon_is_offered_nearest_an_enemy_and_only_there()
    {
        var play = Assert.Single(LegalPlays.Of(Start(), [Effect("Summon", 0, rawYaml: $"Summon: {Beast}")]));

        Assert.Equal([2], Assert.IsType<SummonStep>(Assert.Single(play.Steps)).Figures.Select(figure => figure.X));
    }

    [Fact]
    public void It_is_worth_its_turn_next_round_and_the_one_after()
    {
        var best = Summoning(Start(), Nothing);

        // It attacks the Ooze for 2 in each of the two rounds counted.
        Assert.Equal(4.0, best.NextRound, precision: 9);
        Assert.Single(best.SummonNotes);
    }

    [Fact]
    public void It_is_counted_for_no_more_rounds_than_it_is_expected_to_live_or_the_scenario_has()
    {
        var hurried = Summoning(Start(), ThreeAt); // 6 health, 3 a round: two rounds, which is also the cap
        var last = Summoning(Start(rounds: 1), Nothing);

        Assert.Equal(4.0, hurried.NextRound, precision: 9);
        Assert.Equal(2.0, last.NextRound, precision: 9);
    }

    /// <summary>
    /// The plans are first played against no forecast at all, to order them. A summon's worth is kept once for a question, and must not be
    /// the one worked out then.
    /// </summary>
    [Fact]
    public void Its_rounds_come_from_the_questions_forecast_not_from_the_one_that_only_orders_the_plans()
    {
        static ImmutableDictionary<string, double> TwelveAt(LiveBoard board) =>
            ImmutableDictionary<string, double>.Empty.Add(board.Figures.Any(figure => figure.ClassId == Beast) ? Beast : "SummonerID", 12);

        // 6 health against 12 a round: half a turn of its 2 damage.
        Assert.Equal(1.0, Summoning(Start(), TwelveAt).NextRound, precision: 9);
    }

    [Fact]
    public void The_monsters_reply_counts_it_and_its_card_is_charged_as_lost()
    {
        var best = Summoning(Start(), ThreeAt);

        Assert.Equal(3.0, best.Exposure, precision: 9);
        Assert.True(best.StaminaCost > 0);
        Assert.DoesNotContain("Summon", best.Unpriced);
    }

    [Fact]
    public void Without_the_summons_stats_it_stays_played_as_printed()
    {
        var play = Assert.Single(LegalPlays.Of(State(Row, Summoner(), Ooze(3)), [Effect("Summon", 0, rawYaml: $"Summon: {Beast}")]));

        Assert.IsType<UnchosenStep>(Assert.Single(play.Steps));
    }
}
