using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Team;

/// <summary>
/// What the journal shows one character may have left another unable to do (docs/phase-4-play-plan.md §4p, part B): an ally's lethal hit before
/// another's attack half that made no attack, and an element used up that an ally's card, played later in the round, could have used.
/// </summary>
public sealed class TeamEvidenceTests
{
    private const int FireCard = 70;
    private const int AnyCard = 71;
    private const int PlainCard = 72;

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static string LiveJson(int round, string elements, string monsters = "") =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"ActionSelection\",\"round\":{round},\"players\":[],\"monsters\":[{monsters}],\"heroSummons\":[],\"elements\":{{{elements}}}}}";

    /// <summary>A monster on a live line.</summary>
    private static string Monster(string faction, int health) =>
        "{\"faction\":\"" + faction + "\",\"class\":\"OozeID\",\"health\":" + health + ",\"maxHealth\":4,\"summon\":false}";

    /// <summary>A lethal hit by a character on a monster, or a hit that left it standing.</summary>
    private static JournalEvent Hit(string killer, string monster, string guid, int health, int round = 2) =>
        Line("{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"" + monster + "\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"" + guid
            + "\",\"ActedOnByClassID\":\"" + killer + "\",\"ActedOnType\":\"Player\",\"DamageTaken\":3,\"Health\":" + health + ",\"Round\":" + round + "}}");

    private static RecordedHalf Half(
        string actor,
        int entriesBefore,
        string[] types,
        int round = 2,
        int card = PlainCard,
        int draws = 0,
        bool hit = false,
        string elements = "",
        string[]? used = null,
        string monsters = "")
    {
        var line = Line(LiveJson(round, elements, monsters));
        return new RecordedHalf(
            round,
            card,
            null,
            [.. types.Select(type => new RecordedAbility(actor, type, null))],
            LiveBoard.From(line),
            LiveBoard.From(line),
            null,
            false,
            hit ? [new RecordedVictim("g9", "Ooze", 4, actor)] : [],
            [],
            0)
        {
            BeforeLine = line,
            EntriesBefore = entriesBefore,
            AttackDraws = draws,
            ElementsUsed = [.. used ?? []],
        };
    }

    private static CardHalf Using(params string[] elements) =>
        CardHalf.Empty with { Consumes = [new ElementConsume("use", [.. elements], [], [], [])] };

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[]
            {
                new AbilityCard(FireCard, "AxeID", "$Fire$", "1", 30, CardPile.Discard, CardPile.Discard, Using("Fire"), CardHalf.Empty),
                new AbilityCard(AnyCard, "AxeID", "$Any$", "1", 40, CardPile.Discard, CardPile.Discard, CardHalf.Empty, Using("Any")),
                new AbilityCard(PlainCard, "AxeID", "$Plain$", "1", 50, CardPile.Discard, CardPile.Discard, CardHalf.Empty, CardHalf.Empty),
            }.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    // ---- no target left ----

