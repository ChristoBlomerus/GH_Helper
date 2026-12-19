using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The cards a character may be playing from, listed or hidden (docs/phase-4-plan.md §4d D3).</summary>
public sealed class KnownDeckTests
{
    private const string Ally = "BowID";

    private static AbilityCard Card(int id, string level, string classId = Ally)
    {
        var half = new CardHalf([], 0, [], YMapping.Empty);
        return new AbilityCard(id, classId, $"$card{id}$", level, 10 + id, CardPile.Discard, CardPile.Discard, half, half);
    }

    private static readonly IReadOnlyDictionary<int, AbilityCard> Cards = new[]
    {
        Card(1, "1"), Card(2, "X"), Card(3, "2"), Card(4, "3"), Card(5, "4"), Card(6, "1"), Card(7, "1"), Card(8, "1"), Card(9, "1", "KnightID"),
    }.ToImmutableDictionary(card => card.Id);

    private static LiveModifierDeck Deck => new(ImmutableDictionary<string, int>.Empty, ImmutableDictionary<string, int>.Empty);

    private static LivePlayer Listed() =>
        new(Ally, 8, 8, false, 2, 1, 1, 1, Deck, 0)
        {
            HandCards = [1, 2],
            RoundCards = [3],
            DiscardCards = [6],
            LostCards = [7],
            ActiveCards = [8],
        };

    /// <summary>A character whose cards are only counted: the discard, lost and board piles are face up for everyone.</summary>
    private static LivePlayer Hidden(int handCount = 4) =>
        new(Ally, 8, 8, false, handCount, 1, 1, 1, null, 0)
        {
            DiscardCards = [6],
            LostCards = [7],
            ActiveCards = [8],
        };

    private static int[] Ids(IEnumerable<AbilityCard> cards) => [.. cards.Select(card => card.Id)];

    [Fact]
    public void A_listed_character_holds_its_hand_and_the_cards_it_chose()
    {
        Assert.Equal([1, 2, 3], Ids(KnownDeck.Held(Cards, Listed(), level: 9)));
        Assert.Equal([1, 2], Ids(KnownDeck.InHand(Cards, Listed(), level: 9)));
    }

    [Fact]
    public void A_listed_character_has_every_card_its_piles_show()
    {
        Assert.Equal([1, 2, 3, 6, 7, 8], Ids(KnownDeck.Everything(Cards, Listed(), level: 9)));
    }

    [Fact]
    public void A_hidden_character_may_hold_its_classs_cards_up_to_its_level_less_those_seen()
    {
        // Level 3: the level 1 and X cards and those of levels 2 and 3, not level 4's, and not the three cards seen face up.
        Assert.Equal([1, 2, 3, 4], Ids(KnownDeck.Candidates(Cards, Hidden(), level: 3)));
        Assert.Equal([1, 2, 3, 4], Ids(KnownDeck.Held(Cards, Hidden(), level: 3)));
        Assert.Equal([1, 2, 3, 4], Ids(KnownDeck.InHand(Cards, Hidden(), level: 3)));
    }

    [Fact]
    public void A_hidden_character_with_no_level_known_gets_only_the_level_1_and_spare_cards()
    {
        Assert.Equal([1, 2], Ids(KnownDeck.Candidates(Cards, Hidden(), level: 0)));
    }

    [Fact]
    public void A_hidden_character_has_the_cards_seen_as_well_as_the_candidates_for_everything_it_has()
    {
        Assert.Equal([1, 2, 3, 4, 6, 7, 8], Ids(KnownDeck.Everything(Cards, Hidden(), level: 3)));
    }

    [Fact]
    public void A_card_chosen_for_the_round_is_not_a_candidate_for_the_hand()
    {
        var chosen = Hidden() with { RoundCards = [1, 2] };

        Assert.Equal([3, 4], Ids(KnownDeck.Candidates(Cards, chosen, level: 3)));
    }

    [Theory]
    [InlineData(4, 8, 0.5)]
    [InlineData(8, 4, 1.0)]
    [InlineData(0, 4, 0.0)]
    public void A_hidden_characters_card_is_as_likely_to_be_in_hand_as_the_hand_is_large(int handCount, int candidates, double chance)
    {
        Assert.Equal(chance, KnownDeck.ChanceInHand(Hidden(handCount), candidates), precision: 9);
    }

    [Fact]
    public void A_listed_character_has_the_cards_it_has_and_a_hidden_one_with_no_candidates_is_not_scaled()
    {
        Assert.Equal(1.0, KnownDeck.ChanceInHand(Listed(), 5), precision: 9);
        Assert.Equal(1.0, KnownDeck.ChanceInHand(Hidden(), 0), precision: 9);
    }
}
