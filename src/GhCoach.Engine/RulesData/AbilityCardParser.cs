using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Parses <c>Parser: AbilityCard</c> files. The <c>Layout:</c> block only draws the card face, so the rules never read it; it is kept
/// whole on the card for <see cref="CardFaces"/>.
/// </summary>
public static class AbilityCardParser
{
    /// <summary>The <c>Character:</c> value of cards that every class has, such as the long rest.</summary>
    public const string AllClasses = "All";

    /// <summary>True for a card that every class has. Read it with <see cref="ParseShared"/>, not <see cref="Parse"/>.</summary>
    public static bool IsShared(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return string.Equals(root.Str("Character"), AllClasses, StringComparison.OrdinalIgnoreCase);
    }

    /// <exception cref="RulesDataException">A required field is missing.</exception>
    public static SharedCard ParseShared(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new SharedCard(root.RequireInt("ID"), root.RequireStr("Name"), root.RequireInt("Initiative"));
    }

    /// <exception cref="RulesDataException">A required field is missing, or <c>Discard</c> isn't two known piles.</exception>
    public static AbilityCard Parse(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var piles = root.StrList("Discard");
        if (piles.Length != 2)
            throw new RulesDataException($"Discard must name two piles (top, bottom); found {piles.Length}.");
        var data = root.Map("Data") ?? throw new RulesDataException("Required field 'Data' is missing.");

        return new AbilityCard(
            Id: root.RequireInt("ID"),
            ClassId: root.RequireStr("Character"),
            NameKey: root.RequireStr("Name"),
            Level: root.RequireStr("Level"),
            Initiative: root.RequireInt("Initiative"),
            TopPile: ParsePile(piles[0]),
            BottomPile: ParsePile(piles[1]),
            Top: ParseHalf(data.Map("Top")),
            Bottom: ParseHalf(data.Map("Bottom")),
            Layout: root.Map("Layout"));
    }

    private static CardPile ParsePile(string text) => text.ToUpperInvariant() switch
    {
        "DISCARD" => CardPile.Discard,
        "LOST" => CardPile.Lost,
        "PERMANENTLY LOST" => CardPile.PermanentlyLost,
        _ => throw new RulesDataException($"Unknown discard pile '{text}'."),
    };

    private static CardHalf ParseHalf(YMapping? half) => half is null
        ? CardHalf.Empty
        : new CardHalf(
            Abilities: AbilityParser.ParseAll(half.Map("Abilities")),
            Xp: half.Int("XP") ?? 0,
            Infusions: half.StrList("Infuse"),
            Raw: half)
        {
            Consumes = ConsumeParser.ParseAll(half.Map("Consumes")),
        };
}
