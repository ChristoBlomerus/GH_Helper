using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The step before your first half that says what each of your summons does first (docs/phase-3-plan.md §3j, A8).</summary>
public sealed class PlayTextOpeningTests
{
    private const string Bear = "BeastTyrantBearID";

    private static readonly RulesDatabase Rules =
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add(Bear, new HeroSummon(Bear, "$Bear$", [8], null, 3, 2, 1, YMapping.Empty)),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty.With([KeyValuePair.Create("Bear", "Bear")]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static CommandedPlay Opening(params string[] steps) =>
        new(Bear, "(2,6)", new Play([], 0), new PlayValue([], [], [], 0, []), [.. steps]);

    [Fact]
    public void What_your_summon_does_first_is_said_as_one_step_with_its_name()
    {
        var line = PlayText.OpeningLine(Rules, Opening("moves to (4,6)", "attacks the Hound at (4,5), killing it 65% of the time"));

        Assert.Equal("Your Bear acts first: moves to (4,6) and attacks the Hound at (4,5), killing it 65% of the time.", line);
    }

    [Fact]
    public void What_it_does_after_its_attack_follows_with_then()
    {
        var line = PlayText.OpeningLine(Rules, Opening("moves to (4,6)", "attacks the Hound at (4,5)", "then shield Bear at (4,6)"));

        Assert.Equal("Your Bear acts first: moves to (4,6) and attacks the Hound at (4,5), then shield Bear at (4,6).", line);
    }
}
