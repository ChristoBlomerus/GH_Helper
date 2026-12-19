using System.Collections.Immutable;
using System.Text.Json;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Journal;

public enum FigureRole
{
    Player,
    HeroSummon,
    Monster,
}

/// <summary>Where one figure stands on the board at the moment of a <c>live</c> line.</summary>
/// <param name="Faction"><c>enemy</c>, <c>ally</c>, <c>enemy2</c> or <c>neutral</c> for a monster; empty for players and summons.</param>
/// <param name="Level">The figure's level (a monster's scenario level, a character's level); 0 when not written.</param>
/// <param name="Conditions">Condition names such as <c>Muddle</c> or <c>Immobilize</c>.</param>
/// <param name="CardsPlayed">For a player, the ability cards chosen this round, in the order the plugin wrote them (the first sets the initiative).</param>
/// <param name="Guid">A monster's game id, which the turn events also carry; empty for journals written before the plugin wrote it, and for players and summons.</param>
/// <param name="Health">Current health; 0 when the line does not say.</param>
public sealed record BoardFigure(
    FigureRole Role,
    string ClassId,
    string Faction,
    int X,
    int Y,
    int Level,
    ImmutableArray<string> Conditions,
    bool LongResting,
    ImmutableArray<int> CardsPlayed,
    string Guid = "",
    int Health = 0)
{
    /// <summary>
    /// Who the figure is, wherever the advisor's plays move it (docs/phase-3-plan.md §3j, C5): its class and the tile it stood on in the live
    /// line it was read from. A copy keeps it, so what was put on a monster follows it when a push moves it. Every board of one question comes
    /// from one live line, so it tells its figures apart.
    /// </summary>
    public string Id { get; init; } = $"{ClassId}@{X},{Y}";

    /// <summary>The most health the figure can have; 0 when the line does not say.</summary>
    public int MaxHealth { get; init; }

    /// <summary>
    /// The number on a monster's or summon's standee, which breaks ties in the turn order; null for players, and on a line from before the
    /// plugin wrote it.
    /// </summary>
    public int? Standee { get; init; }

    /// <summary>The ability card a monster's class drew this round; null before the draw, for other figures, and on a line from before the plugin wrote it.</summary>
    public int? Card { get; init; }

    /// <summary>
    /// The Shield the turn's plays have given a summon; no line says it. The ordered forecast takes it off the blows that could kill the
    /// summon (docs/phase-3-completion-plan.md §3n). What a shield keeps off the party's health is priced apart from the board.
    /// </summary>
    public int Shield { get; init; }

    /// <summary>
    /// The initiative shown for a player whose cards are hidden (an ally, in co-op) once the cards are revealed; null otherwise, and on a line
    /// from before the plugin wrote it (docs/phase-3-party-plan.md §3w).
    /// </summary>
    public int? ShownInitiative { get; init; }

    public bool Has(string condition) => Conditions.Contains(condition, StringComparer.OrdinalIgnoreCase);

    /// <summary>Attacks on a poisoned figure are 1 stronger, and a heal on it restores no health but cures it.</summary>
    public bool IsPoisoned => Has("Poison");

    /// <summary>Whether a heal has a condition to take off the figure.</summary>
    public bool IsPoisonedOrWounded => IsPoisoned || Has("Wound");

    /// <summary>What Poison adds to an attack on a poisoned figure.</summary>
    public const int PoisonAdds = 1;

    /// <summary>The value of an attack of <paramref name="attack"/> on this figure: Poison adds 1, before the attack modifier is drawn.</summary>
    public int AttackValueAgainst(int attack) => IsPoisoned ? attack + PoisonAdds : attack;

    /// <summary>The figure as a heal leaves its conditions: without Poison and Wound.</summary>
    public BoardFigure WithoutPoisonOrWound() => this with
    {
        Conditions = [.. Conditions.Where(condition => !condition.Equals("Poison", StringComparison.OrdinalIgnoreCase) && !condition.Equals("Wound", StringComparison.OrdinalIgnoreCase))],
    };

    /// <summary>A muddled figure attacks with disadvantage, a strengthened one with advantage; both cancel.</summary>
    public AttackAdvantage Advantage
    {
        get
        {
            var strengthened = Has("Strengthen");
            var muddled = Has("Muddle");
            if (strengthened == muddled)
                return AttackAdvantage.None;
            return strengthened ? AttackAdvantage.Advantage : AttackAdvantage.Disadvantage;
        }
    }
}

