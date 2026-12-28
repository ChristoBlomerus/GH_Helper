using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Assists: when a character's card does something that lands in another character's column (an ally plays your Medical Pack on
/// themselves, your shield protects an ally, an ally attacks with a card you own), the card's owner is credited with an assist
/// while the acting character keeps the number as before. The owner comes from the rules data, so it works for every card.
/// The event shapes are the ones seen in the recorded journals: in an ability event the actor performs and "acted on by" is the
/// target; in a heal or damage event the actor is the target and "acted on by" is who did it.
/// </summary>
public sealed class AssistStatsTests
{
    private const int DocPack = 417;
    private const int DocShieldCard = 437;
    private const int AxeCard = 10;
    private const int BardSong = 360;
    private const int DocShieldAura = 209;
    private const int BardShieldAura = 353;

    private static readonly CardOwnership Cards = new(
        new Dictionary<int, string> { [DocPack] = "Doc", [DocShieldCard] = "Doc", [AxeCard] = "Axe", [BardSong] = "Bard" }.ToImmutableDictionary(),
        new[] { "Axe", "Doc", "Bard" }.ToImmutableHashSet());

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    /// <summary>The game logs a card's ability as targeting or attack events; the target is in ActedOnBy once it is being applied.</summary>
    private static string Ability(string kind, string sub, int card, string actor, string target, int strength = 1, string cardType = "CharacterAbility", string actorType = "Player") =>
        Event(
            kind == "Attack" ? "SEventAbilityAttack" : "SEventAbilityTargeting",
            $"\"AbilityType\":\"{kind}\",\"AbilitySubType\":\"{sub}\",\"CardID\":{card},\"CardType\":\"{cardType}\",\"ActorClassID\":\"{actor}\",\"ActorType\":\"{actorType}\",\"ActedOnByClassID\":\"{target}\",\"Strength\":{strength},\"Round\":1");

    private static string Heal(string target, string healer, int amount) =>
        Event("SEventActorHealed", $"\"ActorClassID\":\"{target}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"Player\",\"HealAmount\":{amount},\"CardID\":2147483647,\"CardType\":\"None\",\"Round\":1");

    private static string Hit(string attacker, int taken, int card = 2147483647, string cardType = "None", int health = 5, string attackerType = "Player", int round = 1) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"b{round}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"EnemyAttack\",\"CardID\":{card},\"CardType\":\"{cardType}\",\"Health\":{health},\"Round\":{round}");

    /// <summary>The Doc's and the Bard's cards that leave a shield aura for the round (a Flamethrower's bottom, a Warding Dagger).</summary>
    private static readonly CardOwnership WithAuras = new(
        new Dictionary<int, string> { [DocShieldAura] = "Doc", [BardShieldAura] = "Bard", [AxeCard] = "Axe", [DocShieldCard] = "Doc" }.ToImmutableDictionary(),
        new[] { "Axe", "Doc", "Bard" }.ToImmutableHashSet())
    {
        ShieldAuraCards = [DocShieldAura, BardShieldAura],
    };

    /// <summary>A hit the shield took part of, with the part that was an item's (the game's Shielded includes it).</summary>
    private static string ShieldedWithItem(string victim, int shielded, int item) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Boss\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"Shielded\":{shielded},\"ItemShielded\":{item},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1");

    private static string Shielded(string victim, int shielded) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Boss\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"Shielded\":{shielded},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1");

    private static string NewRound() => Event("SEventRound", "\"Round\":2");

    private static ScenarioReport Replay(CardOwnership? cards, params string[] lines) => ScenarioStats.From(JournalReader.Read(lines).Events, cards: cards);

    private static ActorStats Of(ScenarioReport report, string classId, string type = "Player") =>
        report.Actors.TryGetValue(new ActorKey(classId, type), out var stats) ? stats : ActorStats.None(new ActorKey(classId, type));

    // ---- healing ----

    [Fact]
    public void An_ally_healing_with_your_card_is_your_assist_and_still_their_own_heal()
    {
        // Axe plays Doc's Medical Pack on himself.
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Axe", "Axe", 4));

        Assert.Equal(4, Of(report, "Doc").HealAssist);
        Assert.Equal(4, Of(report, "Axe").HealingSelf); // the acting character keeps it
        Assert.Equal(0, Of(report, "Doc").HealingGiven + Of(report, "Doc").HealingSelf); // it is not Doc's own heal
        Assert.Equal(0, Of(report, "Axe").HealAssist);
    }

    [Fact]
    public void Healing_with_your_own_card_is_no_assist_even_on_an_ally()
    {
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocShieldCard, "Doc", "Axe", 3), Heal("Axe", "Doc", 3));

        Assert.Equal(0, Of(report, "Doc").HealAssist);
        Assert.Equal(3, Of(report, "Doc").HealingGiven);
    }

    // A persistent song is logged once, when it is played (an ability event with the card). After that, each ally's start-of-turn heal is
    // logged as a heal ability with no card (ID 2147483647, type None) and a heal event on the ally themselves: nothing names the song.
    private const int NoCard = 2147483647;

    private static string PlaySong(int card, string singer) => Ability("PlaySong", "AbilityStart", card, singer, singer);

    private static string SongHeal(string ally, string actorType = "Player") => Ability("Heal", "ApplyToActor", NoCard, ally, ally, 1, cardType: "None", actorType: actorType);

    private static string SongRound(int round) => Event("SEventRound", $"\"Round\":{round}");

    [Fact]
    public void A_song_that_heals_an_ally_at_the_start_of_their_turn_assists_the_singer()
    {
        // The Bard plays the song in round 1; in round 2 it heals Axe at the start of his turn.
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(1, Of(report, "Bard").HealAssist);
        Assert.Equal(1, Of(report, "Axe").HealingSelf); // the ally keeps the heal too
        Assert.Equal(0, Of(report, "Axe").HealAssist);
    }

    [Fact]
    public void The_song_keeps_assisting_every_round_and_every_ally()
    {
        var report = Replay(
            Cards,
            PlaySong(BardSong, "Bard"),
            NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1), SongHeal("Doc"), Heal("Doc", "Doc", 1),
            NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(3, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void A_song_heal_that_restored_nothing_is_no_assist()
    {
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 0));

        Assert.Equal(0, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void The_singers_own_song_heal_is_not_an_assist_to_themselves()
    {
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Bard"), Heal("Bard", "Bard", 1));

        Assert.Equal(0, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void A_hero_summon_healed_by_the_song_counts_too()
    {
        var healed = Event("SEventActorHealed", "\"ActorClassID\":\"Bear\",\"ActorType\":\"HeroSummon\",\"ActedOnByClassID\":\"Bear\",\"ActedOnType\":\"HeroSummon\",\"HealAmount\":1,\"CardID\":2147483647,\"CardType\":\"None\",\"Round\":2");

        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Bear", "HeroSummon"), healed);

        Assert.Equal(1, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void A_heal_with_no_card_is_no_assist_when_no_song_was_played()
    {
        var report = Replay(Cards, SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void A_newer_song_replaces_the_older_one()
    {
        // Doc plays a song after the Bard's: from then on it is Doc's song that heals.
        var report = Replay(
            Cards,
            PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1),
            PlaySong(DocShieldCard, "Doc"), NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal((1, 1), (Of(report, "Bard").HealAssist, Of(report, "Doc").HealAssist));
    }

    [Fact]
    public void A_new_scenario_ends_the_song()
    {
        // Round 1 starting again means a new scenario.
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), SongRound(1), SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void Adds_up_every_heal_a_card_causes()
    {
        var report = Replay(
            Cards,
            Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Axe", "Axe", 4),
            Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Axe", "Axe", 0),
            Ability("Heal", "ApplyToActor", DocPack, "Bard", "Bard", 4), Heal("Bard", "Bard", 2));

        Assert.Equal(6, Of(report, "Doc").HealAssist);
    }

    [Fact]
    public void A_heal_with_no_card_in_front_of_it_is_no_assist()
    {
        // A rest, an item or a perk heals without a character card: nothing earlier in the journal may be reused for it.
        var report = Replay(
            Cards,
            Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Axe", "Axe", 4),
            Ability("Heal", "ApplyToActor", 99, "Axe", "Axe", 2, cardType: "Item"), Heal("Axe", "Axe", 2),
            Heal("Axe", "Axe", 5));

        Assert.Equal(4, Of(report, "Doc").HealAssist);
    }

    [Fact]
    public void A_heal_by_someone_other_than_the_card_performer_is_not_matched_to_it()
    {
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Bard", "Bard", 3));

        Assert.Equal(0, Of(report, "Doc").HealAssist);
    }

    // A modifier card that heals (a rolling Heal 1 from a perk) is logged as a heal ability whose card is the attack modifier. A summon draws
    // from its owner's modifier deck, so the heal is the summon's own healing and the owner's assist. The export names a companion's owner.
    private const int ModifierCard = 653622258;

    private static readonly CardOwnership CardsWithCompanion = Cards with { Companions = new Dictionary<string, string> { ["Pup"] = "Axe" }.ToImmutableDictionary() };

    private static string ModifierHeal(string performer, string actorType = "Player") =>
        Ability("Heal", "ApplyToActor", ModifierCard, performer, performer, 1, cardType: "AttackModifier", actorType: actorType);

    private static string SelfHeal(string who, string type, int amount) =>
        Event("SEventActorHealed", $"\"ActorClassID\":\"{who}\",\"ActorType\":\"{type}\",\"ActedOnByClassID\":\"{who}\",\"ActedOnType\":\"{type}\",\"HealAmount\":{amount},\"CardID\":2147483647,\"CardType\":\"None\",\"Round\":1");

    [Fact]
    public void A_summons_modifier_heal_is_its_own_healing_and_its_owners_assist()
    {
        var report = Replay(CardsWithCompanion, ModifierHeal("Pup", "HeroSummon"), SelfHeal("Pup", "HeroSummon", 1));

        Assert.Equal(1, Of(report, "Axe").HealAssist);
        Assert.Equal(1, Of(report, "Pup", "HeroSummon").HealingSelf); // it counts towards the healer's healing
        Assert.Equal(0, Of(report, "Axe").HealingSelf + Of(report, "Axe").HealingGiven); // and is not the owner's own heal
    }

    [Fact]
    public void A_characters_own_modifier_heal_counts_as_their_healing_with_no_assist()
    {
        var report = Replay(CardsWithCompanion, ModifierHeal("Axe"), SelfHeal("Axe", "Player", 1));

        Assert.Equal(1, Of(report, "Axe").HealingSelf);
        Assert.Equal(0, Of(report, "Axe").HealAssist);
    }

    [Fact]
    public void A_modifier_heal_by_a_summon_with_no_known_owner_is_healing_but_no_assist()
    {
        var report = Replay(CardsWithCompanion, ModifierHeal("Wisp", "HeroSummon"), SelfHeal("Wisp", "HeroSummon", 1));

        Assert.Equal(1, Of(report, "Wisp", "HeroSummon").HealingSelf);
        Assert.Equal(0, Of(report, "Axe").HealAssist + Of(report, "Doc").HealAssist + Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void A_modifier_heal_that_restored_nothing_is_no_assist()
    {
        var report = Replay(CardsWithCompanion, ModifierHeal("Pup", "HeroSummon"), SelfHeal("Pup", "HeroSummon", 0));

        Assert.Equal(0, Of(report, "Axe").HealAssist);
    }

    // Persistent cards other than songs. The live lines say which cards are on the board; the rules say which of them can heal. A heal with no
    // card, while exactly one other character has such a card on the board, is that character's. Anything less certain is left uncredited.
    private const int DocAura = 440;
    private const int AxeAura = 441;

    private static readonly CardOwnership CardsWithAuras = CardsWithCompanion with
    {
        Owners = CardsWithCompanion.Owners.Add(DocAura, "Doc").Add(AxeAura, "Axe"),
        HealingBonusCards = [BardSong, DocAura, AxeAura],
    };

    private static ActiveCardsStamp OnBoard(int fromEvent, params int[] cards) => new(fromEvent, [.. cards]);

    private static ScenarioReport ReplayWithBoard(ActiveCardsStamp[] board, params string[] lines) =>
        ScenarioStats.From(JournalReader.Read(lines).Events, cards: CardsWithAuras, activeCards: board);

    [Fact]
    public void Another_characters_active_healing_card_assists_them_whatever_kind_of_card_it_is()
    {
        var report = ReplayWithBoard([OnBoard(0, DocAura)], SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(1, Of(report, "Doc").HealAssist);
        Assert.Equal(1, Of(report, "Axe").HealingSelf);
    }

    [Fact]
    public void Only_heals_while_the_card_is_on_the_board_are_credited()
    {
        // Two events per heal: before the card is played, while it is out, after it is gone.
        var report = ReplayWithBoard(
            [OnBoard(0), OnBoard(2, DocAura), OnBoard(4)],
            SongHeal("Axe"), Heal("Axe", "Axe", 1),
            SongHeal("Axe"), Heal("Axe", "Axe", 1),
            SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(1, Of(report, "Doc").HealAssist);
    }

    [Fact]
    public void The_board_replaces_the_memory_of_a_song_that_was_played()
    {
        // The song was played, but the live lines show it is no longer out.
        var report = ReplayWithBoard([OnBoard(0)], PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Bard").HealAssist);
    }

    [Fact]
    public void Two_other_characters_with_healing_cards_out_cannot_be_told_apart_so_neither_is_credited()
    {
        var report = ReplayWithBoard([OnBoard(0, BardSong, DocAura)], SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Bard").HealAssist + Of(report, "Doc").HealAssist);
    }

    [Fact]
    public void A_heal_is_not_credited_when_the_healed_character_has_a_healing_card_of_their_own_out()
    {
        // It could be their own bonus firing; nothing in the log says which.
        var report = ReplayWithBoard([OnBoard(0, DocAura, AxeAura)], SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Doc").HealAssist);
    }

    [Fact]
    public void A_summon_is_treated_like_its_owner_when_looking_for_a_card_of_their_own()
    {
        var withOwnCard = ReplayWithBoard([OnBoard(0, DocAura, AxeAura)], SongHeal("Pup", "HeroSummon"), SelfHeal("Pup", "HeroSummon", 1));
        var withoutOwnCard = ReplayWithBoard([OnBoard(0, DocAura)], SongHeal("Pup", "HeroSummon"), SelfHeal("Pup", "HeroSummon", 1));

        Assert.Equal(0, Of(withOwnCard, "Doc").HealAssist);
        Assert.Equal(1, Of(withoutOwnCard, "Doc").HealAssist);
    }

    [Fact]
    public void A_healing_card_that_belongs_to_the_healed_character_is_never_their_own_assist()
    {
        var report = ReplayWithBoard([OnBoard(0, AxeAura)], SongHeal("Axe"), Heal("Axe", "Axe", 1));

        Assert.Equal(0, Of(report, "Axe").HealAssist);
    }

    // ---- cleanses ----

    // A cure is a heal event that says what it took off. Curing Poison restores no health; curing only a Wound restores it as usual.
    private static string Cure(string target, string healer, int amount = 0, bool poison = true, bool wound = false) =>
        Event("SEventActorHealed", $"\"ActorClassID\":\"{target}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"Player\",\"HealAmount\":{amount},\"PoisonRemoved\":{(poison ? "true" : "false")},\"WoundRemoved\":{(wound ? "true" : "false")},\"CardID\":2147483647,\"CardType\":\"None\",\"Round\":1");

    [Fact]
    public void A_song_that_cures_an_ally_assists_the_singer_and_the_ally_keeps_the_cleanse()
    {
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Cure("Axe", "Axe"));

        Assert.Equal(1, Of(report, "Bard").CleanseAssist);
        Assert.Equal(1, Of(report, "Axe").Cleanses);
        Assert.Equal((0, 0), (Of(report, "Bard").Cleanses, Of(report, "Bard").HealAssist)); // nothing restored, and not the singer's own cleanse
        Assert.Equal(0, Of(report, "Axe").CleanseAssist);
    }

    [Fact]
    public void A_cure_that_also_restores_health_is_a_heal_assist_and_a_cleanse_assist()
    {
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Cure("Axe", "Axe", 4, poison: false, wound: true));

        Assert.Equal((4, 1), (Of(report, "Doc").HealAssist, Of(report, "Doc").CleanseAssist));
        Assert.Equal((4, 1), (Of(report, "Axe").HealingSelf, Of(report, "Axe").Cleanses));
    }

    [Fact]
    public void A_cure_of_both_poison_and_a_wound_is_one_cleanse_assist()
    {
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Cure("Axe", "Axe", wound: true));

        Assert.Equal(1, Of(report, "Doc").CleanseAssist);
    }

    [Fact]
    public void Curing_with_your_own_card_is_your_cleanse_and_no_assist()
    {
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocShieldCard, "Doc", "Axe", 3), Cure("Axe", "Doc"));

        Assert.Equal((1, 0), (Of(report, "Doc").Cleanses, Of(report, "Doc").CleanseAssist));
    }

    [Fact]
    public void A_card_explains_one_cure_and_a_cure_with_no_card_is_no_assist()
    {
        // The pack's cure is the assist; the one after it (a rest) has no card in front of it.
        var report = Replay(Cards, Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Cure("Axe", "Axe"), Cure("Axe", "Axe"));

        Assert.Equal(1, Of(report, "Doc").CleanseAssist);
        Assert.Equal(2, Of(report, "Axe").Cleanses);
    }

    [Fact]
    public void A_heal_that_restored_and_removed_nothing_is_no_cleanse_assist()
    {
        var report = Replay(Cards, PlaySong(BardSong, "Bard"), NewRound(), SongHeal("Axe"), Cure("Axe", "Axe", poison: false));

        Assert.Equal(0, Of(report, "Bard").CleanseAssist);
    }

    // ---- damage ----

    [Fact]
    public void Damage_dealt_with_your_card_by_an_ally_is_your_assist_for_the_effective_part()
    {
        var report = Replay(Cards, Hit("Axe", 7, BardSong, "CharacterAbility", health: -2));

        Assert.Equal(5, Of(report, "Bard").DamageAssist); // 7 dealt, 2 of it overkill
        Assert.Equal(7, Of(report, "Axe").DamageDealt); // the attacker keeps his damage as before
        Assert.Equal(0, Of(report, "Axe").DamageAssist);
    }

    [Fact]
    public void Damage_with_your_own_card_a_summon_or_no_card_is_no_assist()
    {
        var report = Replay(
            Cards,
            Hit("Axe", 4, AxeCard, "CharacterAbility"),
            Hit("Pup", 3, BardSong, "CharacterAbility", attackerType: "HeroSummon"), // a summon isn't a character
            Hit("Axe", 2),
            Hit("Axe", 2, DocPack, "Item")); // an item whose ID happens to match a card

        Assert.Equal(0, Of(report, "Bard").DamageAssist + Of(report, "Doc").DamageAssist + Of(report, "Axe").DamageAssist);
    }

    // ---- shield ----

    [Fact]
    public void Damage_a_shield_you_gave_an_ally_absorbed_is_your_assist()
    {
        var report = Replay(Cards, Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2), Shielded("Axe", 2));

        Assert.Equal(2, Of(report, "Doc").ShieldAssist);
        Assert.Equal(2, Of(report, "Axe").DamageShielded); // the shielded character keeps it
    }

    [Fact]
    public void A_shield_applies_to_every_hit_of_the_round_but_not_the_next_round()
    {
        var report = Replay(
            Cards,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            Shielded("Axe", 2), Shielded("Axe", 2),
            NewRound(),
            Shielded("Axe", 2));

        Assert.Equal(4, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void Shares_the_absorbed_damage_between_the_shields_that_were_up()
    {
        // Axe has his own Shield 1 and Doc's Shield 1; a hit is reduced by 2, so half of it is Doc's.
        var report = Replay(
            Cards,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 1),
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 1),
            Shielded("Axe", 2));

        Assert.Equal(1, Of(report, "Doc").ShieldAssist);
    }

    // ---- shield auras (docs/phase-4-play-plan.md §4m M3): the game logs the owner's own shield only, and the aura reaches the allies next to it ----

    [Fact]
    public void An_aura_shields_an_ally_the_game_logged_no_shield_event_for_and_the_owner_is_credited()
    {
        var report = Replay(WithAuras, Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1), Shielded("Axe", 1));

        Assert.Equal(1, Of(report, "Doc").ShieldAssist);
        Assert.Equal(1, Of(report, "Axe").DamageShielded); // the shielded character keeps it
    }

    [Fact]
    public void An_aura_is_credited_for_what_is_left_after_the_allys_own_shield()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 1),
            Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1),
            Shielded("Axe", 2));

        Assert.Equal(1, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void A_shield_the_allys_own_shield_explains_is_not_an_auras()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 1),
            Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1),
            Shielded("Axe", 1));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void An_items_shield_is_not_an_auras()
    {
        var report = Replay(WithAuras, Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1), ShieldedWithItem("Axe", 2, item: 2));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void An_aura_lasts_the_round()
    {
        var report = Replay(WithAuras, Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1), NewRound(), Shielded("Axe", 1));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void Two_auras_share_what_is_left_by_strength_and_neither_is_credited_more_than_its_own()
    {
        var auras = new[] { Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1), Ability("Shield", "ApplyToActor", BardShieldAura, "Bard", "Bard", 2) };

        var whole = Replay(WithAuras, [.. auras, Shielded("Axe", 3)]);
        var more = Replay(WithAuras, [.. auras, Shielded("Axe", 5)]);
        var less = Replay(WithAuras, [.. auras, Shielded("Axe", 2)]);

        Assert.Equal((1, 2), (Of(whole, "Doc").ShieldAssist, Of(whole, "Bard").ShieldAssist));
        Assert.Equal((1, 2), (Of(more, "Doc").ShieldAssist, Of(more, "Bard").ShieldAssist)); // the other 2 are nobody's
        Assert.Equal((1, 1), (Of(less, "Doc").ShieldAssist, Of(less, "Bard").ShieldAssist)); // 2 in all: 2/3 and 4/3, rounded
    }

    [Fact]
    public void The_owner_of_an_aura_is_no_assist_to_itself()
    {
        var report = Replay(WithAuras, Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1), Shielded("Doc", 1));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void A_shield_card_that_leaves_no_aura_blames_nobody_for_a_shield_it_cannot_explain()
    {
        var report = Replay(WithAuras, Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Doc", 1), Shielded("Axe", 1));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void Shielding_yourself_is_no_assist_and_unknown_shields_are_not_blamed_on_anyone()
    {
        var report = Replay(
            Cards,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 2),
            Shielded("Axe", 2), // all of it was Axe's own shield
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Bard", 1),
            Shielded("Bard", 3)); // Bard was reduced by 3, only 1 of it is known to be Doc's

        Assert.Equal(0, Of(report, "Axe").ShieldAssist);
        Assert.Equal(1, Of(report, "Doc").ShieldAssist);
    }

    // ---- a hit the shield absorbed whole: the game logs Shielded as 0 for a player, so the figure comes from the attack's modifier event ----

    /// <summary>The modifier draw of a monster's attack on a party member: the target's shield, and the attack's value before the shield.</summary>
    private static string AttackOn(string victim, int before, int shield, string cards = "\"+0\"", string turn = "t1") =>
        Event(
            "SEventAttackModifier",
            $"\"ActorClass\":\"Boss\",\"ActorType\":\"Enemy\",\"ActedOnByClass\":\"{victim}\",\"ActedOnType\":\"Player\",\"PreModifierAttackStrength\":{before},\"UsedAttackModifierStrings\":[{cards}],\"TargetActorShield\":{shield},\"FinalAttackStrength\":0,\"CurrentPhaseActorGuid\":\"{turn}\",\"Round\":1");

    /// <summary>The hit that follows it: nothing was taken, nothing was logged as shielded, and the game's shield value is on the event.</summary>
    private static string Absorbed(string victim, int shield, string turn = "t1", int avoided = 0) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Boss\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":0,\"Avoided\":{avoided},\"Shield\":{shield},\"CauseOfDamage\":\"EnemyAttack\",\"CurrentPhaseActorGuid\":\"{turn}\",\"Round\":1");

    /// <summary>A hit that got through with some of the shield: the game's Shielded and its shield value both on the event.</summary>
    private static string GotThrough(string victim, int shielded, int shield) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Boss\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"Shielded\":{shielded},\"Shield\":{shield},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1");

    [Fact]
    public void A_shield_you_gave_that_took_a_whole_hit_is_your_assist_though_the_game_logged_nothing_shielded()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            AttackOn("Axe", before: 2, shield: 2),
            Absorbed("Axe", shield: 2));

        Assert.Equal(2, Of(report, "Doc").ShieldAssist);
        Assert.Equal(0, Of(report, "Axe").ShieldAssist);
    }

    [Fact]
    public void An_aura_that_was_up_for_a_hit_the_ally_own_shield_could_have_taken_alone_shares_it()
    {
        // The Brute's own Shield 1 and the Tinkerer's aura: the game says the shield was 2, the attack was 2 (the first line of the play-test of 2026-12-18).
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 1),
            Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1),
            AttackOn("Axe", before: 2, shield: 2),
            Absorbed("Axe", shield: 2));

        Assert.Equal(1, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void An_aura_is_no_assist_when_the_game_says_the_shield_was_only_the_one_you_gave_yourself()
    {
        // The aura was played but the ally was out of its reach: the hit's shield value is the ally's own 1.
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", AxeCard, "Axe", "Axe", 1),
            Ability("Shield", "ApplyToActor", DocShieldAura, "Doc", "Doc", 1),
            GotThrough("Axe", shielded: 1, shield: 1));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void A_missed_attack_took_nothing_so_the_shield_gets_no_assist()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            AttackOn("Axe", before: 2, shield: 2, cards: "\"x0\""),
            Absorbed("Axe", shield: 2));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void A_modifier_event_of_another_turn_is_not_the_hit()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            AttackOn("Axe", before: 2, shield: 2, turn: "t1"),
            Absorbed("Axe", shield: 2, turn: "t2"));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void A_hit_the_player_avoided_by_discarding_cards_is_no_shield_assist()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            AttackOn("Axe", before: 2, shield: 2),
            Absorbed("Axe", shield: 2, avoided: 2));

        Assert.Equal(0, Of(report, "Doc").ShieldAssist);
    }

    [Fact]
    public void The_modifier_event_is_used_for_one_hit_only()
    {
        var report = Replay(
            WithAuras,
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2),
            AttackOn("Axe", before: 2, shield: 2),
            Absorbed("Axe", shield: 2),
            Absorbed("Axe", shield: 2)); // a second hit with no modifier event of its own

        Assert.Equal(2, Of(report, "Doc").ShieldAssist);
    }

    // ---- without data ----

    [Fact]
    public void Credits_no_assists_without_the_rules_data_or_for_cards_it_does_not_know()
    {
        var lines = new[]
        {
            Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Heal("Axe", "Axe", 4),
            Ability("Shield", "ApplyToActor", DocShieldCard, "Doc", "Axe", 2), Shielded("Axe", 2),
            Hit("Axe", 5, BardSong, "CharacterAbility"),
            Ability("Heal", "ApplyToActor", DocPack, "Axe", "Axe", 4), Cure("Axe", "Axe"),
        };
        var withoutRules = Replay(null, lines);
        var unknownCards = Replay(new CardOwnership(ImmutableDictionary<int, string>.Empty, new[] { "Axe", "Doc" }.ToImmutableHashSet()), lines);

        foreach (var report in new[] { withoutRules, unknownCards })
        {
            foreach (var actor in report.Actors.Values)
                Assert.Equal((0, 0, 0, 0), (actor.HealAssist, actor.ShieldAssist, actor.DamageAssist, actor.CleanseAssist));
        }
    }
}
