using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>One hero summon's own turn as the journal recorded it, with the board before and after.</summary>
/// <param name="Guid">The game's id of the acting summon (<c>CurrentPhaseActorGuid</c>); the live lines have none for summons.</param>
/// <param name="MoveStrength">The move the game reported for the turn, or null when it logged no move.</param>
/// <param name="After">Everyone's tile at the end of the turn; null when the journal ends first.</param>
/// <param name="TargetsHit">Class ids of the figures the summon's attack landed on or missed.</param>
/// <param name="EntriesBefore">How many journal entries come before the turn's first move or attack.</param>
public sealed record RecordedSummonTurn(
    int Round,
    string Guid,
    string ClassId,
    int? MoveStrength,
    LiveBoard Before,
    LiveBoard? After,
    BoardMap? Map,
    ImmutableArray<string> TargetsHit,
    int EntriesBefore);

/// <summary>
/// Finds the summons' own turns in a journal. The game logs them with the actor type <c>HeroSummon</c>, while what a card commands a summon
/// to do is logged as <c>Player</c>. A turn starts at the summon's first move or attack and ends at the next <c>EndTurn</c> phase.
/// </summary>
public static class SummonTurnExtractor
{
    private const string EndTurnPhase = "EndTurn";
    private const string SummonActor = "HeroSummon";
    private const string MoveEvent = "SEventAbilityMove";
    private const string AttackEvent = "SEventAbilityAttack";

    public static IReadOnlyList<RecordedSummonTurn> Extract(IReadOnlyList<JournalEvent> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var turns = new List<RecordedSummonTurn>();
        JournalEvent? lastLive = null;
        JournalEvent? lastMap = null;
        Open? open = null;

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            switch (entry.Kind)
            {
                case JournalKind.Map:
                    lastMap = entry;
                    break;

                case JournalKind.Live:
                    if (open is not null && entry.Phase == EndTurnPhase)
                    {
                        turns.Add(open.Close(entry));
                        open = null;
                    }
                    lastLive = entry;
                    break;

                case JournalKind.Event when IsSummonAbilityStart(entry):
                    var guid = entry.Str("CurrentPhaseActorGuid") ?? "";
                    if (open is not null && open.Guid != guid)
                    {
                        turns.Add(open.Close(null));
                        open = null;
                    }
                    if (open is null && lastLive is not null)
                        open = new Open(entry.Round, guid, entry.Str("ActorClassID") ?? "", lastLive, lastMap, index);
                    if (open is not null && entry.Type == MoveEvent && open.MoveStrength is null)
                        open.MoveStrength = entry.Int("Strength");
                    break;

                case JournalKind.Event when open is not null && entry is { Type: "SEventActorDamaged" } && entry.Str("ActedOnByGUID") == open.Guid && entry.Str("AbilityType") == "Attack":
                    open.TargetsHit.Add(entry.Str("ActorClassID") ?? "");
                    break;
            }
        }

        if (open is not null)
            turns.Add(open.Close(null));
        return turns;
    }

    private static bool IsSummonAbilityStart(JournalEvent entry) =>
        entry.Type is MoveEvent or AttackEvent
        && entry.Str("AbilitySubType") == "AbilityStart"
        && entry.Str("ActorType") == SummonActor;

    private sealed class Open(int round, string guid, string classId, JournalEvent before, JournalEvent? map, int entriesBefore)
    {
        public string Guid { get; } = guid;

        public int? MoveStrength { get; set; }

        public List<string> TargetsHit { get; } = [];

        public RecordedSummonTurn Close(JournalEvent? after) => new(
            round,
            Guid,
            classId,
            MoveStrength,
            LiveBoard.From(before),
            after is null ? null : LiveBoard.From(after),
            map is null ? null : BoardMap.From(map),
            [.. TargetsHit],
            entriesBefore);
    }
}
