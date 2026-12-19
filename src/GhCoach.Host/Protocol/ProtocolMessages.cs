using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GhCoach.Host.Protocol;

/// <summary>The protocol version every message carries as <c>v</c>. Bumped only for a breaking change.</summary>
public static class ProtocolVersion
{
    public const int Current = 1;
}

/// <summary>First line the host writes (docs/phase-1-plan.md §3.2).</summary>
public sealed record HelloMessage(int V, string Type, string Host, string Mode);

/// <summary>The answer to a <c>ping</c> command, carrying the same id.</summary>
public sealed record PongMessage(int V, string Type, int Id);

/// <param name="File">The journal file name being followed (no folder).</param>
/// <param name="Lines">Lines read so far, good or bad.</param>
/// <param name="BadLines">Lines that weren't valid journal lines and were skipped.</param>
/// <param name="LagMs">Time from the newest line the plugin stamped to this publish; null when the lines carry no timestamp.</param>
public sealed record JournalStatus(string File, long Lines, long BadLines, long? LagMs);

/// <param name="State"><c>loading</c>, <c>loaded</c>, <c>missing</c> (no export folder) or <c>failed</c>.</param>
/// <param name="Issues">Problems the importer reported while loading.</param>
public sealed record RulesStatus(string State, int Issues);

/// <param name="Code">A stable identifier such as <c>journal-folder-missing</c>.</param>
public sealed record StatusError(string Code, string Message);

/// <summary>Sent once a second: the health of the journal follower and the rules data. <c>Journal</c> is null until a file is open.</summary>
public sealed record StatusMessage(int V, string Type, JournalStatus? Journal, RulesStatus Rules, StatusError? Error);

/// <summary>Sent at most four times a second while something changed. Carries the whole tile state, never a difference.</summary>
public sealed record StateMessage(int V, string Type, long Seq, ScenarioInfo Scenario, TileSet Tiles);

/// <summary>One half of a play (docs/phase-4-plan.md §4e): which card, which half of it, and how it is played. The card is drawn from the <c>catalogue</c>.</summary>
/// <param name="Slot"><c>top</c> or <c>bottom</c>: the half of the card that is played.</param>
/// <param name="Order">1 for the half played first, 2 for the second.</param>
/// <param name="IsDefault">The default attack 2 or move 2 is played in the slot instead of the card's own half.</param>
/// <param name="Loses">The card goes to the lost pile for this half.</param>
/// <param name="Item">The item that lets the half be played besides the turn's two; null for a half of the turn's own.</param>
public sealed record AdviceCard(int CardId, string Slot, int Order, bool IsDefault, bool Loses, string? Item);

/// <summary>The card whose initiative the character acts at.</summary>
public sealed record AdviceLead(int CardId, int Initiative);

/// <summary>One suggested play (docs/phase-3-plan.md, P3-M6): the cards, what it does and costs, and a templated sentence on why it ranks where it does.</summary>
/// <param name="Title">The cards and halves in the order they are played.</param>
/// <param name="Steps">One line for each half, and for each summon it commands.</param>
/// <param name="DamageTaken">The damage the party is still expected to take from the monsters after the play, less the shields it gives.</param>
/// <param name="NextRound">
/// What the play does for the round after this one, in health: what a monster it may kill would no longer do, and the songs it leaves up
/// against the songs it started with. Negative when it gives up more than it gains; 0 when nothing was priced.
/// </param>
/// <param name="StaminaTurns">Card-playing turns the play's lost cards take away; 0 when every card is discarded.</param>
/// <param name="Score">Health traded: damage and healing, less the damage still to take, plus <paramref name="NextRound"/>. It is what ranks the plays.</param>
/// <param name="Progress">The hexes the play brings the character nearer a goal hex, the door or loot; 0 when it heads nowhere.</param>
/// <param name="OpensDoor">The play opens a door with the whole party at it.</param>
/// <param name="Cards">The halves of the play in the order they are played; none for a long rest, and for a short rest those of the pair after it.</param>
/// <param name="Lead">The card the character leads with and the initiative it acts at; null for a long rest or the second half of a turn.</param>
/// <param name="Rest"><c>long</c> or <c>short</c> when the play is a rest; null otherwise.</param>
public sealed record AdvicePlay(
    string Title,
    IReadOnlyList<string> Steps,
    double Damage,
    double Kills,
    double Healing,
    double DamageTaken,
    double NextRound,
    int StaminaTurns,
    double Score,
    string Why,
    int Progress = 0,
    bool OpensDoor = false,
    IReadOnlyList<AdviceCard>? Cards = null,
    AdviceLead? Lead = null,
    string? Rest = null);

/// <param name="Mode"><c>selection</c> (which two cards to take) or <c>turn</c> (how to play the two taken).</param>
/// <param name="Unavailable">Why there are no plays; null when there are some.</param>
/// <param name="Weighed">How many turns or pairs were weighed before the time ran out.</param>
/// <param name="Possible">How many the cards allow.</param>
/// <param name="Complete">False when the time ran out first: the best play may be one that was not weighed.</param>
/// <param name="NotPriced">Effects the plays leave out of their price (conditions, summons…): a play that gives these up looks better than it is.</param>
public sealed record AdviceCharacter(
    string ClassId,
    string Name,
    string Mode,
    string? Unavailable,
    int Weighed,
    int Possible,
    bool Complete,
    IReadOnlyList<string> NotPriced,
    IReadOnlyList<AdvicePlay> Plays);

