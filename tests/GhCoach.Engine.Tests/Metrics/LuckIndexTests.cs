using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Metrics;

/// <summary>
/// The luck index: for each attack a character made, the modifier they actually drew minus what the deck held on average
/// (docs/metrics.md, "Luck index"). Positive means luckier than the deck's odds.
/// </summary>
public sealed class LuckIndexTests
{
    private static AttackModifierCard Card(string name, ModifierOperation operation, int value, bool bless = false, bool curse = false) =>
        new(name, new ModifierMath(operation, value), Shuffle: false, Rolling: false, bless, curse, AddTarget: false, YMapping.Empty);

    private static readonly ImmutableDictionary<string, AttackModifierCard> Cards = new[]
    {
        Card("P0", ModifierOperation.Add, 0),
        Card("P2", ModifierOperation.Add, 2),
        Card("Bless", ModifierOperation.Multiply, 2, bless: true),
    }.ToImmutableDictionary(card => card.Name);

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent Live(string classId, string available, string discarded = "") =>
        Line(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"" + classId + "\",\"health\":10,\"maxHealth\":10," +
            "\"level\":1,\"conditions\":[],\"longResting\":false,\"hand\":[],\"round\":[],\"modifierDeck\":{\"available\":{" + available + "}," +
            "\"discarded\":{" + discarded + "}},\"discard\":[],\"lost\":[]}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}");

    private static JournalEvent Attack(string classId, int baseAttack, int final, string advantage = "None", string type = "Player") =>
        Line(
            "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAttackModifier\",\"Round\":2,\"PreModifierAttackStrength\":" + baseAttack +
            ",\"FinalAttackStrength\":" + final + ",\"AdvantageStatus\":\"" + advantage + "\",\"ActorClass\":\"" + classId + "\",\"ActorType\":\"" + type + "\"}}");

    private static readonly ActorKey Berserker = new("BerserkerID", "Player");

    private static ImmutableDictionary<ActorKey, LuckResult> Run(params ModifierDraw[] draws) => LuckIndex.From(draws, Cards);

    [Fact]
    public void A_better_draw_than_the_deck_average_is_positive_luck()
    {
        // Deck {+0, +2}, base 3: the average attack is 4, and the draw was 5.
        var result = Run(new ModifierDraw(Attack("BerserkerID", 3, 5), Live("BerserkerID", "\"P0\":1,\"P2\":1")));

        Assert.Equal(1.0, result[Berserker].Luck, 12);
        Assert.Equal(1, result[Berserker].Attacks);
    }

    [Fact]
    public void A_targets_shield_does_not_make_a_draw_look_unlucky()
    {
        // Base 3 and a +2 card is 5; the target's Shield 2 leaves a final of 3. The draw was +2 against an average of +1: lucky, not unlucky.
        var shielded = Line(
            "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAttackModifier\",\"Round\":2,\"PreModifierAttackStrength\":3,\"FinalAttackStrength\":3," +
            "\"TargetActorShield\":2,\"FinalPierce\":0,\"AdvantageStatus\":\"None\",\"UsedAttackModifierStrings\":[\"+2\"],\"ActorClass\":\"BerserkerID\",\"ActorType\":\"Player\"}}");

        var result = Run(new ModifierDraw(shielded, Live("BerserkerID", "\"P0\":1,\"P2\":1")));

        Assert.Equal(1.0, result[Berserker].Luck, 12);
    }

    [Fact]
    public void Luck_adds_up_over_attacks_and_a_worse_draw_is_negative()
    {
        var live = Live("BerserkerID", "\"P0\":1,\"P2\":1");

        var result = Run(
            new ModifierDraw(Attack("BerserkerID", 3, 5), live),
            new ModifierDraw(Attack("BerserkerID", 3, 3), live),
            new ModifierDraw(Attack("BerserkerID", 3, 3), live));

        Assert.Equal(-1.0, result[Berserker].Luck, 12);
        Assert.Equal(3, result[Berserker].Attacks);
    }

