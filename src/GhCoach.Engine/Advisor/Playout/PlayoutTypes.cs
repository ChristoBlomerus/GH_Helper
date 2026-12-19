using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Playout;

/// <summary>What one character does in a round played forward: the card that leads and the other, or a long rest when there are none.</summary>
internal sealed record RoundChoice(AbilityCard? Lead, AbilityCard? Other)
{
    public static RoundChoice LongRest { get; } = new(null, null);

    public bool Rests => Lead is null;

    public int Initiative => Lead?.Initiative ?? RestOption.LongRestInitiative;

    /// <summary>The price the character's turn is charged for cards it loses; worked out from its cards in the line when null.</summary>
    public StaminaPrice? Stamina { get; init; }
}

/// <summary>A round to play forward, from the board it starts on.</summary>
/// <param name="Board">Every figure where the round finds it; what the characters chose and the monsters drew is set by the playout.</param>
/// <param name="Players">The characters' cards, modifier decks and items, as the live line lists them.</param>
/// <param name="Before">The journal's lines before the round, which the monsters' decks and the scenario's state are rebuilt from.</param>
internal sealed record PlayoutRound(
    BoardMap Map,
    LiveBoard Board,
    RulesDatabase Rules,
    IReadOnlyList<LivePlayer> Players,
    IReadOnlyList<JournalEvent> Before)
{
    public int Round => Board.Round;

    /// <summary>The board is a card choice's: the round's two cards are still in each hand, which the price of a lost card reads.</summary>
    public bool Choosing { get; init; }

    /// <summary>Set for a round that is played rather than estimated, as self-play plays it; null for an estimate.</summary>
    public WorldRules? World { get; init; }
}

/// <summary>
/// The rules of a round that is played rather than estimated (docs/phase-3-party-plan.md §3x). Each attack of a monster lands on its own;
/// one that would take all a character's health costs it a card instead, or exhausts it. A retaliate takes its health off the attacker, a
/// Wound takes 1 at the start of each turn of a character's or a monster's, what stops or hinders a monster goes with its turn, and a summon
/// placed is on the board for the monsters after it. Each character's turn is priced as turn advice prices it, next round included.
/// </summary>
/// <param name="Negate">Asked about a character, by class id, facing an attack that would take all its health: true when it has lost a card to keep it.</param>
internal sealed record WorldRules(Func<string, bool> Negate);

/// <summary>
/// A round picked up at a character's turn (§3v, decision 4): the figures ahead of it in the order have had theirs, and it takes the given
/// turn instead of one the playout would search.
/// </summary>
/// <param name="ClassId">The character whose turn it is.</param>
/// <param name="Initiative">The initiative it acts at, which the card left in its hand need not have.</param>
/// <param name="Turn">A turn ranked on the board as it stands, with the state it leaves.</param>
internal sealed record PlayoutStart(string ClassId, int Initiative, TurnOption Turn);

/// <summary>One turn of the round as it was played: who had it, and the board it found.</summary>
internal sealed record PlayoutTurn(string ClassId, FigureRole Role, LiveBoard Before);

/// <summary>What a round came to.</summary>
/// <param name="Value">
/// In health, as every score is: what the party dealt and healed, less what it took, with each character's prices from its turn, less what
/// the monsters left alive are expected to do next round (docs/phase-3-party-plan.md §3u, decision 4).
/// </param>
/// <param name="Turns">The turns in the order they were played, a summon's just before its owner's.</param>
/// <param name="End">The board the round ends on.</param>
internal sealed record PlayoutResult(double Value, ImmutableArray<PlayoutTurn> Turns, LiveBoard End)
{
    /// <summary>The damage each party class took from the monsters this round.</summary>
    public ImmutableDictionary<string, double> Taken { get; init; } = ImmutableDictionary<string, double>.Empty;

    /// <summary>The turn each character took; none for a character that rested or had no cards.</summary>
    public ImmutableDictionary<string, TurnOption> Chosen { get; init; } = ImmutableDictionary<string, TurnOption>.Empty;

    /// <summary>The conditions on monsters that are not on <see cref="End"/>, by <see cref="MonsterReply.KeyOf"/>.</summary>
    public ImmutableDictionary<string, ImmutableArray<string>> Applied { get; init; } = ImmutableDictionary<string, ImmutableArray<string>>.Empty;

    /// <summary>The songs up when the round ends.</summary>
    public ImmutableArray<BoardSong> Songs { get; init; } = [];
}
