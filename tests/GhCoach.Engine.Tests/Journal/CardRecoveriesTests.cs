using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Cards that came back (docs/phase-4-play-plan.md §4o). The shapes are those of journal 11880: the Tinkerer's Volatile Concoction (card 43)
/// recovering two discarded cards for the Brute, the event naming the recipient and the amount and never the cards, the cards being the ones
/// that left the Brute's discard pile in the live lines around it. A recovered card's next play, by its recipient, is an assist for the provider.
/// </summary>
public sealed class CardRecoveriesTests
{
    private const int Concoction = 43;
    private const int BruteAttack = 8;
    private const int BruteHeal = 9;
    private const int BruteShield = 11;
    private const int BruteOther = 2;

    private static readonly CardOwnership Cards = new(
        new Dictionary<int, string> { [Concoction] = "TinkererID", [BruteAttack] = "BruteID", [BruteHeal] = "BruteID", [BruteShield] = "BruteID", [BruteOther] = "BruteID" }.ToImmutableDictionary(),
        new[] { "TinkererID", "BruteID", "AxeID" }.ToImmutableHashSet());

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    /// <summary>A live line of two players: the Brute's piles are the ones that matter.</summary>
    private static string Live(int round, int[] bruteDiscard, int[] bruteLost) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":{round},\"players\":[{{\"class\":\"TinkererID\",\"discard\":[],\"lost\":[]}},{{\"class\":\"BruteID\",\"discard\":[{string.Join(",", bruteDiscard)}],\"lost\":[{string.Join(",", bruteLost)}]}}],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}";

    private static string Recover(string provider, string recipient, int card, int strength, string cardType = "CharacterAbility", string kind = "RecoverDiscardedCards", int round = 2) =>
        Event("SEventAbilityTargeting", $"\"AbilityType\":\"{kind}\",\"AbilitySubType\":\"ApplyToActor\",\"CardID\":{card},\"CardType\":\"{cardType}\",\"ActorClassID\":\"{provider}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{recipient}\",\"ActedOnType\":\"Player\",\"Strength\":{strength},\"Round\":{round}");

    private static string Ability(string kind, string sub, int card, string actor, string target, int strength = 1, int round = 3) =>
        Event(
            kind == "Attack" ? "SEventAbilityAttack" : "SEventAbilityTargeting",
            $"\"AbilityType\":\"{kind}\",\"AbilitySubType\":\"{sub}\",\"CardID\":{card},\"CardType\":\"CharacterAbility\",\"ActorClassID\":\"{actor}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{target}\",\"Strength\":{strength},\"Round\":{round}");

