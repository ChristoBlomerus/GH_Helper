using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Which ability cards bring the owner's own lost cards back (docs/phase-4-play-plan.md §4m M4). Shapes are the ones in the real export:
/// Reviving Ether writes "All" with no filter, Twin Restoration and Unending Dominance write <c>Filter: [Self]</c>, Continual Supply writes
/// <c>Filter: Self</c>; the cards that recover an ally's cards name the ally in a filter map, and the Tribal Sigil recovers only cards of a kind.
/// </summary>
public sealed class RecoveryCardsTests
{
    private static AbilityCard Card(string top, string bottom, string piles = "[Permanently Lost, Discard]") =>
        AbilityCardParser.Parse(YamlReader.Parse(
            $"Parser: AbilityCard\nID: 63\nCharacter: SpellweaverID\nName: $Card63$\nLevel: 1\nInitiative: 10\nDiscard: {piles}\nData:\n    Top:\n        Abilities:\n            {top}\n    Bottom:\n        Abilities:\n            {bottom}\n").Root);

    private const string Move = "BMove:\n                Move: 4";

    [Fact]
    public void Recovering_all_with_no_filter_is_the_owners_own_and_goes_where_the_half_sends_the_card()
    {
        var found = RecoveryCards.Of(Card("TRecover:\n                RecoverLostCards: All", Move));

        Assert.Equal(new CardRecovery(RecoveryCards.AllLost, CardPile.PermanentlyLost, CardPile.Discard), found);
    }

    [Theory]
    [InlineData("Filter: [Self]")]
    [InlineData("Filter: Self")]
    public void A_filter_of_the_owner_alone_is_the_owners_own(string filter)
    {
        var found = RecoveryCards.Of(Card("TRecover:\n                RecoverLostCards: 2\n                " + filter, Move));

        Assert.Equal(2, found?.Amount);
    }

    [Fact]
    public void A_recovery_on_the_bottom_sends_the_card_to_the_pile_of_the_bottom()
    {
        var found = RecoveryCards.Of(Card(Move.Replace("BMove", "TMove", StringComparison.Ordinal), "BRecover:\n                RecoverLostCards: 4\n                Filter: [Self]", "[Discard, Permanently Lost]"));

        Assert.Equal(new CardRecovery(4, CardPile.PermanentlyLost, CardPile.Discard), found);
    }

    [Fact]
    public void A_recovery_that_targets_an_ally_does_nothing_for_the_owners_pile()
    {
        var ally = "TRecover:\n                RecoverLostCards: 1\n                Range: 3\n                Filter:\n                    TargetType: Ally";

        Assert.Null(RecoveryCards.Of(Card(ally, Move)));
    }

    [Fact]
    public void A_recovery_of_one_kind_of_card_is_not_read()
    {
        var sigil = "BRecover:\n                RecoverLostCards:\n                    Strength: 2\n                    RecoverCardsWithAbilityOfTypeFilter: [Summon]\n                Filter: Self";

        Assert.Null(RecoveryCards.Of(Card(Move.Replace("BMove", "TMove", StringComparison.Ordinal), sigil)));
    }

    [Fact]
    public void A_card_without_a_recovery_has_none() =>
        Assert.Null(RecoveryCards.Of(Card("TAttack:\n                Attack: 3", Move)));

    [Fact]
    public void The_bigger_recovery_wins_when_both_halves_have_one()
    {
        var found = RecoveryCards.Of(Card("TRecover:\n                RecoverLostCards: 1", "BRecover:\n                RecoverLostCards: 3", "[Discard, Permanently Lost]"));

        Assert.Equal(3, found?.Amount);
        Assert.Equal(CardPile.PermanentlyLost, found?.Pile);
    }
}
