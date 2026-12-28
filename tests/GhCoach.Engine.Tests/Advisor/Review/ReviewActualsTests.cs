using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor.Review;

/// <summary>What a character actually did from its turn to the end of the round, to set beside what was predicted (docs/phase-4-plan.md §4f decision 4).</summary>
public sealed class ReviewActualsTests
{
    private const string Knight = "KnightID";
    private const string Archer = "ArcherID";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Hit(string by, int damage, int health, int round = 1, string victim = "g1") =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorDamaged','ActorClassID':'OozeID','ActorType':'Enemy','ActorGuid':'{victim}',"
            + $"'ActedOnByClassID':'{by}','ActedOnType':'Player','DamageTaken':{damage},'Health':{health},'Round':{round}}}}}");

    private static string Hurt(string who, string by, int damage, int round = 1) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorDamaged','ActorClassID':'{who}','ActorType':'Player','ActedOnByClassID':'{by}','ActedOnType':'Enemy',"
            + $"'DamageTaken':{damage},'Health':5,'Round':{round}}}}}");

    private static string Healed(string who, string by, int amount, int round = 1) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorHealed','ActorClassID':'{who}','ActorType':'Player','ActedOnByClassID':'{by}','ActedOnType':'Player',"
            + $"'HealAmount':{amount},'Health':6,'MaxHealth':8,'Round':{round}}}}}");

    private static string Live(int round) =>
        J($"{{'v':1,'kind':'live','phase':'ActionSelection','round':{round},'players':[],'heroSummons':[],'monsters':[]}}");

    private static IReadOnlyList<JournalEvent> History(params string[] lines) => JournalReader.Read(lines).Events;

    [Fact]
    public void The_characters_effective_damage_kills_and_healing_are_counted_and_the_party_damage_taken_after_the_turn()
    {
        var history = History(Live(1), Hit(Knight, 3, 0), Healed(Knight, Knight, 2), Healed(Archer, Knight, 1), Hurt(Knight, "OozeID", 2));

        var actual = ReviewActuals.Of(history, from: 0, round: 1, Knight);

        Assert.Equal(new ReviewFigures(3, 1, 3, 2), actual);
    }

    [Fact]
    public void Overkill_is_left_out_of_the_damage()
    {
        // Five damage on a monster with three health: the game's own health after the hit is -2.
        var history = History(Live(1), Hit(Knight, 5, -2));

        var actual = ReviewActuals.Of(history, from: 0, round: 1, Knight);

        Assert.Equal(3, actual.Damage);
        Assert.Equal(1, actual.Kills);
    }

    [Fact]
    public void Another_characters_damage_and_healing_are_not_the_characters()
    {
        var history = History(Live(1), Hit(Archer, 4, 1, victim: "g2"), Healed(Knight, Archer, 2));

        var actual = ReviewActuals.Of(history, from: 0, round: 1, Knight);

        Assert.Equal(new ReviewFigures(0, 0, 0, 0), actual);
    }

    [Fact]
    public void Only_the_events_from_the_turn_on_are_counted()
    {
        var history = History(Hit(Knight, 3, 0, victim: "g0"), Live(1), Hit(Knight, 2, 1), Hurt(Archer, "OozeID", 4));

        // Index 1 is the live line that opens the turn: the hit before it was made before the turn began.
        var actual = ReviewActuals.Of(history, from: 1, round: 1, Knight);

        Assert.Equal(new ReviewFigures(2, 0, 0, 4), actual);
    }

    [Fact]
    public void The_next_round_is_not_counted()
    {
        var history = History(Live(1), Hit(Knight, 2, 1), Live(2), Hit(Knight, 3, 0, round: 2, victim: "g3"), Hurt(Knight, "OozeID", 5, round: 2));

        var actual = ReviewActuals.Of(history, from: 0, round: 1, Knight);

        Assert.Equal(new ReviewFigures(2, 0, 0, 0), actual);
    }

    [Fact]
    public void A_character_that_did_nothing_in_the_stretch_did_zero()
    {
        var actual = ReviewActuals.Of(History(Live(1)), from: 0, round: 1, Knight);

        Assert.Equal(new ReviewFigures(0, 0, 0, 0), actual);
    }
}
