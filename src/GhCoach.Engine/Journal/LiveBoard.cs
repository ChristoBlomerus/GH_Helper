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
    /// <summary>The most health the figure can have; 0 when the line does not say.</summary>
    public int MaxHealth { get; init; }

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
    public static LiveBoard From(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));

        var figures = ImmutableArray.CreateBuilder<BoardFigure>();
        Add(figures, live.Data, "players", FigureRole.Player);
        Add(figures, live.Data, "heroSummons", FigureRole.HeroSummon);
        Add(figures, live.Data, "monsters", FigureRole.Monster);
        return new LiveBoard(live.Round, live.Phase, figures.ToImmutable());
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

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
}
