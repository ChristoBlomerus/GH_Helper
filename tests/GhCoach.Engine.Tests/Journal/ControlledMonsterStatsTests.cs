using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// A monster a character controls for an action (docs/phase-4-play-plan.md §4n). In the journal of 2026-12-18 (the Mindthief's Submissive
/// Affliction, card 146) the damage it did is an <c>SEventActorDamaged</c> with the controller's card, the monster's class as the attacker
/// typed <c>Enemy</c>, and another enemy as the victim. Its hits are the controller's group's, under a row of their own kind.
/// </summary>
public sealed class ControlledMonsterStatsTests
{
    private const int MindCard = 146;
    private const int OtherCard = 12;
    private static readonly ActorKey Bones = new("LivingBonesID", "Controlled");

    private static readonly CardOwnership Cards = new(
        new Dictionary<int, string> { [MindCard] = "MindthiefID", [OtherCard] = "BruteID" }.ToImmutableDictionary(),
        new[] { "MindthiefID", "BruteID" }.ToImmutableHashSet());

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    private static string Hit(string attacker, string attackerType, int card, string cardType, int taken, int? health = null, string victim = "CultistID", string guid = "c1", int round = 1) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"{guid}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"EnemyAttack\",\"CardID\":{card},\"CardType\":\"{cardType}\",\"Round\":{round}"
            + (health is { } left ? $",\"Health\":{left}" : ""));

    private static ScenarioReport Replay(CardOwnership? cards, IImmutableSet<string>? party, params string[] lines) =>
        ScenarioStats.From(JournalReader.Read(lines).Events, cards: cards, partyClasses: party);

    private static readonly IImmutableSet<string> Party = new[] { "MindthiefID", "BruteID" }.ToImmutableHashSet();

    [Fact]
    public void A_monster_hit_with_a_characters_card_is_credited_to_a_controlled_row_of_that_character()
    {
        var report = Replay(Cards, Party, Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 4));

        Assert.Equal(4, report.Actors[Bones].DamageDealt);
        Assert.Equal("MindthiefID", report.Controllers[Bones]);
        Assert.Equal(4, report.TotalDamageDealt); // it is the party's damage
        Assert.Equal(4, report.DamageDealtByRound[1]);
    }

    [Fact]
    public void Its_kills_overkill_and_conversion_count_for_the_controlled_row()
    {
        var report = Replay(Cards, Party, Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 5, health: -2), Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 3, victim: "CultistID", guid: "c2", round: 1));

        var stats = report.Actors[Bones];
        Assert.Equal((8, 2, 1), (stats.DamageDealt, stats.Overkill, stats.Kills));
        Assert.Equal(1.0, stats.Conversion!.Value, 3); // the first hit killed its monster the same round, and so did nothing else: the second is not settled yet
    }

    [Fact]
    public void Two_controllers_get_their_own_rows_when_the_same_class_is_controlled_by_each()
    {
        var report = Replay(
            Cards,
            Party,
            Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 4),
            Hit("LivingBonesID", "Enemy", OtherCard, "CharacterAbility", 2, guid: "c2"));

        // One controlled row per class: the controller named is the first one, since a row has one.
        Assert.Equal(6, report.Actors[Bones].DamageDealt);
        Assert.Equal("MindthiefID", report.Controllers[Bones]);
    }

    [Fact]
    public void A_monster_hit_with_a_monster_card_is_nobodys()
    {
        var report = Replay(Cards, Party, Hit("LivingBonesID", "Enemy", 519, "MonsterAbility", 4));

        Assert.False(report.Actors.ContainsKey(Bones));
        Assert.Empty(report.Controllers);
        Assert.Equal(0, report.TotalDamageDealt);
    }

    [Fact]
    public void A_card_nobody_in_the_party_owns_is_nobodys()
    {
        var report = Replay(Cards, new[] { "BruteID" }.ToImmutableHashSet(), Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 4));

        Assert.Empty(report.Controllers);
        Assert.Equal(0, report.TotalDamageDealt);
    }

    [Fact]
    public void Without_the_rules_data_nobody_is_known_to_control_anything()
    {
        var report = Replay(null, Party, Hit("LivingBonesID", "Enemy", MindCard, "CharacterAbility", 4));

        Assert.Empty(report.Controllers);
    }

    [Fact]
    public void A_character_hitting_with_its_own_card_is_unchanged()
    {
        var report = Replay(Cards, Party, Hit("MindthiefID", "Player", MindCard, "CharacterAbility", 4));

        Assert.Equal(4, report.Actors[new ActorKey("MindthiefID", "Player")].DamageDealt);
        Assert.Empty(report.Controllers);
    }
}
