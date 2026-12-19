using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Rests;

/// <summary>A rest a character can take at its card choice.</summary>
public enum RestKind
{
    /// <summary>No cards this round, at initiative 99: heal 2, refresh spent items, and lose a discarded card of your choice.</summary>
    Long,

    /// <summary>Lose a random discarded card, take the rest back, and choose two cards from the bigger hand.</summary>
    Short,
}

/// <summary>
/// A rest ranked beside the pairs of a card choice (docs/phase-3-completion-plan.md §3r), with a pair's score fields so that the two can be
/// set against each other: <see cref="Best"/> has the rest's damage (your summons'), healing, damage to take and score.
/// </summary>
public sealed record RestOption(RestKind Kind, TurnOption Best)
{
    /// <summary>The initiative of a long rest, after every monster card.</summary>
    public const int LongRestInitiative = 99;

    /// <summary>The pair to play after a short rest; null for a long rest.</summary>
    public CardPair? Pair { get; init; }

    /// <summary>The discarded card a long rest loses: the one worth least; null for a short rest, whose card is picked at random.</summary>
    public AbilityCard? Loses { get; init; }

    /// <summary>The health a long rest gives back.</summary>
    public double Heals { get; init; }

    /// <summary>Whether a long rest takes Poison off, which its healing does instead of giving health back.</summary>
    public bool CuresPoison { get; init; }

    /// <summary>Whether a long rest's healing takes a Wound off.</summary>
    public bool CuresWound { get; init; }

    /// <summary>The spent items a long rest brings back, by name.</summary>
    public ImmutableArray<string> Refreshes { get; init; } = [];

    /// <summary>The cards of a short rest's pair that are in the discard pile now, one of which the rest may lose.</summary>
    public ImmutableArray<AbilityCard> AtRisk { get; init; } = [];

    /// <summary>The cards in the discard pile now, which a short rest picks its lost card from.</summary>
    public int DiscardSize { get; init; }

    /// <summary>The card-playing turns the rest costs against playing on; 0 when the hand is too small to play on.</summary>
    public int StaminaTurns { get; init; }

    /// <summary>
    /// What <see cref="Best"/>'s score adds to its turn's own: the items a long rest brings back, less the rounds the rest costs and, for a
    /// short rest, what losing a card of the pair at random is expected to cost. The party's plan charges it on top of the turn it plays
    /// forward (docs/phase-3-party-plan.md §3v).
    /// </summary>
    public double Beyond { get; init; }

    public double Score => Best.Score;

    /// <summary>The initiative the character acts at.</summary>
    public int Initiative => Kind == RestKind.Long || Pair is null ? LongRestInitiative : Pair.Initiative;
}