/// <summary>Everyone's position at one <c>live</c> line: the part of it the monster AI needs. Figures without a tile are left out.</summary>
public sealed record LiveBoard(int Round, string? Phase, ImmutableArray<BoardFigure> Figures)
{
    /// <summary>
    /// The traps the advisor's plays have set off, by tile (docs/phase-3-plan.md §3j, C6): they are used up, so neither the monsters nor a
    /// later push meets them again. None on a line read from the journal, whose map line lists only the traps still there.
    /// </summary>
    public ImmutableSortedSet<(int X, int Y)> SprungTraps { get; init; } = [];

    /// <summary>The elements on the board; every one Inert on a line that writes none.</summary>
    public ElementBoard Elements { get; init; }

    /// <summary>The same board with the traps on <paramref name="tiles"/> gone off.</summary>
    public LiveBoard WithSprung(IEnumerable<(int X, int Y)> tiles) => this with { SprungTraps = SprungTraps.Union(tiles) };

    /// <summary>The used traps written out, to follow what a cache tells boards apart by; empty when there are none.</summary>
    internal string SprungKey() => SprungTraps.IsEmpty ? "" : $"~{string.Join(';', SprungTraps.Select(tile => $"{tile.X},{tile.Y}"))}";

    public static LiveBoard From(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));

        var figures = ImmutableArray.CreateBuilder<BoardFigure>();
        Add(figures, live.Data, "players", FigureRole.Player);
        Add(figures, live.Data, "heroSummons", FigureRole.HeroSummon);
        Add(figures, live.Data, "monsters", FigureRole.Monster);
        return new LiveBoard(live.Round, live.Phase, figures.ToImmutable()) { Elements = ElementBoard.From(live.Data) };
    }

    private static void Add(ImmutableArray<BoardFigure>.Builder figures, JsonElement root, string list, FigureRole role)
    {
        if (!root.TryGetProperty(list, out var items) || items.ValueKind != JsonValueKind.Array)
            return;

        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("tile", out var tile) || tile.ValueKind != JsonValueKind.Array || tile.GetArrayLength() < 2
                || !tile[0].TryGetInt32(out var x) || !tile[1].TryGetInt32(out var y))
                continue;

            figures.Add(new BoardFigure(
                role,
                Text(item, "class"),
                Text(item, "faction"),
                x,
                y,
                Number(item, "level"),
                Conditions(item),
                item.TryGetProperty("longResting", out var resting) && resting.ValueKind == JsonValueKind.True,
                Cards(item),
                Text(item, "guid"),
                Number(item, "health"))
            {
                MaxHealth = Number(item, "maxHealth"),
                Standee = OptionalNumber(item, "standee"),
                Card = role == FigureRole.Monster ? OptionalNumber(item, "card") : null,
                ShownInitiative = role == FigureRole.Player ? OptionalNumber(item, "initiative") : null,
            });
        }
    }

    private static ImmutableArray<string> Conditions(JsonElement figure)
    {
        if (!figure.TryGetProperty("conditions", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];

        var names = ImmutableArray.CreateBuilder<string>();
        foreach (var condition in list.EnumerateArray())
        {
            // Written as a bare name or as {"name": ..., "rounds": ...}.
            var name = condition.ValueKind == JsonValueKind.String
                ? condition.GetString()
                : condition.ValueKind == JsonValueKind.Object && condition.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (!string.IsNullOrEmpty(name))
                names.Add(name);
        }
        return names.ToImmutable();
    }

    private static ImmutableArray<int> Cards(JsonElement player)
    {
        if (!player.TryGetProperty("round", out var cards) || cards.ValueKind != JsonValueKind.Array)
            return [];
        return [.. cards.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out _)).Select(c => c.GetInt32())];
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static int Number(JsonElement element, string name) => OptionalNumber(element, name) ?? 0;

    private static int? OptionalNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