    private static string Hit(string attacker, int card, int taken, int round = 3) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"b{taken}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"Player\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"EnemyAttack\",\"CardID\":{card},\"CardType\":\"CharacterAbility\",\"Health\":99,\"Round\":{round}");

    private static string Heal(string target, string healer, int amount, int round = 3) =>
        Event("SEventActorHealed", $"\"ActorClassID\":\"{target}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"Player\",\"HealAmount\":{amount},\"CardID\":2147483647,\"CardType\":\"None\",\"Round\":{round}");

    private static string Shielded(string victim, int shielded) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Boss\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"Shielded\":{shielded},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":3");

    private static string NewTurn() => Event("SEventPhase", "\"SubType\":\"Action\",\"SubTypePhase\":\"PhaseStart\",\"Round\":3");

    private static string TurnEnd() => Event("SEventPhase", "\"SubType\":\"Action\",\"SubTypePhase\":\"PhaseEnd\",\"Round\":3");

    private static (ScenarioReport Report, ScenarioSegment Segment) Replay(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        var segment = segmenter.Current!;
        return (ScenarioStats.From(segment.Events, cards: Cards, piles: segment.Piles), segment);
    }

    private static ActorStats Of(ScenarioReport report, string classId) =>
        report.Actors.TryGetValue(new ActorKey(classId, "Player"), out var stats) ? stats : ActorStats.None(new ActorKey(classId, "Player"));

    /// <summary>The Concoction brings two of the Brute's discarded cards (8 and 9) back, between two live lines of round 2.</summary>
    private static string[] Recovery(params string[] after) =>
        [Live(2, [8, 2, 10, 9], []), Recover("TinkererID", "BruteID", Concoction, 2), Live(2, [2, 10], []), .. after];

    [Fact]
    public void Finds_the_cards_that_left_the_recipients_discard_pile_around_the_event()
    {
        var (_, segment) = Replay(Recovery());
        var recovery = segment.Events.Single(CardRecoveries.IsRecovery);

        var found = CardRecoveries.Find(recovery, eventIndex: 0, segment.Piles, Cards);

        Assert.Equal(new RecoveredCards("TinkererID", "BruteID", 2, [8, 9]), found, RecoveredComparer.Instance);
    }

    [Fact]
    public void The_recipient_has_the_cards_and_the_provider_has_the_recovery_assist()
    {
        var (report, _) = Replay(Recovery());

        Assert.Equal((2, 0), (Of(report, "BruteID").CardsRecovered, Of(report, "BruteID").RecoverAssist));
        Assert.Equal((0, 2), (Of(report, "TinkererID").CardsRecovered, Of(report, "TinkererID").RecoverAssist));
    }

    [Fact]
    public void A_potion_on_yourself_is_cards_recovered_and_no_assist()
    {
        var (report, _) = Replay(
            Live(2, [8, 2], []),
            Recover("BruteID", "BruteID", 13, 1, cardType: "Item"),
            Live(2, [2], []));

        Assert.Equal((1, 0), (Of(report, "BruteID").CardsRecovered, Of(report, "BruteID").RecoverAssist));
        Assert.Equal(0, Of(report, "TinkererID").RecoverAssist);
    }

    [Fact]
    public void The_first_play_of_a_recovered_card_is_the_providers_damage_assist_and_the_attacker_keeps_the_damage()
    {
        var (report, _) = Replay(Recovery(NewTurn(), Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"), Hit("BruteID", BruteAttack, 5)));

        Assert.Equal(5, Of(report, "TinkererID").DamageAssist);
        Assert.Equal(5, Of(report, "BruteID").DamageDealt);
        Assert.Equal(0, Of(report, "BruteID").DamageAssist);
    }

    [Fact]
    public void An_attempt_the_player_undid_does_not_use_up_the_recovered_card()
    {
        // Journal 11880, lines 4583 to 4646: the Brute's attack started, its tile was deselected and the Action phase ended without the ability
        // ending (the card choice was undone); the turn began again and the attack was made. Only the second is the card's first play.
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityStart", BruteAttack, "BruteID", ""),
                Ability("Attack", "AbilityTileSelected", BruteAttack, "BruteID", ""),
                Ability("Attack", "AbilityTileDeselected", BruteAttack, "BruteID", ""),
                TurnEnd(),
                NewTurn(),
                Ability("Attack", "AbilityStart", BruteAttack, "BruteID", ""),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 5),
                Ability("Attack", "AbilityEnded", BruteAttack, "BruteID", "")));

        Assert.Equal(5, Of(report, "TinkererID").DamageAssist);
        Assert.Equal(5, Of(report, "BruteID").EffectiveDamage);
    }

    [Fact]
    public void Playing_a_different_card_in_an_undone_attempt_leaves_the_recovered_card_waiting()
    {
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityStart", BruteOther, "BruteID", ""),
                Ability("Attack", "AbilityEnded", BruteOther, "BruteID", ""),
                TurnEnd(),
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 5),
                Ability("Attack", "AbilityEnded", BruteAttack, "BruteID", "")));

        Assert.Equal(5, Of(report, "TinkererID").DamageAssist);
    }

    [Fact]
    public void A_hit_after_the_turn_ended_is_not_the_providers()
    {
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 5),
                TurnEnd(),
                Hit("BruteID", BruteAttack, 4)));

        Assert.Equal(5, Of(report, "TinkererID").DamageAssist);
    }

    [Fact]
    public void The_second_play_of_the_same_card_is_not_the_providers()
    {
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 5),
                Ability("Attack", "AbilityEnded", BruteAttack, "BruteID", ""),
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 4),
                Ability("Attack", "AbilityEnded", BruteAttack, "BruteID", "")));

        Assert.Equal(5, Of(report, "TinkererID").DamageAssist);
        Assert.Equal(9, Of(report, "BruteID").DamageDealt);
    }

    [Fact]
    public void The_window_closes_when_the_recipient_plays_another_card_so_a_later_hit_is_not_counted()
    {
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Ability("Attack", "AbilityPerform", BruteOther, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 5)));

        Assert.Equal(0, Of(report, "TinkererID").DamageAssist);
    }

    [Fact]
    public void A_recovered_card_played_in_a_later_turn_still_counts_the_first_time_it_is_played()
    {
        var (report, _) = Replay(
            Recovery(
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteOther, "BruteID", "Boss"),
                Hit("BruteID", BruteOther, 3),
                NewTurn(),
                Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
                Hit("BruteID", BruteAttack, 6)));

        Assert.Equal(6, Of(report, "TinkererID").DamageAssist);
    }

    [Fact]
    public void The_providers_heal_assist_follows_the_first_play_and_the_healer_keeps_the_heal()
    {
        var (report, _) = Replay(Recovery(NewTurn(), Ability("Heal", "ApplyToActor", BruteHeal, "BruteID", "BruteID", 4), Heal("BruteID", "BruteID", 4)));

        Assert.Equal(4, Of(report, "TinkererID").HealAssist);
        Assert.Equal(4, Of(report, "BruteID").HealingSelf);
    }

    [Fact]
    public void A_shield_given_with_a_recovered_card_is_shared_with_the_provider()
    {
        // Card 11 was the third card back; the Brute shields the Axe with it and the Axe's hit is absorbed.
        var (report, _) = Replay(
            Live(2, [8, 11, 10], []),
            Recover("TinkererID", "BruteID", Concoction, 2),
            Live(2, [10], []),
            NewTurn(),
            Ability("Shield", "ApplyToActor", BruteShield, "BruteID", "AxeID", 2),
            Shielded("AxeID", 2));

        Assert.Equal(2, Of(report, "TinkererID").ShieldAssist);
        Assert.Equal(2, Of(report, "BruteID").ShieldAssist); // the shield's giver has it as always: the provider shares it
    }

    [Fact]
    public void Cards_are_unknown_when_the_next_change_is_in_another_round_and_nothing_is_traced()
    {
        var (report, _) = Replay(
            Live(2, [8, 2, 10, 9], []),
            Recover("TinkererID", "BruteID", Concoction, 2),
            Live(3, [2, 10], []),
            NewTurn(),
            Ability("Attack", "AbilityPerform", BruteAttack, "BruteID", "Boss"),
            Hit("BruteID", BruteAttack, 5));

        Assert.Equal(2, Of(report, "BruteID").CardsRecovered); // the amount comes from the event
        Assert.Equal(2, Of(report, "TinkererID").RecoverAssist);
        Assert.Equal(0, Of(report, "TinkererID").DamageAssist); // no cards known, no next play to trace
    }

    [Fact]
    public void A_card_that_left_the_discard_pile_for_the_lost_pile_was_lost_not_recovered()
    {
        var (_, segment) = Replay(Live(2, [8, 2], []), Recover("TinkererID", "BruteID", Concoction, 1), Live(2, [2], [8]));

        var found = CardRecoveries.Find(segment.Events.Single(CardRecoveries.IsRecovery), 0, segment.Piles, Cards);

        Assert.False(found!.IdsKnown);
        Assert.Equal(1, found.Amount);
    }

    [Fact]
    public void A_lost_recovery_reads_the_lost_pile()
    {
        var (_, segment) = Replay(Live(2, [2], [8, 9]), Recover("BruteID", "BruteID", 63, 2, kind: "RecoverLostCards"), Live(2, [2], []));

        var found = CardRecoveries.Find(segment.Events.Single(CardRecoveries.IsRecovery), 0, segment.Piles, Cards);

        Assert.Equal(new RecoveredCards("BruteID", "BruteID", 2, [8, 9]), found, RecoveredComparer.Instance);
    }

    [Fact]
    public void More_cards_leaving_the_pile_than_the_event_asked_for_are_not_read_as_the_recovery()
    {
        var (_, segment) = Replay(Live(2, [8, 2, 10, 9], []), Recover("TinkererID", "BruteID", Concoction, 1), Live(2, [], []));

        var found = CardRecoveries.Find(segment.Events.Single(CardRecoveries.IsRecovery), 0, segment.Piles, Cards);

        Assert.False(found!.IdsKnown);
        Assert.Equal(1, found.Amount);
    }

    [Fact]
    public void A_replayed_round_forgets_its_pile_stamps()
    {
        var segment = new ScenarioSegmenter();
        foreach (var line in new[] { "{\"v\":1,\"kind\":\"phase\",\"phase\":\"SelectAbilityCardsOrLongRest\",\"round\":2}", Live(2, [8], []), Live(2, [], [])})
        {
            foreach (var entry in JournalReader.Read([line]).Events)
                segment.Add(entry);
        }

        Assert.Equal(2, segment.Current!.Piles.Count);
    }

    /// <summary>Compares two recoveries by what they say; the ids are an array, which a record's own equality would compare by reference.</summary>
    private sealed class RecoveredComparer : IEqualityComparer<RecoveredCards?>
    {
        public static readonly RecoveredComparer Instance = new();

        public bool Equals(RecoveredCards? x, RecoveredCards? y) =>
            x is not null && y is not null && (x.Provider, x.Recipient, x.Amount) == (y.Provider, y.Recipient, y.Amount)
            && x.IdsKnown == y.IdsKnown && (!x.IdsKnown || x.Ids.SequenceEqual(y.Ids));

        public int GetHashCode(RecoveredCards? obj) => obj?.Amount ?? 0;
    }
}
