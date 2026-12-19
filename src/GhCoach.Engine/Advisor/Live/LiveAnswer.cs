using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>What a character is asked to choose at this moment.</summary>
public enum AdviceMode
{
    /// <summary>The two cards of the round, from the hand.</summary>
    Selection,

    /// <summary>How to play the two cards already chosen.</summary>
    Turn,
}

/// <summary>One suggested play: the cards, what it does and costs in the terms the player compares plays in, and why it ranks where it does.</summary>
/// <param name="Title">The cards and halves, as the player reads them: "Hatchet top, Charge bottom".</param>
/// <param name="Steps">What each half does, in order, in words.</param>
/// <param name="Damage">Expected damage dealt.</param>
/// <param name="Kills">Expected enemies killed.</param>
/// <param name="Healing">Health healed.</param>
/// <param name="DamageTaken">The damage the party is still expected to take from the monsters after the play, less the shields it gives.</param>
/// <param name="StaminaTurns">Card-playing turns the play's lost cards take away (<c>StaminaMath.LostCardCost</c>); 0 when every card is discarded.</param>
/// <param name="Score">Damage and healing less the damage still to take, and what the play does for next round: health traded, which is what ranks the plays.</param>
/// <param name="Why">A template over these figures and the plays next to it (<see cref="PlayWhy"/>).</param>
public sealed record LivePlay(
    string Title,
    ImmutableArray<string> Steps,
    double Damage,
    double Kills,
    double Healing,
    double DamageTaken,
    int StaminaTurns,
    double Score,
    string Why)
{
    /// <summary>
    /// What the play does for the round after this one (docs/phase-3-plan.md §3g, Step 2), which <see cref="Score"/> includes: the damage the
    /// monsters it kills would have done, and what the songs it leaves up take off, deal and heal, less what the songs it replaces would have.
    /// 0 when nothing was priced for next round.
    /// </summary>
    public double NextRound { get; init; }

    /// <summary>The hexes the play brings the character nearer where it is heading (§3s), which <see cref="Score"/> values; 0 when it heads nowhere.</summary>
    public int Progress { get; init; }

    /// <summary>Whether the play opens a door with the whole party at it (§3s).</summary>
    public bool OpensDoor { get; init; }

    /// <summary>What the elements the play leaves give your other characters this round, which <see cref="Score"/> includes (§3o); 0 without any.</summary>
    public double ElementsNow { get; init; }

    /// <summary>
    /// What <see cref="Score"/> was charged for the cards the play loses (<see cref="TurnOption.StaminaCost"/>, §3i item 16), which
    /// <see cref="Why"/> says beside the turns they take away; 0 when no price was set.
    /// </summary>
    public double StaminaWorth { get; init; }

    /// <summary>The most any monster's Stun, Disarm, Immobilize or Muddle saves, which <see cref="Why"/> names; null when none saves anything.</summary>
    public ConditionSaving? Saving { get; init; }

    /// <summary>The part of <see cref="Damage"/> that traps and hazardous terrain on pushes' ways do, which <see cref="Why"/> says; null without any.</summary>
    public GroundShare? Ground { get; init; }

    /// <summary>When a card choice's lead acts against the monsters, which <see cref="Why"/> says; null for a play of a turn.</summary>
    public PlayTiming? Timing { get; init; }

    /// <summary>
    /// How many boards the figures average (docs/phase-3-plan.md §3l), which <see cref="Why"/> says when more than one: a card choice has
    /// more than one when a monster deck may come before its lead or after it, and would stand somewhere else for it.
    /// </summary>
    public int Boards { get; init; } = 1;

    /// <summary>
    /// The halves the play uses, in the order they are played, so the overlay can draw each card and outline the half to play (docs/phase-4-plan.md §4e).
    /// Empty for a long rest; for a short rest, the halves of the pair that follows it.
    /// </summary>
    public ImmutableArray<PlayCard> Cards { get; init; } = [];

    /// <summary>The card the character leads with, and the initiative it acts at; null for a play of one half or of a long rest.</summary>
    public PlayLead? Lead { get; init; }

    /// <summary><c>long</c> or <c>short</c> when the play is a rest; null otherwise.</summary>
    public string? Rest { get; init; }
}

