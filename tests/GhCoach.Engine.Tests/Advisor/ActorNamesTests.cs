using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// How the advice names a character, a summon or a monster (docs/phase-3-plan.md, P3-M6): the name the game gives it, and the id the journal
/// carries when the rules have none. The sentences the advisors write for the player use these names, as the tiles do.
/// </summary>
public sealed class ActorNamesTests
{
    internal static readonly RulesDatabase Rules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add("KnightID", new CharacterClass("KnightID", "$Knight$", 10, [], null)),
        AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: ImmutableDictionary<string, MonsterClass>.Empty.Add(
            "OozeID",
            new MonsterClass("OozeID", "$Ooze$", MonsterKind.Monster, 6, null, [], ImmutableSortedDictionary<int, MonsterStats>.Empty)),
        MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
        Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add("PupID", new HeroSummon("PupID", "$Pup$", [], 5, 2, 2, 0, YMapping.Empty)),
        Items: ImmutableDictionary<string, ItemCard>.Empty,
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty.With(
        [
            KeyValuePair.Create("Knight", "Knight Errant"),
            KeyValuePair.Create("Ooze", "Living Ooze"),
            KeyValuePair.Create("Pup", "Little Pup"),
        ]),
        Diagnostics: new ImportDiagnostics(0, []));

    [Fact]
    public void A_character_is_called_what_the_game_calls_its_class()
    {
        Assert.Equal("Knight Errant", ActorNames.OfCharacter(Rules, "KnightID"));
    }

    [Fact]
    public void A_monster_is_called_what_the_game_calls_its_class()
    {
        Assert.Equal("Living Ooze", ActorNames.OfMonster(Rules, "OozeID"));
    }

    [Fact]
    public void A_summon_is_called_what_the_game_calls_it()
    {
        Assert.Equal("Little Pup", ActorNames.OfSummon(Rules, "PupID"));
    }

    [Fact]
    public void A_class_the_rules_do_not_know_keeps_its_id()
    {
        Assert.Equal("GhostID", ActorNames.OfCharacter(Rules, "GhostID"));
        Assert.Equal("GhostID", ActorNames.OfMonster(Rules, "GhostID"));
        Assert.Equal("GhostID", ActorNames.OfSummon(Rules, "GhostID"));
    }

    [Fact]
    public void Without_rules_every_name_is_the_id()
    {
        Assert.Equal("KnightID", ActorNames.OfCharacter(null, "KnightID"));
        Assert.Equal("OozeID", ActorNames.OfMonster(null, "OozeID"));
        Assert.Equal("PupID", ActorNames.OfSummon(null, "PupID"));
    }

    [Theory]
    [InlineData(FigureRole.Player, "KnightID", "Knight Errant")]
    [InlineData(FigureRole.HeroSummon, "PupID", "Little Pup")]
    [InlineData(FigureRole.Monster, "OozeID", "Living Ooze")]
    public void A_figure_on_the_board_is_named_by_the_kind_of_figure_it_is(FigureRole role, string classId, string name)
    {
        var figure = new BoardFigure(role, classId, "", 0, 0, 1, [], false, []);

        Assert.Equal(name, ActorNames.OfFigure(Rules, figure));
    }

    [Fact]
    public void Each_kind_is_looked_up_in_its_own_table()
    {
        Assert.Equal("OozeID", ActorNames.OfCharacter(Rules, "OozeID"));
        Assert.Equal("KnightID", ActorNames.OfMonster(Rules, "KnightID"));
    }
}
