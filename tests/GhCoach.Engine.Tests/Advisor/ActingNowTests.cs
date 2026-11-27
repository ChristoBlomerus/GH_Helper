using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Who is acting at this moment (docs/phase-3-plan.md, P3-M6). The live line does not say: the game's turn-start event names the acting figure
/// by guid, a monster's guid is on the live line, and a character's is learned from the abilities it has started under that guid.
/// </summary>
public sealed class ActingNowTests
{
    private static string PhaseEvent(string subType, string subTypePhase, string guid) =>
        """{"v":1,"kind":"event","t":1,"data":{"$type":"SEventPhase","SubType":"SUBTYPE","SubTypePhase":"STEP","Type":"Phase","Round":1,"CurrentPhaseActorGuid":"GUID"}}"""
            .Replace("SUBTYPE", subType, StringComparison.Ordinal)
            .Replace("STEP", subTypePhase, StringComparison.Ordinal)
            .Replace("GUID", guid, StringComparison.Ordinal);

    private static string TurnStart(string guid) => PhaseEvent("StartTurn", "PhaseStart", guid);

    private static string AbilityStart(string classId, string actorType, string guid) =>
        """{"v":1,"kind":"event","t":2,"data":{"$type":"SEventAbilityAttack","AbilitySubType":"AbilityStart","ActorClassID":"CLASS","ActorType":"ACTOR","Round":1,"CurrentPhaseActorGuid":"GUID"}}"""
            .Replace("CLASS", classId, StringComparison.Ordinal)
            .Replace("ACTOR", actorType, StringComparison.Ordinal)
            .Replace("GUID", guid, StringComparison.Ordinal);

    private static IReadOnlyList<JournalEvent> Events(params string[] lines) => JournalReader.Read(lines).Events;

    private static LiveBoard Board(params BoardFigure[] figures) => new(1, "ActionSelection", [.. figures]);

    private static readonly BoardFigure Ooze = BoardSketch.Monster("OozeID", 1);
    private static readonly BoardFigure Axe = BoardSketch.Player("AxeID", 0);
    private static readonly BoardFigure Bow = BoardSketch.Player("BowID", 3);
    private static readonly BoardFigure Cat = BoardSketch.Summon("CatID", 2);

    [Fact]
    public void A_turn_started_by_a_monster_on_the_board_is_that_monsters()
    {
        var acting = ActingNow.Of(Events(TurnStart(Ooze.Guid)), Board(Axe, Ooze));

        Assert.Equal(new ActingActor(ActorKind.Monster, "OozeID"), acting);
    }

    [Fact]
    public void A_turn_started_by_a_guid_a_character_has_acted_under_is_that_characters()
    {
        var events = Events(AbilityStart("AxeID", "Player", "guid-axe"), TurnStart("guid-bow"), AbilityStart("BowID", "Player", "guid-bow"), TurnStart("guid-axe"));

        Assert.Equal(new ActingActor(ActorKind.Character, "AxeID"), ActingNow.Of(events, Board(Axe, Ooze)));
    }

    [Fact]
    public void The_abilities_a_character_starts_after_the_turn_began_name_it_too()
    {
        var events = Events(TurnStart("guid-axe"), AbilityStart("AxeID", "Player", "guid-axe"));

        Assert.Equal(new ActingActor(ActorKind.Character, "AxeID"), ActingNow.Of(events, Board(Axe, Ooze)));
    }

    [Fact]
    public void A_summon_the_game_logs_as_a_player_is_a_summon_not_a_character()
    {
        var events = Events(AbilityStart("CatID", "Player", "guid-cat"), TurnStart("guid-cat"));

        Assert.Equal(new ActingActor(ActorKind.Summon, "CatID"), ActingNow.Of(events, Board(Axe, Cat, Ooze)));
    }