/// <summary>One half of a play: which card, which half, and how it is played (docs/phase-4-plan.md §4e).</summary>
/// <param name="Slot"><c>top</c> or <c>bottom</c>: the half of the card that is played.</param>
/// <param name="Order">1 for the half played first, 2 for the second.</param>
/// <param name="IsDefault">The default attack 2 or move 2 is played in the slot instead of the card's own half.</param>
/// <param name="Loses">The card goes to the lost pile for this half.</param>
/// <param name="Item">The item that lets the half be played besides the turn's two; null for a half of the turn's own.</param>
public sealed record PlayCard(int CardId, string Slot, int Order, bool IsDefault, bool Loses, string? Item);

/// <summary>The card whose initiative the character acts at.</summary>
public sealed record PlayLead(int CardId, int Initiative);

/// <summary>How a lead splits one monster deck: <paramref name="Below"/> of the <paramref name="Left"/> cards it may still draw come first.</summary>
/// <param name="Monster">The monsters, as the player knows them.</param>
public sealed record DeckTiming(string Monster, int Below, int Left);

/// <summary>When a pair's lead acts against the monsters (docs/phase-3-plan.md §3i, item 14).</summary>
/// <param name="TakenBefore">The damage the party is expected to take before the turn, which <see cref="LivePlay.DamageTaken"/> includes.</param>
public sealed record PlayTiming(ImmutableArray<DeckTiming> Decks, double TakenBefore)
{
    /// <summary>The timing a pair was weighed with, its monster decks named as the rules name their monsters.</summary>
    public static PlayTiming Of(CardPair pair, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(pair);
        return new(
            [.. pair.Timing.Select(deck => new DeckTiming(ActorNames.OfMonster(rules, deck.Key), deck.Value.Below, deck.Value.Left))],
            pair.TakenBefore);
    }
}

/// <summary>The advice for one character: the top plays, or why there are none.</summary>
/// <param name="Unavailable">Why no plays could be made (no map line yet, one card left, a card the rules do not have…); null when there are some.</param>
/// <param name="Weighed">How many turns (or pairs of cards) were weighed before the time ran out.</param>
/// <param name="Possible">How many the cards allow.</param>
/// <param name="Complete">False when the time ran out first: the best play may be one that was not weighed.</param>
/// <param name="NotPriced">Effects on the plays that have no price here (conditions, summons…): a play that gives these up looks better than it is.</param>
public sealed record LiveCharacter(
    string ClassId,
    AdviceMode Mode,
    ImmutableArray<LivePlay> Plays,
    string? Unavailable,
    int Weighed,
    int Possible,
    bool Complete,
    ImmutableArray<string> NotPriced)
{
    public static LiveCharacter Without(string classId, AdviceMode mode, string reason) => new(classId, mode, [], reason, 0, 0, true, []);
}

/// <summary>The answer to "what should I do next?": what is on, and the advice for each character it applies to.</summary>
/// <param name="Note">What the player should know about whose advice this is or why there is none: a monster's turn, a character not yet known to be acting.</param>
/// <param name="Provisional">The journal did not name who is acting, so the advice is for every character of yours that has cards to play.</param>
/// <param name="Millis">How long the answer took to work out.</param>
public sealed record LiveAnswer(
    int Round,
    string? Phase,
    ImmutableArray<LiveCharacter> Characters,
    string? Note,
    bool Provisional,
    long Millis)
{
    /// <summary>The work of the second answer, the party's plan (§3v), to run once this one has gone out; null when there is none to make.</summary>
    public PartyFollowUp? FollowUp { get; init; }
}
