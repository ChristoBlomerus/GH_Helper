using System.Collections.Immutable;
using GhCoach.Engine.Metrics;

namespace GhCoach.Host.Protocol;

// The tile state the host sends (docs/phase-1-plan.md §4.2, docs/overlay-protocol.md). Every ratio is a fraction from 0 to 1,
// and null means "not known yet" (no damage settled, no kills), which the overlay draws as a dash.

/// <summary>Where the scenario stands: which segment of the journal, how far it got, and whether it ended.</summary>
/// <param name="Segment">1-based within the journal file.</param>
/// <param name="ResumedAtRound">Set when the journal began mid-scenario; totals start at that round.</param>
/// <param name="Sharing">Whose cards the plugin wrote on the latest live line (docs/phase-4-plan.md §4c): <c>yours</c>, <c>all</c> or <c>none</c>; null when the line says nothing (a journal from before plugin 0.4.0, or no live line yet).</param>
public sealed record ScenarioInfo(int Segment, int Round, string? Phase, int? ResumedAtRound, bool Finished, string? Sharing = null);

/// <summary>Everything the overlay's tiles show for one scenario. Also the content of a session dump.</summary>
public sealed record TileSet(BoardTile Board, DamageTile Damage, SupportTile Support, PaceTile Pace, DeckTile Deck, ThreatTile Threat, WinTile Win, CardsTile Cards, ReviewTile Review, GoalTile Goal, MomentsTile Moments, RecordsTile Records, TeamTile Team);

/// <summary>The scenario and its tiles at one moment: the same value is sent live and written at the end of a segment.</summary>
/// <param name="PartyClasses">The classes of the party's characters in order of appearance: whose cards the catalogue carries. Not part of the state message.</param>
public sealed record OverlayState(ScenarioInfo Scenario, TileSet Tiles, ImmutableArray<string> PartyClasses = default);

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
/// <param name="Owner">The character the row sits under (a summon, or a monster the character controlled); null on a character's own row, on a total and on a summon with no known owner.</param>
/// <param name="Kind"><c>character</c>, <c>summon</c>, <c>controlled</c> or <c>total</c>: the sum of a character and everything under it, whose id is the character's.</param>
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
    int DamageAssist,
    string? Owner = null,
    string Kind = "character");

/// <param name="FirstRound">The round the first value belongs to.</param>
/// <param name="ByRound">Effective damage (overkill left out) per round from <paramref name="FirstRound"/> to the latest round with damage; rounds with none are 0.</param>
public sealed record DamageTile(ImmutableArray<DamageRow> Rows, int FirstRound, ImmutableArray<int> ByRound)
{
    /// <summary>What the party's Poison and Wound did to monsters, one row per applier and condition (docs/phase-4-review-plan.md §4i). The damage is already in the rows above.</summary>
    public ImmutableArray<ConditionDamageRow> Conditions { get; init; } = [];

    /// <summary>What the monsters' Poison and Wound did to the party's side, one row per monster kind and condition.</summary>
    public ImmutableArray<ConditionDamageRow> Taken { get; init; } = [];
}

/// <param name="Id">The applier's class ID; empty when the journal does not say who it was.</param>
/// <param name="Name">The applier's display name; "Unknown" when the journal does not say.</param>
/// <param name="Condition"><c>Poison</c> or <c>Wound</c>.</param>
/// <param name="PutOn">How many times it was put on a figure.</param>
/// <param name="RoundsActive">The rounds it was on a figure, summed over the figures.</param>
/// <param name="Damage">The effective damage it did.</param>
/// <param name="PerRound"><paramref name="Damage"/> over <paramref name="RoundsActive"/>; null before it has been on a figure for a round.</param>
/// <param name="Cured">How many times it was taken off before the figure died.</param>
public sealed record ConditionDamageRow(string Id, string Name, bool IsSummon, string Condition, int PutOn, int RoundsActive, int Damage, double? PerRound, int Cured);

