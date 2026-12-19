namespace GhCoach.Engine.Advisor.Songs;

/// <summary>What a song does for the figures it covers (docs/phase-3-plan.md §3g).</summary>
public enum SongKind
{
    /// <summary>An effect the advisor does not price: an attack or move bonus, a condition, a control. The song still takes a slot.</summary>
    Other,

    /// <summary>Every covered figure has the shield against each attack made on it.</summary>
    Shield,

    /// <summary>Every covered figure retaliates against each attack made on it from within the song's range.</summary>
    Retaliate,

    /// <summary>Every covered figure heals at the start of each of its turns.</summary>
    Heal,

    /// <summary>The enemies attack with disadvantage.</summary>
    Disadvantage,

    /// <summary>The covered figures' attacks are stronger (§3q): Power Ballad, Captivating Performance.</summary>
    AttackBonus,

    /// <summary>The covered figures' attacks wound (§3q): Wistful Wounding.</summary>
    Wounding,

    /// <summary>The singer curses an enemy at the start of each of her turns (§3q): Nightmare Serenade.</summary>
    Cursing,
}

/// <summary>Whom a song covers, judged from the singer: <see cref="Allies"/> are everyone on her side but her.</summary>
[Flags]
public enum SongCover
{
    None = 0,
    Self = 1,
    Allies = 2,
    Enemies = 4,
}

/// <summary>One song, as its card prints it.</summary>
/// <param name="CardId">The ability card the song is on; 0 when the effect it was read from did not say.</param>
/// <param name="Amount">The shield or retaliate strength, or the health a heal gives at the start of each turn; 0 for the others.</param>
/// <param name="Range">How far a retaliate reaches, in hexes; 0 for the others.</param>
public sealed record Song(int CardId, SongKind Kind, int Amount, int Range, SongCover Covers)
{
    /// <summary>How many hexes the song adds to every move of a figure it covers (Song of Speed adds 1).</summary>
    public int MoveBonus { get; init; }

    /// <summary>How much the song adds to the range of every ranged attack of a figure it covers (Song of Speed adds 1).</summary>
    public int RangeBonus { get; init; }

    /// <summary>An attack bonus that each covered figure gets on one attack of its turn (Power Ballad), not on every one.</summary>
    public bool OncePerTurn { get; init; }

    /// <summary>Whether the advisor can say what the song is worth.</summary>
    public bool IsPriced => Kind != SongKind.Other;
}

/// <summary>What the songs up add to a figure's moves, and to the range of its ranged attacks (docs/phase-3-plan.md §3j).</summary>
public readonly record struct SongBonus(int Move, int Range);
