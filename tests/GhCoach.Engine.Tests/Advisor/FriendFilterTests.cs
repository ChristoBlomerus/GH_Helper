using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Whom a heal, shield or retaliate may pick on your side (docs/phase-3-plan.md §3i, Step 1).</summary>
public sealed class FriendFilterTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string BearClass = "BeastTyrantBearID";

    private static readonly BoardFigure Me = Player("BeastTyrantID", 0);

    private static readonly BoardFigure[] Others =
    [
        Player("BruteID", 1),
        Player("TinkererID", 2, 0, "Poison"),
        Player("CragheartID", 3, 0, "Wound"),
        Summon(BearClass, 4),
        Summon("RatSwarmID", 5),
        Monster("EscortID", 6, 0, "ally"),
    ];

    private static CardEffect Heal(string rawYaml) => Effect("Heal", 2, rawYaml: rawYaml);

    /// <summary>The classes of the figures the filter passes: the player itself first, then the others.</summary>
    private static string[] Passing(FriendFilter filter) =>
        [.. Others.Select(figure => (Figure: figure, IsSelf: false)).Prepend((Figure: Me, IsSelf: true))
            .Where(candidate => filter.Passes(candidate.Figure, candidate.IsSelf))
            .Select(candidate => candidate.Figure.ClassId)];

    private static readonly string[] Everyone = ["BeastTyrantID", "BruteID", "TinkererID", "CragheartID", BearClass, "RatSwarmID", "EscortID"];

    [Fact]
    public void Allies_are_every_figure_on_your_side_but_yourself()
    {
        var filter = FriendFilter.Of(Heal("Filter: Ally"));

        Assert.Equal(Everyone[1..], Passing(filter));
    }

    [Fact]
    public void A_list_of_self_and_ally_passes_you_too()
    {
        var filter = FriendFilter.Of(Heal("Filter: [Self, Ally]"));

        Assert.Equal(Everyone, Passing(filter));
    }

    [Fact]
    public void An_actor_type_of_player_keeps_only_the_characters_among_your_allies()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    TargetType: Ally\n    ActorType: Player\n"));

        Assert.Equal(["BruteID", "TinkererID", "CragheartID"], Passing(filter));
    }

    [Fact]
    public void An_actor_type_of_summon_keeps_only_the_summons_among_your_allies()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    ActorType: Summon\n    TargetType: Ally\n"));

        Assert.Equal([BearClass, "RatSwarmID"], Passing(filter));
    }

    [Fact]
    public void An_actor_type_of_ally_is_an_allied_monster()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    ActorType: [Player, Ally]\n"));

        Assert.Equal(["BeastTyrantID", "BruteID", "TinkererID", "CragheartID", "EscortID"], Passing(filter));
    }

    private const string SelfOrAllySummons = "FilterContainer:\n    Filter1:\n        TargetType: Self\n    Filter2:\n        TargetType: Ally\n        ActorType: Summon\n";

    [Fact]
    public void A_filter_container_passes_whoever_any_of_its_filters_passes()
    {
        var filter = FriendFilter.Of(Heal(SelfOrAllySummons));

        Assert.Equal(["BeastTyrantID", BearClass, "RatSwarmID"], Passing(filter));
    }

    [Fact]
    public void A_filter_container_with_and_logic_passes_only_whom_every_filter_passes()
    {
        var filter = FriendFilter.Of(Heal(SelfOrAllySummons + "    AndLogic: True\n"));

        Assert.Empty(Passing(filter));
    }

    [Fact]
    public void An_ability_with_no_filter_is_for_yourself()
    {
        Assert.Equal(["BeastTyrantID"], Passing(FriendFilter.Of(Effect("Shield", 1))));
    }

    [Fact]
    public void A_condition_the_target_must_have_keeps_only_those_who_have_it()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    TargetType: Ally\n    TargetHasNegativeCondition: Poison\n"));

        Assert.Equal(["TinkererID"], Passing(filter));
    }

    [Fact]
    public void With_a_list_of_conditions_any_one_of_them_is_enough()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    TargetType: Ally\n    TargetHasNegativeConditions: [Poison, Wound]\n"));

        Assert.Equal(["TinkererID", "CragheartID"], Passing(filter));
    }

    [Fact]
    public void A_list_of_summon_classes_keeps_only_those_summons()
    {
        var filter = FriendFilter.Of(Heal($"Filter:\n    HeroSummonClasses: [{BearClass}]\n"));

        Assert.Equal([BearClass], Passing(filter));
    }

    [Fact]
    public void Enemy_alone_passes_no_one_on_your_side()
    {
        var filter = FriendFilter.Of(Heal("Filter: Enemy"));

        Assert.Empty(Passing(filter));
        Assert.Empty(filter.Unread);
    }

    [Fact]
    public void A_key_the_advisor_does_not_read_is_named()
    {
        var filter = FriendFilter.Of(Heal("Filter:\n    TargetType: [Self, Ally]\n    ActorType: Player\n    CasterAdjacentAllies: \"> 0\"\n"));

        Assert.Equal(["CasterAdjacentAllies"], filter.Unread);
    }

    [Theory]
    [InlineData("Filter:\n    ActorType: Boss\n", "ActorType: Boss")]
    [InlineData("Filter:\n    TargetType: Friendly\n", "TargetType: Friendly")]
    [InlineData("Filter: Companion", "TargetType: Companion")]
    public void A_word_the_advisor_does_not_read_is_named(string yaml, string unread)
    {
        Assert.Equal([unread], FriendFilter.Of(Heal(yaml)).Unread);
    }

    [Fact]
    public void A_companion_is_an_ally_so_naming_it_beside_ally_changes_nothing()
    {
        var filter = FriendFilter.Of(Heal("Filter: [Ally, Companion]"));

        Assert.Empty(filter.Unread);
        Assert.Equal(Everyone[1..], Passing(filter));
    }

    [Fact]
    public void An_auras_filter_is_read_like_any_other()
    {
        var patchFur = Effect("Shield", 1, rawYaml: "Filter: Self\nActiveBonus:\n    Duration: Round\n    IsAura: True\n    AuraTargeting: All\n    AuraFilter:\n        ActorType: Summon\n        TargetType: Ally\n");

        var filter = FriendFilter.OfAura(patchFur);

        Assert.NotNull(filter);
        Assert.Equal([BearClass, "RatSwarmID"], Passing(filter));
    }

    [Fact]
    public void An_effect_that_is_not_an_aura_has_no_aura_filter()
    {
        Assert.Null(FriendFilter.OfAura(Effect("Shield", 1)));
        Assert.Null(FriendFilter.OfAura(Effect("Shield", 1, rawYaml: "ActiveBonus:\n    Duration: Round\n    IsAura: False\n    AuraFilter: Ally\n")));
    }

    [Fact]
    public void Every_heal_shield_and_retaliate_on_the_ability_cards_is_read_and_the_ones_that_are_not_are_pinned()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var abilities = fixture.Database.AbilityCards.Values
            .SelectMany(card => new[] { card.Top, card.Bottom }
                .SelectMany(half => CardEffects.Leaves(CardEffects.Of(half, card.Id)))
                .Where(effect => effect.Type is "Heal" or "Shield" or "Retaliate")
                .Select(effect => (card.Id, Effect: effect)))
            .ToList();

        var unread = abilities
            .SelectMany(ability => FriendFilter.Of(ability.Effect).Unread
                .Concat(FriendFilter.OfAura(ability.Effect)?.Unread ?? [])
                .Select(key => $"{ability.Id}: {key}"))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        output.WriteLine($"{abilities.Count} heals, shields and retaliates read, auras included.");
        foreach (var line in unread)
            output.WriteLine(line);
        Assert.True(abilities.Count > 100, $"Only {abilities.Count} heals, shields and retaliates were found.");
        Assert.True(abilities.Any(ability => FriendFilter.OfAura(ability.Effect) is not null), "No aura was found.");
        // None has a key the advisor does not read. (429 asks for an adjacent ally, but on its recover, which is not one of these.)
        Assert.Empty(unread);
    }
}
