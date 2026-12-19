using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Bonuses;

/// <summary>What a persistent bonus does when it fires (docs/phase-4-plan.md §4g).</summary>
public enum BonusKind
{
    /// <summary>An ability played after each attack of the figures it covers (Blood Hunger: Heal 2 after the Bear's attacks).</summary>
    AfterAttack,

    /// <summary>An ability played after each action of a kind (Epidemic: Poison all next to you after each Move).</summary>
    AfterAction,

    /// <summary>An ability played at the start of each of the caster's turns.</summary>
    StartOfTurn,

    /// <summary>An ability played at the end of each of the caster's turns.</summary>
    EndOfTurn,

    /// <summary>Strength added to the caster's attacks.</summary>
    AttackBuff,

    /// <summary>Move added to the caster's moves; named, not priced.</summary>
    MoveBuff,
}

/// <summary>Whom a bonus covers.</summary>
[Flags]
public enum BonusCover
{
    None = 0,

    /// <summary>The character that plays the card.</summary>
    Self = 1,

    /// <summary>Summons of the classes in <see cref="PersistentBonus.SummonClasses"/>.</summary>
    Summons = 2,

    /// <summary>Allies, or an aura around the caster.</summary>
    Allies = 4,
}

/// <summary>
/// A bonus a card half puts on the board for more than the round it is played in, read from the export (<see cref="PersistentBonuses"/>).
/// What it is worth is <see cref="BonusWorth"/>'s; this says only what fires it, how often it can, whom it covers and what it does.
/// </summary>
/// <param name="Kind">What fires it.</param>
/// <param name="Name">The game's name for the behaviour (<c>EndActionAbility</c>, <c>BuffAttack</c>…), which is what a play names when it is not priced.</param>
/// <param name="CardId">The card it is on; 0 when the effect was not stamped with one.</param>
/// <param name="Uses">How many times it can fire: the length of its tracker; 0 when it has none and lasts until the card is removed.</param>
/// <param name="Amount">The strength a buff adds; 0 for the other kinds.</param>
/// <param name="Covers">Whom it covers.</param>
/// <param name="SummonClasses">The summon classes it covers.</param>
/// <param name="Fires">The ability it plays when it fires (the card's <c>AddActiveBonus</c>); null for a buff.</param>
/// <param name="ActionType">The type of action that fires an <see cref="BonusKind.AfterAction"/> bonus (<c>Move</c>).</param>
/// <param name="Conditional">An attack buff that only some targets get (a target with no adjacent allies, say).</param>
/// <param name="IsPriced">Whether <see cref="BonusWorth"/> prices it: its shape is one of the few it reads.</param>
public sealed record PersistentBonus(
    BonusKind Kind,
    string Name,
    int CardId,
    int Uses,
    int Amount,
    BonusCover Covers,
    ImmutableArray<string> SummonClasses,
    CardEffect? Fires,
    string? ActionType,
    bool Conditional,
    bool IsPriced);

/// <summary>
/// What a priced bonus is worth over the rounds it is expected to work, for the words that say so (docs/phase-4-plan.md §4g): the card, who
/// gets it, what it does a round and for how many rounds. Its worth is the two multiplied.
/// </summary>
/// <param name="ClassId">The class of the figure that gets it: the summon a heal is for, or the character itself.</param>
/// <param name="Effect">What it does each round, as <c>Heal</c>, <c>Attack</c>, <c>Poison</c> or <c>Strength</c>.</param>
/// <param name="PerRound">The worth of the rounds' fires, in health, for one round. Below 0 for a bonus that costs more than it gives.</param>
/// <param name="Rounds">How many rounds after this one it is priced for: the uses over the fires a round, at most <c>Horizon.Cap</c> and the rounds the scenario still needs.</param>
public sealed record BonusNote(PersistentBonus Bonus, string ClassId, string Effect, double PerRound, double Rounds)
{
    /// <summary>The worth of all of its rounds.</summary>
    public double Worth => PerRound * Rounds;
}
