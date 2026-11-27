using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// An initiative a character may lead with, against the monsters' decks (docs/phase-3-plan.md §3i, item 10): how many of each deck's cards
/// come before it, and which initiatives split every deck the same way.
/// </summary>
public sealed class LeadTests
{
    // The Hounds' cards in the user's first play.
    private static readonly int[] HoundDeck = [6, 7, 19, 19, 26, 26, 72, 83];

    [Theory]
    [InlineData(27, 6)]
    [InlineData(26, 4)] // a card at the lead's initiative comes after: players go first on a tie
    [InlineData(8, 2)]
    public void A_deck_splits_by_the_cards_below_the_lead(int initiative, int below)
    {
        var lead = Lead.At(initiative, Reply(("HoundID@1,0", "HoundID", HoundDeck)));

        Assert.Equal(initiative, lead.Initiative);
        Assert.Equal(new DeckSplit(below, 8), lead.Decks["HoundID"]);
        Assert.Equal(below / 8.0, lead.Decks["HoundID"].Chance, precision: 9);
    }

    [Fact]
    public void Elites_and_normals_of_one_deck_split_as_one()
    {
        var lead = Lead.At(27, Reply(("HoundEliteID@1,0", "HoundID", HoundDeck), ("HoundID@2,0", "HoundID", HoundDeck)));

        Assert.Equal(["HoundID"], lead.Decks.Keys);
    }

    [Fact]
    public void Leads_that_split_every_deck_the_same_way_have_one_signature()
    {
        var reply = Reply(("HoundID@1,0", "HoundID", HoundDeck), ("OozeID@2,0", "OozeID", [28, 90]));

        Assert.Equal(Lead.At(27, reply).Signature, Lead.At(28, reply).Signature);
        Assert.NotEqual(Lead.At(28, reply).Signature, Lead.At(29, reply).Signature); // the Oozes' 28 comes before 29
    }

    [Fact]
    public void A_reply_that_does_not_say_what_each_card_does_has_no_decks()
    {
        var lead = Lead.At(27, MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        Assert.Empty(lead.Decks);
        Assert.Equal("", lead.Signature);
    }

    private static MonsterReply Reply(params (string Monster, string Deck, int[] Cards)[] monsters) =>
        new(ImmutableDictionary<string, double>.Empty)
        {
            Cards = monsters.ToImmutableDictionary(
                monster => monster.Monster,
                monster => new MonsterByCard(
                    0,
                    monster.Deck,
                    [.. monster.Cards.Select((initiative, index) => new CardPart(900 + index, initiative, ImmutableDictionary<string, double>.Empty))])),
        };
}