    [Fact]
    public void A_summon_logged_as_a_hero_summon_under_its_own_guid_is_a_summon()
    {
        var events = Events(AbilityStart("CatID", "HeroSummon", "guid-cat"), TurnStart("guid-cat"));

        Assert.Equal(new ActingActor(ActorKind.Summon, "CatID"), ActingNow.Of(events, Board(Axe, Cat, Ooze)));
    }

    // A summon's abilities run inside its owner's turn, and the game logs them with the owner's guid (actor type Player, the summon's class).
    [Fact]
    public void A_character_whose_summon_acted_under_its_guid_is_still_the_character()
    {
        var events = Events(AbilityStart("AxeID", "Player", "guid-axe"), AbilityStart("CatID", "Player", "guid-axe"), TurnStart("guid-axe"));

        Assert.Equal(new ActingActor(ActorKind.Character, "AxeID"), ActingNow.Of(events, Board(Axe, Cat, Ooze)));
    }

    [Fact]
    public void A_guid_that_is_neither_a_monster_on_the_board_nor_seen_acting_is_not_known()
    {
        var acting = ActingNow.Of(Events(TurnStart("guid-new")), Board(Axe, Ooze));

        Assert.Equal(ActingActor.Unknown, acting);
    }

    [Fact]
    public void The_latest_turn_start_is_the_one_that_counts()
    {
        var events = Events(TurnStart(Ooze.Guid), AbilityStart("AxeID", "Player", "guid-axe"), TurnStart("guid-axe"));

        Assert.Equal(new ActingActor(ActorKind.Character, "AxeID"), ActingNow.Of(events, Board(Axe, Ooze)));
    }

    [Fact]
    public void With_no_event_naming_an_actor_nobody_is_acting()
    {
        Assert.Equal(ActingActor.Unknown, ActingNow.Of(Events(), Board(Axe, Ooze)));
    }

    // The 2026-11-20 plugin never logged a StartTurn/PhaseStart: the game moves the actor guid to the next actor at the end of the
    // previous turn, and every event after that carries it, so the latest guid is the acting one.
    [Fact]
    public void A_log_without_turn_starts_names_the_actor_from_the_latest_event()
    {
        var events = Events(
            TurnStart(Ooze.Guid),
            AbilityStart("BowID", "Player", "guid-bow"),
            PhaseEvent("EndTurn", "PhaseEnd", "guid-bow"),
            PhaseEvent("StartTurn", "PhaseEnd", "guid-bow"));

        Assert.Equal(new ActingActor(ActorKind.Character, "BowID"), ActingNow.Of(events, Board(Axe, Bow, Ooze)));
    }

    [Fact]
    public void A_guid_the_latest_event_names_that_nothing_has_acted_under_is_not_known()
    {
        var events = Events(TurnStart(Ooze.Guid), PhaseEvent("EndTurn", "PhaseEnd", "guid-bow"), PhaseEvent("StartTurn", "PhaseEnd", "guid-bow"));

        Assert.Equal(ActingActor.Unknown, ActingNow.Of(events, Board(Axe, Bow, Ooze)));
    }

    [Fact]
    public void The_guid_the_game_moves_to_at_the_end_of_a_turn_is_the_next_actors()
    {
        var events = Events(TurnStart("guid-axe"), AbilityStart("AxeID", "Player", "guid-axe"), PhaseEvent("EndTurn", "PhaseEnd", Ooze.Guid));

        Assert.Equal(new ActingActor(ActorKind.Monster, "OozeID"), ActingNow.Of(events, Board(Axe, Ooze)));
    }

    [Fact]
    public void A_turn_start_with_no_guid_names_nobody()
    {
        var withoutGuid = """{"v":1,"kind":"event","t":1,"data":{"$type":"SEventPhase","SubType":"StartTurn","SubTypePhase":"PhaseStart","Type":"Phase","Round":1}}""";

        Assert.Equal(ActingActor.Unknown, ActingNow.Of(Events(withoutGuid), Board(Axe, Ooze)));
    }
}