/// <param name="TankShareHits">This member's share of the monster hits the party took.</param>
/// <param name="TankShareDamage">This member's share of the damage those hits did.</param>
/// <param name="TankDamage">The damage monsters' hits did to this member (health lost, after shields): what they absorbed, not just their share.</param>
/// <param name="ShieldAssist">Damage that shields this character gave others absorbed; the shielded character keeps it in their own shield figure too.</param>
/// <param name="HealAssist">Healing others did with this character's cards (a Medical Pack, a song); the healer keeps it in their own healing too.</param>
/// <param name="CleanseAssist">Poison or wound cures others did with this character's cards; the healer keeps it in their own cleanses too.</param>
/// <param name="Owner">As on <see cref="DamageRow"/>.</param>
/// <param name="Kind">As on <see cref="DamageRow"/>.</param>
/// <param name="CardsRecovered">Cards that came back to this character's hand, from anyone's card or its own potion (docs/phase-4-play-plan.md §4o).</param>
/// <param name="RecoverAssist">Cards other characters got back with this character's cards. What those cards did on their first play is in the other assists.</param>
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
    int CleanseAssist,
    string? Owner = null,
    string Kind = "character",
    int CardsRecovered = 0,
    int RecoverAssist = 0);

public sealed record SupportTile(ImmutableArray<SupportRow> Rows);

/// <param name="Discard">Cards in the discard pile plus this round's played cards (they're discarded at the end of the round).</param>
/// <param name="TurnsLeft">The most turns the character's cards can still pay for, assuming no more are lost.</param>
/// <param name="LostCardCost">Turns one more lost card would take away.</param>
/// <param name="XpPerRound">Null until a round has been played in this segment.</param>
/// <param name="Active">Cards on the board (persistent bonuses). They are in none of the piles, so they are not in <paramref name="TurnsLeft"/> either.</param>
/// <param name="ActiveLost">How many of the active cards go to the lost pile when their bonus ends (the rest come back to the discard pile).</param>
/// <param name="ActiveBack">Turns <paramref name="TurnsLeft"/> will gain when the active cards that return to the discard pile are back there.</param>
/// <param name="ActiveBurnt">Turns the active cards that will be lost cost: what <paramref name="TurnsLeft"/> would be higher by had they been in the discard pile. Already left out of <paramref name="TurnsLeft"/>.</param>
/// <param name="Recovery">The turns the cards pay for if a card that brings lost cards back is played for it; null when there is no such card to play, nothing to bring back, or it would add nothing.</param>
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
    int ActiveBurnt,
    PaceRecovery? Recovery = null);

/// <param name="Card">The card's name, as the player reads it.</param>
/// <param name="Turns">The most turns the cards pay for when it is played to bring the lost cards back; always more than the row's <c>TurnsLeft</c>.</param>
public sealed record PaceRecovery(string Card, int Turns);

public sealed record PaceTile(ImmutableArray<PaceRow> Rows);

/// <param name="Hidden">The plugin only wrote a card count (co-op honest mode), so there are no odds.</param>
/// <param name="AfterReshuffle">The draw pile is empty, so the numbers describe the deck as it will be after the reshuffle.</param>
/// <param name="UnknownCards">Cards whose name isn't in the rules data; they are left out of the odds.</param>
/// <param name="Odds">Base attacks 1 to 6; empty when hidden or when no card is known.</param>
/// <param name="Yours">The character is yours for the advice; false for an ally's, whose deck is shown when all hands are shared.</param>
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
    ImmutableArray<OddsRow> Odds,
    bool Yours = true);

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
    WinDrivers? Drivers)
{
    /// <summary>Why the chance is what it is (docs/phase-4-review-plan.md §4h); null when there is no chance to explain or the scenario is over.</summary>
    public WinWhyRow? Why { get; init; }

    /// <summary>What would raise the chance and by how much, best first, at most three; empty when nothing would add a whole percent.</summary>
    public ImmutableArray<WinLeverRow> Levers { get; init; } = [];
}

