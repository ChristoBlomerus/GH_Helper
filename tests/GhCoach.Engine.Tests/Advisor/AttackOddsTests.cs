using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The damage distributions a question's attacks are priced with. A search prices thousands of plays against one deck with a handful of
/// attack strengths, and working one out can take milliseconds, so each is kept.
/// </summary>
public sealed class AttackOddsTests
{
    private static DeckGroup Cards(ModifierOperation operation, int value, int count, bool rolling = false) =>
        new(new ModifierCardKind(new ModifierMath(operation, value), rolling), count);

    private static readonly ImmutableArray<DeckGroup> Deck =
        [Cards(ModifierOperation.Add, 0, 6), Cards(ModifierOperation.Add, 1, 5), Cards(ModifierOperation.Multiply, 0, 1), Cards(ModifierOperation.Add, 1, 3, rolling: true)];

    private static readonly ImmutableArray<DeckGroup> Other = [Cards(ModifierOperation.Add, 2, 1)];

    [Theory]
    [InlineData(0, AttackAdvantage.None)]
    [InlineData(3, AttackAdvantage.None)]
    [InlineData(3, AttackAdvantage.Advantage)]
    [InlineData(3, AttackAdvantage.Disadvantage)]
    public void Gives_what_the_deck_gives(int strength, AttackAdvantage advantage)
    {
        var odds = new AttackOdds();
        _ = odds.Of(Deck, 2, AttackAdvantage.None); // Something already kept must not be handed back for another attack.

        var kept = odds.Of(Deck, strength, advantage);

        Assert.Equal(ModifierDeckOdds.Attack(Deck, strength, advantage).Probabilities, kept);
    }

    [Fact]
    public void Works_each_attack_out_once()
    {
        var odds = new AttackOdds();

        var first = odds.Of(Deck, 3, AttackAdvantage.Disadvantage);
        var again = odds.Of(Deck, 3, AttackAdvantage.Disadvantage);

        Assert.Same(first, again);
    }

    [Fact]
    public void Tells_two_decks_apart()
    {
        var odds = new AttackOdds();
        _ = odds.Of(Deck, 3, AttackAdvantage.None);

        var other = odds.Of(Other, 3, AttackAdvantage.None);

        Assert.Equal(1.0, other[5], precision: 9);
    }

    [Fact]
    public void Every_state_a_question_comes_to_shares_what_was_worked_out()
    {
        var start = BoardSketch.State(BoardSketch.Map("......"), BoardSketch.Player("MedicID", 1));

        var moved = start.MovedTo(start.ActorHex + 1).WithConditionRules(GhCoach.Engine.Advisor.Conditions.ConditionRules.None);

        Assert.Same(start.Odds, moved.Odds);
    }
}
