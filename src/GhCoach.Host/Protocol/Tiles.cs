using System.Collections.Immutable;
using GhCoach.Engine.Metrics;

namespace GhCoach.Host.Protocol;

// The tile state the host sends (docs/phase-1-plan.md §4.2, docs/overlay-protocol.md). Every ratio is a fraction from 0 to 1,
// and null means "not known yet" (no damage settled, no kills), which the overlay draws as a dash.

/// <summary>Where the scenario stands: which segment of the journal, how far it got, and whether it ended.</summary>
/// <param name="Segment">1-based within the journal file.</param>
/// <param name="ResumedAtRound">Set when the journal began mid-scenario; totals start at that round.</param>
public sealed record ScenarioInfo(int Segment, int Round, string? Phase, int? ResumedAtRound, bool Finished);

/// <summary>Everything the overlay's tiles show for one scenario. Also the content of a session dump.</summary>
public sealed record TileSet(BoardTile Board, DamageTile Damage, SupportTile Support, PaceTile Pace, DeckTile Deck, ThreatTile Threat, WinTile Win, CardsTile Cards);

/// <summary>The scenario and its tiles at one moment: the same value is sent live and written at the end of a segment.</summary>
public sealed record OverlayState(ScenarioInfo Scenario, TileSet Tiles);

/// <param name="HasLive">False until the journal has a <c>live</c> line, which the monsters and elements come from.</param>
/// <param name="StrongElements">Element names in the strong column, in a fixed order.</param>
public sealed record BoardTile(bool HasLive, ImmutableArray<FactionGroup> Monsters, ImmutableArray<string> StrongElements, ImmutableArray<string> WaningElements);

/// <param name="Faction"><c>enemy</c>, <c>ally</c>, <c>enemy2</c> or <c>neutral</c>.</param>
/// <param name="Health">The group's total current health.</param>
public sealed record FactionGroup(string Faction, int Count, int Health);

/// <param name="Id">The game's class ID, the row's stable key.</param>
/// <param name="Name">The class's display name, or the ID when the rules data isn't loaded.</param>
/// <param name="Luck">The attack modifiers drawn minus what the deck held on average, summed over the attacks that could be judged (positive is lucky); null when none could.</param>
/// <param name="LuckAttacks">How many attacks <paramref name="Luck"/> covers.</param>
/// <param name="DamageAssist">Effective damage others dealt with this character's cards; the attacker keeps it in their own damage too.</param>
public sealed record DamageRow(
    string Id,
    string Name,
    bool IsSummon,
    int EffectiveDamage,
    int Overkill,
    double? OverkillShare,
    int Kills,
    int KillsBeforeAct,
    double? KillsBeforeActShare,
    double? Conversion,
    double? Luck,
    int LuckAttacks,
    int DamageAssist);

/// <param name="FirstRound">The round the first value belongs to.</param>
/// <param name="ByRound">Effective damage (overkill left out) per round from <paramref name="FirstRound"/> to the latest round with damage; rounds with none are 0.</param>
public sealed record DamageTile(ImmutableArray<DamageRow> Rows, int FirstRound, ImmutableArray<int> ByRound);

/// <param name="TankShareHits">This member's share of the monster hits the party took.</param>
/// <param name="TankShareDamage">This member's share of the damage those hits did.</param>
/// <param name="TankDamage">The damage monsters' hits did to this member (health lost, after shields): what they absorbed, not just their share.</param>
/// <param name="ShieldAssist">Damage that shields this character gave others absorbed; the shielded character keeps it in their own shield figure too.</param>
/// <param name="HealAssist">Healing others did with this character's cards (a Medical Pack, a song); the healer keeps it in their own healing too.</param>
/// <param name="CleanseAssist">Poison or wound cures others did with this character's cards; the healer keeps it in their own cleanses too.</param>
public sealed record SupportRow(
    string Id,
    string Name,
    bool IsSummon,
    int DamageShielded,
    int HealingLanded,
    int WastedHeals,
    int Cleanses,
    double? TankShareHits,
    double? TankShareDamage,
    int TankDamage,
    int ShieldAssist,
    int HealAssist,
    int CleanseAssist);

public sealed record SupportTile(ImmutableArray<SupportRow> Rows);