/// <summary>The reasons for a win chance, in three short lines.</summary>
/// <param name="Need">The need that decides it and its margin.</param>
/// <param name="Ends">What ends the race first, and for whom.</param>
/// <param name="Change">Which way the chance moved since an earlier round start and the input that moved it most; null when it did not move a whole percent.</param>
public sealed record WinWhyRow(string Need, string Ends, string? Change);

/// <summary>One thing the players could do to raise the win chance.</summary>
/// <param name="Text">The lever in words.</param>
/// <param name="Gain">The chance it would add, 0 to 1 (0.09 is nine percentage points).</param>
public sealed record WinLeverRow(string Text, double Gain);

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
/// <param name="Pile">Where the card is (docs/phase-4-plan.md §4d D6): <c>round</c> (chosen for this round), <c>hand</c>, <c>discard</c>, <c>board</c> (a persistent bonus on the table) or <c>lost</c>. <paramref name="InRound"/> is true for <c>round</c> alone.</param>
public sealed record CardRow(int Id, string Name, int Initiative, bool InRound, HalfRow Top, HalfRow Bottom, string Pile = "hand");

/// <param name="Hidden">The plugin wrote only card counts (co-op honest mode), so there are no cards to price.</param>
/// <param name="DeckKnown">The modifier deck's cards are known, so damage is the deck's average; otherwise it is the printed number.</param>
/// <param name="UnknownCards">Card IDs the rules data doesn't have; they are left out of <paramref name="Cards"/>.</param>
/// <param name="Cards">This round's cards first, then the hand, the discard pile, the cards on the board and the lost pile, each in card ID order.</param>
/// <param name="Yours">The character is yours for the advice; false for an ally's, whose cards are listed when all hands are shared.</param>
public sealed record CharacterCards(string Id, string Name, bool Hidden, bool DeckKnown, int UnknownCards, ImmutableArray<CardRow> Cards, bool Yours = true);

/// <param name="Availability"><c>ok</c>; <c>no-live</c>; or the rules state that stops it: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
public sealed record CardsTile(string Availability, ImmutableArray<CharacterCards> Characters);

/// <summary>One side of a reviewed moment (docs/phase-4-plan.md §4f): what the advisor said to do, or what was done, as a play the overlay draws like the one F10 shows.</summary>
/// <param name="Cards">The halves in the order played; empty for a long rest.</param>
/// <param name="Lead">The card the character acts at, for a choice of cards; null for a turn.</param>
/// <param name="Rest"><c>long</c> or <c>short</c> for a rest, otherwise null.</param>
/// <param name="Score">The advisor's score for it, in health.</param>
public sealed record ReviewPlay(string Title, ImmutableArray<AdviceCard> Cards, AdviceLead? Lead, string? Rest, double Score);

/// <param name="Kind"><c>choice</c> (the cards taken into the round, or a rest) or <c>turn</c>.</param>
/// <param name="Verdict"><c>same</c> (within the tolerance), <c>advice</c> (the advice scored higher), <c>yours</c> (what was played scored higher) or <c>unweighed</c> (the advisor never weighed what was played).</param>
/// <param name="Gap">The advice's score less what was played's, in health; 0 when <c>unweighed</c>.</param>
/// <param name="Rank">Where the advisor ranked what was played, 1 being the best; 0 when <c>unweighed</c>.</param>
/// <param name="Of">How many choices or turns the advisor ranked.</param>
/// <param name="Played">Null when <c>unweighed</c>: the play is then only said to be one the advisor did not rank.</param>
/// <param name="Predicted">What the play was expected to do (the advisor's own figures); null when <c>unweighed</c>, or a long rest.</param>
/// <param name="Actual">What the character did from its turn to the end of the round; null when it had no turn. Actual less predicted is luck plus the model's error, so it does not decide the verdict.</param>
public sealed record ReviewRow(
    int Round,
    string ClassId,
    string Name,
    string Kind,
    string Verdict,
    double Gap,
    int Rank,
    int Of,
    ReviewPlay Advised,
    ReviewPlay? Played,
    ReviewResults? Predicted = null,
    ReviewResults? Actual = null);