    [Fact]
    public void Advantage_is_judged_against_the_odds_of_drawing_two_cards()
    {
        // With advantage the better of {+0, +2} counts, so 5 is expected from base 3; drawing 5 is exactly average.
        var result = Run(new ModifierDraw(Attack("BerserkerID", 3, 5, "Advantage"), Live("BerserkerID", "\"P0\":1,\"P2\":1")));

        Assert.Equal(0.0, result[Berserker].Luck, 12);
    }

    [Fact]
    public void Uses_the_live_line_that_was_current_at_the_draw()
    {
        var before = Live("BerserkerID", "\"P0\":3");
        var after = Live("BerserkerID", "\"P2\":3");

        var result = Run(new ModifierDraw(Attack("BerserkerID", 3, 5), before), new ModifierDraw(Attack("BerserkerID", 3, 5), after));

        // First attack: deck all +0, so 5 is +2 over the average of 3. Second: deck all +2, so 5 is exactly average.
        Assert.Equal(2.0, result[Berserker].Luck, 12);
    }

    [Fact]
    public void Judges_an_empty_draw_pile_by_the_discard_pile_without_blessings_it_will_be_reshuffled_into()
    {
        // The pile is empty, so the next draw is from the reshuffled discard: {+0, +2}; the blessing is dropped by the reshuffle.
        var live = Live("BerserkerID", "", "\"P0\":1,\"P2\":1,\"Bless\":1");

        var result = Run(new ModifierDraw(Attack("BerserkerID", 3, 5), live));

        Assert.Equal(1.0, result[Berserker].Luck, 12);
    }

    [Fact]
    public void Leaves_out_attacks_it_cannot_judge()
    {
        var hidden = Line(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"BerserkerID\",\"health\":10,\"maxHealth\":10," +
            "\"level\":1,\"conditions\":[],\"longResting\":false,\"handCount\":3,\"roundCount\":0,\"modifierDeckCount\":12,\"discard\":[],\"lost\":[]}]," +
            "\"monsters\":[],\"heroSummons\":[],\"elements\":{}}");

        var result = Run(
            new ModifierDraw(Attack("BerserkerID", 3, 5), null), // no live line yet
            new ModifierDraw(Attack("BerserkerID", 3, 5), hidden), // co-op: only a count of cards is written
            new ModifierDraw(Attack("HoundID", 3, 5, type: "Enemy"), Live("BerserkerID", "\"P0\":1")), // a monster's draw, not a character's
            new ModifierDraw(Attack("SawbonesID", 3, 5), Live("BerserkerID", "\"P0\":1")), // the class isn't in the live line
            new ModifierDraw(Attack("BerserkerID", 3, 5), Live("BerserkerID", "\"Strange\":4"))); // no card the rules know

        Assert.Empty(result);
    }

    [Fact]
    public void Gives_each_character_their_own_total()
    {
        var live = Line(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[" +
            "{\"class\":\"BerserkerID\",\"health\":10,\"maxHealth\":10,\"level\":1,\"conditions\":[],\"longResting\":false,\"hand\":[],\"round\":[]," +
            "\"modifierDeck\":{\"available\":{\"P0\":2},\"discarded\":{}},\"discard\":[],\"lost\":[]}," +
            "{\"class\":\"SawbonesID\",\"health\":10,\"maxHealth\":10,\"level\":1,\"conditions\":[],\"longResting\":false,\"hand\":[],\"round\":[]," +
            "\"modifierDeck\":{\"available\":{\"P2\":2},\"discarded\":{}},\"discard\":[],\"lost\":[]}]," +
            "\"monsters\":[],\"heroSummons\":[],\"elements\":{}}");

        var result = Run(new ModifierDraw(Attack("BerserkerID", 3, 5), live), new ModifierDraw(Attack("SawbonesID", 3, 3), live));

        Assert.Equal(2.0, result[Berserker].Luck, 12);
        Assert.Equal(-2.0, result[new ActorKey("SawbonesID", "Player")].Luck, 12);
    }
}