/// <param name="Discard">Cards in the discard pile plus this round's played cards (they're discarded at the end of the round).</param>
/// <param name="TurnsLeft">The most turns the character's cards can still pay for, assuming no more are lost.</param>
/// <param name="LostCardCost">Turns one more lost card would take away.</param>
/// <param name="XpPerRound">Null until a round has been played in this segment.</param>
/// <param name="Active">Cards on the board (persistent bonuses). They are in none of the piles, so they are not in <paramref name="TurnsLeft"/> either.</param>
/// <param name="ActiveLost">How many of the active cards go to the lost pile when their bonus ends (the rest come back to the discard pile).</param>
/// <param name="ActiveBack">Turns <paramref name="TurnsLeft"/> will gain when the active cards that return to the discard pile are back there.</param>
/// <param name="ActiveBurnt">Turns the active cards that will be lost cost: what <paramref name="TurnsLeft"/> would be higher by had they been in the discard pile. Already left out of <paramref name="TurnsLeft"/>.</param>
public sealed record PaceRow(
    string Id,
    string Name,
    int Hand,
    int Discard,
    int Lost,
    int TurnsLeft,
    int LostCardCost,
    bool LongResting,
    int DamageNegated,
    int Xp,
    double? XpPerRound,
    int Active,
    int ActiveLost,
    int ActiveBack,
    int ActiveBurnt);

public sealed record PaceTile(ImmutableArray<PaceRow> Rows);

/// <param name="Hidden">The plugin only wrote a card count (co-op honest mode), so there are no odds.</param>
/// <param name="AfterReshuffle">The draw pile is empty, so the numbers describe the deck as it will be after the reshuffle.</param>
/// <param name="UnknownCards">Cards whose name isn't in the rules data; they are left out of the odds.</param>
/// <param name="Odds">Base attacks 1 to 6; empty when hidden or when no card is known.</param>
public sealed record DeckRow(
    string Id,
    string Name,
    bool Hidden,
    int CardsLeft,
    int DoubleLeft,
    int NullLeft,
    int Bless,
    int Curse,
    bool ShufflePending,
    int UnknownCards,
    bool AfterReshuffle,
    ImmutableArray<OddsRow> Odds);

/// <param name="Availability"><c>ok</c>, <c>no-live</c> (no live line yet), or the rules state that stops the odds: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
/// <param name="AsOfPhase">The phase of the live line the deck was read from; draws between live lines make it a little stale.</param>
public sealed record DeckTile(string Availability, string? AsOfPhase, ImmutableArray<DeckRow> Rows);

/// <param name="Id">The monster kind's normal-variant class ID.</param>
/// <param name="Name">Its display name, or the ID when the rules data has none.</param>
/// <param name="Expected">The damage this kind is expected to do to the character this round.</param>
public sealed record ThreatSourceRow(string Id, string Name, double Expected);

/// <param name="Health">The character's current health.</param>
/// <param name="Expected">Expected damage this round from the monsters still to act, before shields.</param>
/// <param name="ChanceHit">The chance of taking any damage.</param>
/// <param name="ChanceDown">The chance the damage is at least <paramref name="Health"/>.</param>
/// <param name="Sources">The monster kinds behind <paramref name="Expected"/>, most damaging first.</param>
public sealed record ThreatRow(
    string Id,
    string Name,
    bool IsSummon,
    int Health,
    double Expected,
    double ChanceHit,
    double ChanceDown,
    ImmutableArray<ThreatSourceRow> Sources);

/// <param name="Availability"><c>ok</c>; <c>no-live</c> (no live line yet); <c>no-map</c> (the plugin has not written the board); or the rules state that stops it: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
/// <param name="Acting">Monsters still to act this round.</param>
/// <param name="ModelledShare">The share of the (monster, card) cases the forecast could model, 0 to 1; below 1 the damage is an under-estimate.</param>
public sealed record ThreatTile(string Availability, int Round, int Acting, double ModelledShare, ImmutableArray<ThreatRow> Rows);

/// <param name="Type">The game's objective type, e.g. <c>KillAllEnemies</c>, <c>ReachRound</c>.</param>
/// <param name="Result"><c>win</c> or <c>lose</c>: what happens when it is met.</param>
/// <param name="Progress">0 to 1, or null when unknown.</param>
/// <param name="Detail">Plain text such as "round 7 of 10" or "3 of 5".</param>
/// <param name="Modelled">Whether the win chance takes it into account; if not, only its progress is shown.</param>
public sealed record ObjectiveRow(string Type, string Result, bool Complete, bool Optional, double? Progress, string? Detail, bool Modelled);

