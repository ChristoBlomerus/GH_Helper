using System.Globalization;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>What a card half's recovery brings back and where that half sends its card.</summary>
/// <param name="Amount">How many lost cards come back; <see cref="RecoveryCards.AllLost"/> for every one of them.</param>
/// <param name="Pile">Where the card goes when this half is played.</param>
/// <param name="OtherHalfPile">Where it goes when the other half is played instead.</param>
public readonly record struct CardRecovery(int Amount, CardPile Pile, CardPile OtherHalfPile);

/// <summary>
/// Finds the ability cards that bring the owner's own lost cards back (docs/phase-4-play-plan.md §4m M4): a <c>RecoverLostCards</c> that
/// targets the owner. The ones that recover an ally's cards (a Stamina Booster, a Chimeric Formula) leave the owner's pile as it is, and one
/// that only takes back cards of a kind (the Beast Tyrant's Tribal Sigil: summon cards) cannot be told from the piles, so neither is found.
/// </summary>
public static class RecoveryCards
{
    /// <summary>The amount of a recovery that brings back every lost card.</summary>
    public const int AllLost = int.MaxValue;

    private const string Recover = "RecoverLostCards";
    private const string Filter = "Filter";
    private const string SelfWord = "Self";
    private const string AllWord = "All";

    /// <summary>The recovery the card brings the owner, or null. A card with a recovery on both halves gives the larger.</summary>
    public static CardRecovery? Of(AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var top = AmountIn(card.Top.Raw) is { } onTop ? new CardRecovery(onTop, card.TopPile, card.BottomPile) : (CardRecovery?)null;
        var bottom = AmountIn(card.Bottom.Raw) is { } onBottom ? new CardRecovery(onBottom, card.BottomPile, card.TopPile) : (CardRecovery?)null;
        return (top, bottom) switch
        {
            ({ } a, { } b) => a.Amount >= b.Amount ? a : b,
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null,
        };
    }

    private static int? AmountIn(YNode node) => node switch
    {
        YMapping map => OwnRecovery(map) ?? map.Entries.Select(entry => AmountIn(entry.Value)).FirstOrDefault(amount => amount is not null),
        YSequence list => list.Items.Select(AmountIn).FirstOrDefault(amount => amount is not null),
        _ => null,
    };

    /// <summary>The amount of one ability that recovers lost cards for its owner: a number or "All", written as a plain value.</summary>
    private static int? OwnRecovery(YMapping ability)
    {
        if (ability[Recover] is not YScalar written || !TargetsOwner(ability[Filter]))
            return null;
        var text = written.Value.Trim();
        if (text.Equals(AllWord, StringComparison.OrdinalIgnoreCase))
            return AllLost;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0 ? amount : null;
    }

    /// <summary>No filter means the owner; so does "Self", alone or in a list. A filter written as a map names a kind of target (an ally).</summary>
    private static bool TargetsOwner(YNode? filter) => filter switch
    {
        null => true,
        YScalar scalar => scalar.Value.Trim().Equals(SelfWord, StringComparison.OrdinalIgnoreCase),
        YSequence list => list.Items.OfType<YScalar>().Any(item => item.Value.Trim().Equals(SelfWord, StringComparison.OrdinalIgnoreCase)),
        _ => false,
    };
}
