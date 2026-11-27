using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// The attack value an attack-modifier event shows is the final one: it is already reduced by the target's shield. The luck index and the
/// modifier average need the value the modifier cards gave, before the shield. In real journals (checked on 258 events)
/// <c>Final = max(0, modified − max(0, shield − pierce))</c>.
/// </summary>
public sealed class AttackDrawTests
{
    private static JournalEvent Attack(int pre, int final, int shield = 0, int pierce = 0, params string[] used) =>
        JournalReader.Read(
        [
            "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAttackModifier\",\"PreModifierAttackStrength\":" + pre + ",\"FinalAttackStrength\":" + final +
            ",\"TargetActorShield\":" + shield + ",\"FinalPierce\":" + pierce + ",\"UsedAttackModifierStrings\":[" + string.Join(",", used.Select(s => "\"" + s + "\"")) + "]}}",
        ]).Events.Single();

    [Fact]
    public void Without_a_shield_it_is_the_final_value()
    {
        Assert.Equal(5, AttackDraw.Modified(Attack(3, 5, used: "<b><color=#FFA414>+2</color></b>")));
    }

    [Fact]
    public void Adds_back_what_the_targets_shield_took_off()
    {
        // base 2, +1 card = 3, shield 2 leaves 1.
        Assert.Equal(3, AttackDraw.Modified(Attack(2, 1, shield: 2, used: "+1")));
    }

    [Fact]
    public void Pierce_cancels_the_shield_before_it_is_added_back()
    {
        // base 3, x2 = 6, shield 1 but pierce 4: nothing was taken off.
        Assert.Equal(6, AttackDraw.Modified(Attack(3, 6, shield: 1, pierce: 4, used: "<b><color=#D92727>x2</color></b>")));
    }

    [Fact]
    public void Works_out_the_value_from_the_cards_when_the_shield_took_everything()
    {
        Assert.Equal(2, AttackDraw.Modified(Attack(1, 0, shield: 2, used: "x2 ")));
        Assert.Equal(1, AttackDraw.Modified(Attack(1, 0, shield: 1, used: "+0")));
        Assert.Equal(0, AttackDraw.Modified(Attack(1, 0, shield: 1, used: "x0 ")));
        Assert.Equal(0, AttackDraw.Modified(Attack(1, 0, shield: 2, used: "-1"))); // 1 - 1
    }

    [Fact]
    public void Ignores_cards_that_are_only_a_sprite_and_adds_up_rolling_cards()
    {
        // A rolling card with an effect and no number shows as blank; rolling +1 and +1 cards add up before a x2.
        Assert.Equal(3, AttackDraw.Modified(Attack(1, 0, shield: 5, used: new[] { "  ", "+2" })));
        Assert.Equal(6, AttackDraw.Modified(Attack(1, 0, shield: 9, used: new[] { "+1", "+1", "x2" }))); // (1 + 1 + 1) * 2
    }

    [Fact]
    public void Never_claims_more_than_the_shield_could_have_hidden()
    {
        // The cards say 5 but the final was 0 with shield 2, so the cards can't have given more than 2: trust the event, not the parse.
        Assert.Equal(2, AttackDraw.Modified(Attack(1, 0, shield: 2, used: "+4")));
    }

    [Fact]
    public void Uses_the_final_value_when_there_is_nothing_to_read()
    {
        Assert.Equal(4, AttackDraw.Modified(Attack(4, 4)));
    }
}