/// <param name="DamageNeeded">Enemy health the hardest objective still needs the party to remove; null when that objective is not a damage one.</param>
/// <param name="RoundsToSurvive">Rounds the hardest objective asks the party to last; null when it is not a survive one.</param>
/// <param name="PartyDamagePerRound">What the party is expected to deal per round.</param>
/// <param name="RoundsNeeded">Rounds the damage takes at that pace; null when the party runs out first.</param>
/// <param name="RoundsLeft">Rounds until the race ends.</param>
/// <param name="LimitKind"><c>cards</c> or <c>health</c> (a character), <c>characters</c> (enough have fallen) or <c>deadline</c> (a round limit).</param>
public sealed record WinDrivers(
    double? DamageNeeded,
    double? RoundsToSurvive,
    double PartyDamagePerRound,
    double? RoundsNeeded,
    double RoundsLeft,
    string LimitKind,
    string? LimitedById,
    string? LimitedByName);

/// <param name="Availability"><c>ok</c>; <c>over</c> (the game said how it ended, see <paramref name="Result"/>); <c>no-live</c>; <c>unmodelled</c> (a required objective has no model, so there are objectives but no chance); or the rules state that stops it: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
/// <param name="Chance">The chance of winning, 0 to 1; 1 or 0 once the result is known; null when there is none to show.</param>
/// <param name="Result"><c>win</c>, <c>lose</c> or <c>resign</c> once the journal has the game's finished event (a resign has no chance); otherwise null.</param>
/// <param name="ObjectivesKnown">False when the journal doesn't list objectives (written before the plugin did), so the usual kill-everything win is assumed.</param>
/// <param name="FirstRound">The round the first value of <paramref name="ByRound"/> belongs to.</param>
/// <param name="ByRound">The chance at the start of each round from <paramref name="FirstRound"/>; a round with none repeats the one before.</param>
public sealed record WinTile(
    string Availability,
    int Round,
    double? Chance,
    string? Result,
    bool ObjectivesKnown,
    int FirstRound,
    ImmutableArray<double> ByRound,
    ImmutableArray<ObjectiveRow> Objectives,
    WinDrivers? Drivers);

/// <summary>What using one half of a card is worth, before the board is considered (docs/phase-3-plan.md, P3-M2).</summary>
/// <param name="Damage">Expected damage to one target, from the cards left in the character's modifier deck; the printed number when the deck isn't known.</param>
/// <param name="Move">Movement, as printed.</param>
/// <param name="LostTurns">The card-playing turns this half costs by losing the card; 0 when it is discarded.</param>
/// <param name="Pile"><c>discard</c>, <c>lost</c> or <c>permanently-lost</c>: where the card goes after this half.</param>
/// <param name="Unpriced">Kinds of effect on this half with no price (conditions, summons, active bonuses…), so the overlay can say what is left out.</param>
public sealed record HalfRow(
    double Damage,
    double Heal,
    double Shield,
    double Retaliate,
    int Move,
    int LostTurns,
    string Pile,
    ImmutableArray<string> Unpriced);

/// <param name="Name">The card's display name, or "Card <paramref name="Id"/>" when the rules data has none.</param>
/// <param name="InRound">Chosen for this round and not played yet; the other cards are in hand.</param>
public sealed record CardRow(int Id, string Name, int Initiative, bool InRound, HalfRow Top, HalfRow Bottom);

/// <param name="Hidden">The plugin wrote only card counts (co-op honest mode), so there are no cards to price.</param>
/// <param name="DeckKnown">The modifier deck's cards are known, so damage is the deck's average; otherwise it is the printed number.</param>
/// <param name="UnknownCards">Card IDs the rules data doesn't have; they are left out of <paramref name="Cards"/>.</param>
/// <param name="Cards">This round's cards first, then the hand, each in card ID order.</param>
public sealed record CharacterCards(string Id, string Name, bool Hidden, bool DeckKnown, int UnknownCards, ImmutableArray<CardRow> Cards);

/// <param name="Availability"><c>ok</c>; <c>no-live</c>; or the rules state that stops it: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
public sealed record CardsTile(string Availability, ImmutableArray<CharacterCards> Characters);