/// <summary>What a turn was expected to do, or did (docs/phase-4-plan.md §4f decision 4): effective damage, kills, health healed, and the damage the party took from the monsters after the turn.</summary>
public sealed record ReviewResults(double Damage, double Kills, double Healing, double Taken);

/// <summary>The scenario so far in one line (docs/phase-4-plan.md §4f decision 5): counts of each verdict and how far ahead the advice was, in health. Not a grade.</summary>
/// <param name="AsAdvised">Moments where what was played scored the same as the best.</param>
/// <param name="Gap">What the advice was ahead by in all, summed over the moments it was ahead.</param>
/// <param name="LargestGap">The biggest gap, and <paramref name="LargestRound"/> its round.</param>
/// <param name="Predicted">What your turns were expected to do, summed over the turns that have both figures; null when none has.</param>
/// <param name="Actual">What those turns did.</param>
public sealed record ReviewLine(
    int Moments,
    int AsAdvised,
    int AdviceBetter,
    int YoursBetter,
    int Unweighed,
    double Gap,
    double LargestGap,
    int LargestRound,
    ReviewResults? Predicted = null,
    ReviewResults? Actual = null);

/// <param name="Availability"><c>ok</c>, or the rules state that stops it: <c>loading</c>, <c>missing</c>, <c>failed</c>.</param>
/// <param name="Rows">Every moment judged so far in the scenario, the latest round first; within a round the characters in order, the choice before the turn.</param>
/// <param name="Line">Null while no moment has been judged.</param>
/// <param name="Pending">Moments the journal has shown that are not judged yet.</param>
public sealed record ReviewTile(string Availability, ImmutableArray<ReviewRow> Rows, ReviewLine? Line, int Pending)
{
    /// <summary>A review with nothing in it.</summary>
    public static ReviewTile None(string availability = "ok") => new(availability, [], null, 0);
}

/// <summary>
/// The figures that belong to the scenario's own goal (docs/phase-4-review-plan.md §4j): one group for each kind of win objective the scenario lists,
/// with a row for each character in it. What a group can say depends on the goal; the tile is generic over that, so a goal gets its columns here.
/// </summary>
/// <param name="Availability"><c>ok</c>; <c>no-live</c> (no live line yet); or <c>no-goal</c> (the live line lists no win objective this tile has figures for, or the journal is from before the plugin wrote objectives).</param>
public sealed record GoalTile(string Availability, ImmutableArray<GoalGroup> Groups)
{
    /// <summary>A tile with nothing in it.</summary>
    public static GoalTile None(string availability = "no-live") => new(availability, []);
}

/// <param name="Kind"><c>reach</c> (get to a hex), <c>kill</c> (every enemy, or the bosses), <c>loot</c> or <c>survive</c> (last until a round).</param>
/// <param name="Title">What the objective asks for, in words.</param>
/// <param name="Note">How far the objective has got, or what the figures do not cover; null when there is nothing to add.</param>
/// <param name="Rows">One for each character; empty when the group has nothing to say yet (a goal not revealed).</param>
public sealed record GoalGroup(string Kind, string Title, string? Note, ImmutableArray<GoalColumn> Columns, ImmutableArray<GoalRow> Rows);

/// <param name="Key">Stable within a kind, e.g. <c>gained</c>.</param>
/// <param name="Unit"><c>count</c>, <c>signed</c> (a count that can be below zero, drawn with its sign), <c>percent</c> (a fraction from 0 to 1) or <c>round</c> (a round number, shown as "round 3").</param>
public sealed record GoalColumn(string Key, string Label, string Unit);

/// <param name="Cells">In the order of the group's columns; null is "not known" or "never", drawn as a dash.</param>
public sealed record GoalRow(string Id, string Name, bool IsSummon, ImmutableArray<double?> Cells);