/// <param name="Provisional">The journal did not name who is acting, so this is the advice for each of your characters with cards to play.</param>
/// <param name="Note">What to know about whose advice this is, or why there is none (a monster's turn, a character whose cards are hidden).</param>
/// <param name="Millis">How long the answer took to work out.</param>
public sealed record AdviceBody(
    int Round,
    string? Phase,
    bool Provisional,
    string? Note,
    long Millis,
    IReadOnlyList<AdviceCharacter> Characters,
    bool PlanFollows = false);

/// <summary>
/// The answer to an <c>ask</c> command, sent when it is worked out (seconds later, not at once) and never as part of the state: the tiles are
/// a function of the journal, this is the answer to one question asked at one moment.
/// </summary>
/// <param name="Id">The id of the <c>ask</c> it answers.</param>
/// <param name="Status"><c>answer</c>, or why there is none: <c>busy</c> (another ask is being worked out), <c>no-scenario</c>, <c>rules-loading</c>, <c>rules-missing</c>, <c>rules-failed</c>, <c>failed</c>.</param>
/// <param name="Message">A plain-language reason for every status but <c>answer</c>; null for that one.</param>
/// <param name="Advice">The answer; null unless <paramref name="Status"/> is <c>answer</c>.</param>
public sealed record AdviceMessage(int V, string Type, int Id, string Status, string? Message, AdviceBody? Advice);

/// <summary>One character of the party's plan: the play, its steps, and whether it differs from the character's own best.</summary>
public sealed record PlanCharacter(
    string ClassId,
    string Name,
    bool Changed,
    string Title,
    IReadOnlyList<string> Steps,
    IReadOnlyList<AdviceCard>? Cards = null,
    AdviceLead? Lead = null,
    string? Rest = null,
    bool Ally = false,
    bool Fixed = false);

/// <param name="Mode"><c>selection</c> (the party's cards chosen together) or <c>turn</c> (a turn weighed with the allies' after it).</param>
/// <param name="Summary">What the plan changes and what that gains, in words.</param>
/// <param name="Value">What the round comes to with the plan, in health.</param>
/// <param name="OwnValue">The same with each character's own best.</param>
/// <param name="TimedOut">The time ran out before every candidate was tried.</param>
/// <param name="Characters">In the order they act.</param>
public sealed record PlanBody(
    string Mode,
    string Summary,
    double Value,
    double OwnValue,
    bool TimedOut,
    long Millis,
    IReadOnlyList<PlanCharacter> Characters);

/// <summary>
/// The second answer to an <c>ask</c> (docs/phase-3-party-plan.md §3v), sent after an <see cref="AdviceMessage"/> whose
/// <c>planFollows</c> is true.
/// </summary>
/// <param name="Id">The id of the <c>ask</c> it answers.</param>
/// <param name="Plan">Null when there turned out to be no plan, so that nothing waits for one.</param>
public sealed record PlanMessage(int V, string Type, int Id, PlanBody? Plan);

/// <param name="T"><c>text</c>, <c>icon</c> (a sprite name such as <c>Attack</c>) or <c>amount</c> (a number the card gives, or <c>?</c> when it could not be found).</param>
public sealed record CatalogueSegment(string T, string V);

/// <param name="Pile">Where the card goes when this half is used: <c>discard</c>, <c>lost</c> or <c>permanently-lost</c>.</param>
/// <param name="Persistent">The half stays on the board after it is played.</param>
/// <param name="Round">The half is a bonus for the rest of the round.</param>
/// <param name="Tracker">How many boxes the half's XP tracker has; 0 for none.</param>
/// <param name="Rows">The rows from top to bottom, each a list of segments.</param>
public sealed record CatalogueHalf(string Pile, bool Persistent, bool Round, int Xp, int Tracker, ImmutableArray<ImmutableArray<CatalogueSegment>> Rows);

public sealed record CatalogueCard(int Id, string Name, string Level, int Initiative, CatalogueHalf Top, CatalogueHalf Bottom);

/// <param name="Cards">Every ability card of the class, in card ID order.</param>
public sealed record CatalogueClass(string ClassId, string Name, ImmutableArray<CatalogueCard> Cards);

/// <summary>
/// Every ability card of the party's classes, drawn as data (docs/phase-4-plan.md §4d D5). Sent when the rules have loaded and the party is
/// known, and again when either changes; never part of the state, which stays small and goes out four times a second.
/// </summary>
public sealed record CatalogueMessage(int V, string Type, ImmutableArray<CatalogueClass> Classes);

/// <summary>What the host writes at the end of a scenario segment (docs/phase-1-plan.md §3.1, D6).</summary>
/// <param name="Journal">The journal file name.</param>
public sealed record SessionDump(int V, string Journal, ScenarioInfo Scenario, TileSet Tiles);

/// <summary>Source-generated JSON so the host's output is fixed, camelCase and free of reflection.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HelloMessage))]
[JsonSerializable(typeof(PongMessage))]
[JsonSerializable(typeof(StatusMessage))]
[JsonSerializable(typeof(StateMessage))]
[JsonSerializable(typeof(AdviceMessage))]
[JsonSerializable(typeof(PlanMessage))]
[JsonSerializable(typeof(CatalogueMessage))]
internal sealed partial class ProtocolJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SessionDump))]
internal sealed partial class SessionDumpJson : JsonSerializerContext;
