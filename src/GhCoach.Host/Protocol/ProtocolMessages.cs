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
    string Why);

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
public sealed record AdviceBody(int Round, string? Phase, bool Provisional, string? Note, long Millis, IReadOnlyList<AdviceCharacter> Characters);

/// <summary>
/// The answer to an <c>ask</c> command, sent when it is worked out (seconds later, not at once) and never as part of the state: the tiles are
/// a function of the journal, this is the answer to one question asked at one moment.
/// </summary>
/// <param name="Id">The id of the <c>ask</c> it answers.</param>
/// <param name="Status"><c>answer</c>, or why there is none: <c>busy</c> (another ask is being worked out), <c>no-scenario</c>, <c>rules-loading</c>, <c>rules-missing</c>, <c>rules-failed</c>, <c>failed</c>.</param>
/// <param name="Message">A plain-language reason for every status but <c>answer</c>; null for that one.</param>
/// <param name="Advice">The answer; null unless <paramref name="Status"/> is <c>answer</c>.</param>
public sealed record AdviceMessage(int V, string Type, int Id, string Status, string? Message, AdviceBody? Advice);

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
internal sealed partial class ProtocolJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SessionDump))]
internal sealed partial class SessionDumpJson : JsonSerializerContext;