    [Fact]
    public void An_attack_half_that_made_no_attack_after_an_allys_kill_in_the_round_is_a_line()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];
        var halves = new[] { Half("BowID", entriesBefore: 3, ["Attack"]) };

        var found = TeamEvidence.HeldBackIn(events, halves, null);

        Assert.Equal([new HeldBack(HeldBackKind.NoTargetLeft, 2, "AxeID", "BowID", "Ooze")], found);
    }

    [Fact]
    public void The_same_attack_tried_again_in_the_round_is_still_one_line()
    {
        // Journal 2026-11-20-journal-map, round 4: the Plagueherald started card 300 four times, about twenty entries apart, and made no attack.
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0), Hit("AxeID", "Ooze", "g2", health: 0)];
        var halves = new[]
        {
            Half("BowID", entriesBefore: 3, ["Attack"]),
            Half("BowID", entriesBefore: 5, ["Attack"]),
            Half("BowID", entriesBefore: 7, ["Attack"]),
        };

        var found = TeamEvidence.HeldBackIn(events, halves, null);

        Assert.Equal([new HeldBack(HeldBackKind.NoTargetLeft, 2, "AxeID", "BowID", "Ooze")], found);
    }

    [Fact]
    public void A_hostile_monster_still_alive_when_the_ally_began_means_it_was_not_left_without_a_target()
    {
        // Journal 2026-11-20-journal-map, round 4: the Plagueherald tried card 300 with eight monsters on the board (out of its reach, not out of targets).
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"], monsters: Monster("enemy", 3))], null));
        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"], monsters: Monster("enemy2", 1))], null));
    }

    [Fact]
    public void A_dead_or_friendly_monster_does_not_count_as_a_target()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];
        var onlyThoseLeft = $"{Monster("enemy", 0)},{Monster("ally", 5)},{Monster("neutral", 5)}";

        var found = TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"], monsters: onlyThoseLeft)], null);

        Assert.Single(found);
    }

    [Fact]
    public void Without_a_live_line_before_the_half_nothing_says_the_room_was_empty()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"]) with { BeforeLine = null }], null));
    }

    [Fact]
    public void An_attack_that_was_made_is_not_a_line()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"], draws: 1)], null));
        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Attack"], hit: true)], null));
    }

    [Fact]
    public void A_half_with_no_attack_on_its_card_is_not_a_line()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 3, ["Move", "Heal"])], null));
    }

    [Fact]
    public void An_ally_that_acted_before_the_kill_is_not_held_back_by_it()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", entriesBefore: 0, ["Attack"])], null));
    }

    [Fact]
    public void A_kill_in_another_round_or_by_the_same_character_is_not_a_line()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0, round: 1), Hit("BowID", "Ooze", "g2", health: 0)];

        Assert.Empty(TeamEvidence.HeldBackIn(events, [Half("BowID", 5, ["Attack"])], null));
    }

    [Fact]
    public void A_hit_that_did_not_kill_is_not_a_kill_and_a_monster_counts_once()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 2), Hit("AxeID", "Ooze", "g2", health: 0), Hit("KnightID", "Ooze", "g2", health: -1)];

        var found = TeamEvidence.HeldBackIn(events, [Half("BowID", 9, ["Attack"])], null);

        Assert.Equal("AxeID", Assert.Single(found).Actor); // the lethal hit of g2 was the Axe's; the second hit on a dead monster is not a kill
    }

    // ---- element taken ----

    [Fact]
    public void An_element_one_used_up_that_a_later_ally_could_have_used_is_a_line()
    {
        var halves = new[]
        {
            Half("AxeID", 1, ["Attack"], elements: "\"Fire\":\"Strong\"", used: ["Fire"]),
            Half("BowID", 5, ["Attack"], card: FireCard, elements: "\"Fire\":\"Inert\""),
        };

        var found = TeamEvidence.HeldBackIn([], halves, Rules());

        Assert.Equal([new HeldBack(HeldBackKind.ElementTaken, 2, "AxeID", "BowID", "Fire")], found);
    }

    [Fact]
    public void An_element_that_was_not_there_when_the_turn_began_is_one_it_infused_itself()
    {
        var halves = new[]
        {
            Half("AxeID", 1, ["Attack"], elements: "\"Fire\":\"Inert\"", used: ["Fire"]),
            Half("BowID", 5, ["Attack"], card: FireCard, elements: "\"Fire\":\"Inert\""),
        };

        Assert.Empty(TeamEvidence.HeldBackIn([], halves, Rules()));
    }

    [Fact]
    public void An_ally_who_acted_first_or_whose_card_has_no_use_for_it_or_who_used_it_is_not_a_line()
    {
        var used = Half("AxeID", 5, ["Attack"], elements: "\"Fire\":\"Strong\"", used: ["Fire"]);

        Assert.Empty(TeamEvidence.HeldBackIn([], [Half("BowID", 1, ["Attack"], card: FireCard, elements: "\"Fire\":\"Inert\""), used], Rules())); // acted before
        Assert.Empty(TeamEvidence.HeldBackIn([], [used, Half("BowID", 9, ["Attack"], card: PlainCard, elements: "\"Fire\":\"Inert\"")], Rules())); // no use for fire
        Assert.Empty(TeamEvidence.HeldBackIn([], [used, Half("BowID", 9, ["Attack"], card: FireCard, elements: "\"Fire\":\"Strong\"")], Rules())); // it was still there
        Assert.Empty(TeamEvidence.HeldBackIn([], [used, Half("BowID", 9, ["Attack"], card: FireCard, elements: "\"Fire\":\"Inert\"", used: ["Fire"])], Rules())); // it used it
    }

    [Fact]
    public void A_card_that_uses_any_element_is_held_back_only_when_nothing_was_left()
    {
        var taken = Half("AxeID", 1, ["Attack"], elements: "\"Fire\":\"Strong\",\"Ice\":\"Strong\"", used: ["Fire"]);
        var nothingLeft = Half("BowID", 5, ["Attack"], card: AnyCard, elements: "\"Fire\":\"Inert\",\"Ice\":\"Inert\"");
        var iceLeft = Half("BowID", 5, ["Attack"], card: AnyCard, elements: "\"Fire\":\"Inert\",\"Ice\":\"Strong\"");

        Assert.Single(TeamEvidence.HeldBackIn([], [taken, nothingLeft], Rules()));
        Assert.Empty(TeamEvidence.HeldBackIn([], [taken, iceLeft], Rules()));
    }

    [Fact]
    public void Without_the_rules_no_element_is_reported()
    {
        var halves = new[]
        {
            Half("AxeID", 1, ["Attack"], elements: "\"Fire\":\"Strong\"", used: ["Fire"]),
            Half("BowID", 5, ["Attack"], card: FireCard, elements: "\"Fire\":\"Inert\""),
        };

        Assert.Empty(TeamEvidence.HeldBackIn([], halves, rules: null));
    }

    [Fact]
    public void Lines_come_out_in_round_order()
    {
        JournalEvent[] events = [Hit("AxeID", "Ooze", "g1", health: 0, round: 3)];
        var halves = new[]
        {
            Half("AxeID", 1, ["Attack"], round: 1, elements: "\"Fire\":\"Strong\"", used: ["Fire"]),
            Half("BowID", 4, ["Attack"], round: 1, card: FireCard, elements: "\"Fire\":\"Inert\""),
            Half("BowID", 8, ["Attack"], round: 3),
        };

        var found = TeamEvidence.HeldBackIn(events, halves, Rules());

        Assert.Equal([1, 3], found.Select(line => line.Round));
    }
}