/// <summary>
/// The moments of the scenario that made a difference the stats do not show (docs/phase-4-review-plan.md §4k): a heal that kept someone in, a kill
/// that came before a monster acted, a shield or lost cards that kept someone up, an exhaustion, a round that moved the win chance. The size of each
/// is what it changed in the win chance, or in health where the chance has no model.
/// </summary>
/// <param name="Availability"><c>ok</c>; or the rules state that stops the sizing in win chance (<c>loading</c>, <c>missing</c>, <c>failed</c>), when the moments are found and sized in health.</param>
/// <param name="Top">The biggest three, moments sized in win chance before those sized in health.</param>
/// <param name="Newest">The latest moment, when it is from the round under way or the one before; null otherwise.</param>
/// <param name="All">Every moment, in order of round.</param>
/// <param name="Series">The win chance at the start of each round, for the timeline; empty without the rules data.</param>
public sealed record MomentsTile(string Availability, ImmutableArray<MomentRow> Top, MomentRow? Newest, ImmutableArray<MomentRow> All, ImmutableArray<MomentChance> Series)
{
    /// <summary>A tile with nothing in it.</summary>
    public static MomentsTile None(string availability = "ok") => new(availability, [], null, [], []);
}

/// <param name="Kind"><c>kept-in</c>, <c>kill</c>, <c>shield</c>, <c>cards</c>, <c>exhaustion</c> or <c>swing</c>.</param>
/// <param name="Text">The moment in a sentence, with names.</param>
/// <param name="Size">How big it was, in <paramref name="Unit"/>.</param>
/// <param name="Unit"><c>points</c> (of win chance) or <c>health</c>.</param>
/// <param name="ClassId">The character it is credited to (the healer, the killer, the one kept in or exhausted); null for a round swing.</param>
public sealed record MomentRow(string Kind, int Round, string Text, double Size, string Unit, string? ClassId);

/// <param name="Chance">The win chance from 0 to 1 at the start of the round; null when the round's objectives have no model.</param>
public sealed record MomentChance(int Round, double? Chance);

/// <summary>
/// How each character of the party is doing against its own best in this campaign (docs/phase-4-review-plan.md §4l): this scenario's figures so
/// far next to the best of any finished scenario and the best of the same scenario. A record needs an earlier figure to beat.
/// </summary>
/// <param name="Availability"><c>ok</c>, or <c>off</c> (the host was not given a records folder).</param>
/// <param name="CampaignKnown">False when the journal names no campaign (one from before plugin 0.4.0): its scenarios are kept together as "No campaign", apart from every named campaign's.</param>
/// <param name="Played">How many scenarios of this campaign have finished (won or lost) and are in the records.</param>
public sealed record RecordsTile(string Availability, bool CampaignKnown, int Played, ImmutableArray<RecordCharacter> Characters)
{
    /// <summary>A tile with nothing in it.</summary>
    public static RecordsTile None(string availability = "off") => new(availability, false, 0, []);
}

/// <summary>
/// How the party played together (docs/phase-4-play-plan.md §4p): what each character did for the others, and what the journal shows one
/// character may have left another unable to do. It says what was found, not who is at fault.
/// </summary>
/// <param name="Availability"><c>ok</c>.</param>
/// <param name="Party">The party's teamwork, from 0 to 1: how much of the team value of its judged turns the party delivered; null until a turn has been judged.</param>
/// <param name="Judged">How many turns have been judged.</param>
/// <param name="Rows">One for each character, in party order.</param>
/// <param name="Evidence">What the journal shows, in order of round.</param>
/// <param name="Turns">The judged turns, in order of round; empty until some have been judged.</param>
/// <param name="Pending">How many turns are known and not judged yet, while the judging is under way.</param>
public sealed record TeamTile(string Availability, double? Party, int Judged, ImmutableArray<TeamRow> Rows, ImmutableArray<TeamLine> Evidence, ImmutableArray<TeamTurn> Turns, int Pending = 0)
{
    /// <summary>A tile with nothing in it.</summary>
    public static TeamTile None(string availability = "ok") => new(availability, null, 0, [], [], []);
}

