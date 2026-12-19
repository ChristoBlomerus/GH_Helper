using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>Where a card goes after one of its halves is used.</summary>
public enum CardPile
{
    Discard,
    Lost,

    /// <summary>Lost, and no effect can bring it back.</summary>
    PermanentlyLost,
}

/// <summary>The top or bottom half of an ability card.</summary>
/// <param name="Xp">XP for using this half (the half-level <c>XP:</c> field).</param>
/// <param name="Infusions">Elements this half infuses.</param>
/// <param name="Raw">The whole half, kept so no field is lost.</param>
public sealed record CardHalf(ImmutableArray<Ability> Abilities, int Xp, ImmutableArray<string> Infusions, YMapping Raw)
{
    public static CardHalf Empty { get; } = new([], 0, [], YMapping.Empty);

    /// <summary>What elements may be used up for, each a choice of the player's (docs/phase-3-completion-plan.md §3o).</summary>
    public ImmutableArray<ElementConsume> Consumes { get; init; } = [];
}

/// <summary>A class ability card (<c>Parser: AbilityCard</c>).</summary>
/// <param name="Level">"1"–"9", "X", or "0" (one card in the game).</param>
/// <param name="TopPile">Where the card goes after its top half is used.</param>
/// <param name="BottomPile">Where the card goes after its bottom half is used.</param>
/// <param name="Layout">
/// The <c>Layout:</c> block, which draws the card's face: for each half, a list of rows, trackers and other marks. Kept for
/// <see cref="CardFaces"/>; the rules never read it. Null when the card has none (a card written by hand, as in the tests).
/// </param>
public sealed record AbilityCard(
    int Id,
    string ClassId,
    string NameKey,
    string Level,
    int Initiative,
    CardPile TopPile,
    CardPile BottomPile,
    CardHalf Top,
    CardHalf Bottom,
    YMapping? Layout = null);

/// <summary>
/// A card every class has (<c>Character: All</c>), with no halves or piles. The export has one: the long rest,
/// with ID −1 and initiative 99.
/// </summary>
public sealed record SharedCard(int Id, string NameKey, int Initiative);
