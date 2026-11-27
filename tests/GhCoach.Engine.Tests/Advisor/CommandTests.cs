using GhCoach.Engine.Advisor;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What a commanded summon plays (docs/phase-3-plan.md, P3-M3): the card's nested abilities at the summon's own stats.</summary>
public sealed class CommandTests
{
    private static AbilityCard Card => AbilityCardParser.Parse(Samples.Root(RecordedHalvesTests.CommandCard));

    private static CardEffect CommandOn(CardHalf half) => Assert.Single(CardEffects.Of(half));

    [Fact]
    public void A_command_adds_its_numbers_to_the_summons_own_move_and_attack()
    {
        var played = Command.For(CommandOn(Card.Top), RecordedHalvesTests.Wolf);

        Assert.Equal(["Move", "Attack"], played.Select(effect => effect.Type));
        Assert.Equal(3, played[0].Amount); // move +0 on a move of 3
        Assert.Equal((3, null, 1), (played[1].Amount, played[1].Range, played[1].Targets)); // attack +1 on 2, melee, one target
    }

    [Fact]
    public void A_number_marked_as_the_whole_amount_replaces_the_summons_stat()
    {
        var attack = Assert.Single(Command.For(CommandOn(Card.Bottom), RecordedHalvesTests.Wolf));

        Assert.Equal((4, null, 2), (attack.Amount, attack.Range, attack.Targets));
    }

    [Fact]
    public void A_ranged_summon_keeps_its_range_and_a_range_of_one_is_melee()
    {
        var archer = RecordedHalvesTests.Wolf with { Range = 3 };
        var adjacent = RecordedHalvesTests.Wolf with { Range = 1 };

        Assert.Equal(3, Command.For(CommandOn(Card.Top), archer)[1].Range);
        Assert.Null(Command.For(CommandOn(Card.Top), adjacent)[1].Range);
    }

    [Fact]
    public void Only_a_command_can_be_played_by_a_summon()
    {
        var attack = Assert.Single(CardEffects.Of(AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge)).Top));

        Assert.Throws<ArgumentException>(() => Command.For(attack, RecordedHalvesTests.Wolf));
    }

    [Fact]
    public void The_character_who_gives_the_command_does_not_move_with_the_summon()
    {
        var state = State(Map("......"), Player("Knight", 0), Summon("WolfID", 1));

        var play = Assert.Single(LegalPlays.Of(state, CardEffects.Of(Card.Top)));

        Assert.Equal(state.ActorHex, play.EndHex);
        Assert.Equal(Command.Type, Assert.IsType<UnchosenStep>(Assert.Single(play.Steps)).Type);
    }
}