/// <param name="Teamwork">The character's own score, from 0 to 1; null while none of its turns has been judged or it has no choice that was the team's.</param>
/// <param name="JudgedTurns">Its turns that have been judged.</param>
/// <param name="SelfishTurns">Of those, the ones that gained its own figures at the team's cost.</param>
/// <param name="HeldBack">How many times the journal shows it may have left an ally unable to do something.</param>
/// <param name="WorstSelfish">The sentence for its costliest selfish turn; null when it has none.</param>
public sealed record TeamRow(string Id, string Name, double? Teamwork, int JudgedTurns, int SelfishTurns, TeamHelped Helped, int HeldBack, string? WorstSelfish);

/// <summary>What a character did for the others, each in its own unit; they are not added together.</summary>
/// <param name="HealingGiven">Health it restored on others.</param>
/// <param name="ShieldAssist">Damage its shields on others absorbed.</param>
/// <param name="DamageAssist">Damage others dealt with its cards.</param>
/// <param name="HealAssist">Healing others did with its cards.</param>
/// <param name="CleanseAssist">Cures others made with its cards.</param>
/// <param name="RecoverAssist">Cards others got back with its cards.</param>
/// <param name="ControlledDamage">Damage the monsters it controlled did to the others' enemies.</param>
/// <param name="KillsBeforeAct">Monsters it killed before they acted.</param>
public sealed record TeamHelped(int HealingGiven, int ShieldAssist, int DamageAssist, int HealAssist, int CleanseAssist, int RecoverAssist, int ControlledDamage, int KillsBeforeAct);

/// <param name="Kind"><c>no-target</c> or <c>element</c>.</param>
/// <param name="Actor">The class id of the character who did it.</param>
/// <param name="Other">The class id of the character who acted later and may have been held back.</param>
/// <param name="Text">The line, with names; it says "may have", because the journal cannot say what a player meant to do.</param>
public sealed record TeamLine(string Kind, int Round, string Actor, string Other, string Text);

/// <param name="Played">The turn that was played, in a few words.</param>
/// <param name="BestForTeam">The turn that was best for the team among those weighed.</param>
/// <param name="Gain">What the turn gave the team above the worst turn weighed, in health.</param>
/// <param name="Cost">What it gave up against the best one, in health.</param>
/// <param name="OwnGain">What it gave the character against the team's best turn, in health; below 0 when it gave less.</param>
/// <param name="AimMatched">The played turn is the one that hit the monsters the journal shows; false when the best turn with its halves stood in.</param>
public sealed record TeamTurn(int Round, string Id, string Name, string Played, string BestForTeam, double Gain, double Cost, bool Selfish, double OwnGain = 0, bool AimMatched = true);

/// <param name="Figures">One for each stat in the order the page lists them (<c>RecordStat.All</c>).</param>
public sealed record RecordCharacter(string ClassId, string Name, ImmutableArray<RecordFigure> Figures);

/// <param name="Stat">The stat's name: <c>damage</c>, <c>kills</c>, <c>killsBeforeAct</c>, <c>biggestHit</c>, <c>damageInRound</c>, <c>healing</c>, <c>shielded</c>, <c>assists</c>, <c>conditionDamage</c>, <c>damageTaken</c> or <c>xp</c>.</param>
/// <param name="Now">This scenario's figure so far (a scenario carried on after a restart includes its earlier part).</param>
/// <param name="Best">The best figure of any finished scenario of the campaign; null when the character has none.</param>
/// <param name="BestScenario">The scenario that figure was set in; null with <paramref name="Best"/>.</param>
/// <param name="BestHere">The best figure of an earlier finish of this same scenario; null when there is none.</param>
/// <param name="IsNew"><paramref name="Now"/> beats <paramref name="Best"/> (so there was one to beat).</param>
public sealed record RecordFigure(string Stat, int Now, int? Best, string? BestScenario, int? BestHere, bool IsNew);
