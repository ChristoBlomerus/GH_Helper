using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>What a piece of a row on a card face is.</summary>
public enum FaceSegmentKind
{
    Text,

    /// <summary>An icon, named as the game names its sprite: <c>Attack</c>, <c>Range</c>, <c>Muddle</c>, <c>Fire</c>.</summary>
    Icon,

    /// <summary>A number the card gives (an attack's strength, a move's distance, a range).</summary>
    Amount,
}

/// <summary>One piece of a row on a card face.</summary>
public readonly record struct FaceSegment(FaceSegmentKind Kind, string Value)
{
    public static FaceSegment Text(string value) => new(FaceSegmentKind.Text, value);

    public static FaceSegment Icon(string name) => new(FaceSegmentKind.Icon, name);

    public static FaceSegment Amount(string value) => new(FaceSegmentKind.Amount, value);
}

/// <summary>
/// One half of a card as it is drawn (docs/phase-4-plan.md §4d, decision 4).
/// </summary>
/// <param name="Pile">Where the card goes when this half is used.</param>
/// <param name="Persistent">The half stays on the board after it is played (a persistent bonus, a song, a doom or an augment).</param>
/// <param name="RoundBonus">The half is a bonus for the rest of the round.</param>
/// <param name="Xp">The XP for using the half.</param>
/// <param name="Tracker">How many boxes the half's XP tracker has; 0 for none.</param>
/// <param name="Rows">The rows from top to bottom, each a list of segments. Spacer rows are left out.</param>
public sealed record FaceHalf(CardPile Pile, bool Persistent, bool RoundBonus, int Xp, int Tracker, ImmutableArray<ImmutableArray<FaceSegment>> Rows);

/// <summary>An ability card as it is drawn: its name, level and initiative, and its two halves.</summary>
public sealed record CardFace(int Id, string Name, string Level, int Initiative, FaceHalf Top, FaceHalf Bottom);
