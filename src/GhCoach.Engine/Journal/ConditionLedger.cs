using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>
/// What one applier's Poison or Wound did over a scenario (docs/phase-4-review-plan.md §4i).
/// </summary>
/// <param name="Applier">Who put the condition on; <see cref="ConditionLedger.Unknown"/> when the journal does not say (it began after the application).</param>
/// <param name="Condition"><c>Poison</c> or <c>Wound</c>.</param>
/// <param name="OnHostile">True when it was on monsters (what the party's conditions did); false when it was on the party's side (what the monsters' did).</param>
/// <param name="PutOn">How many times it was put on a figure that did not already carry it from the same applier.</param>
/// <param name="RoundsActive">The rounds it was on a figure, summed over the figures: from the round it was put on to the round it ended, both counted.</param>
/// <param name="Damage">The effective damage it did: a Wound tick, or the part of a hit that Poison added; never more than the health that was left.</param>
/// <param name="Cured">How many times it was taken off (a heal, or a card's remove-conditions) before the figure died.</param>
public sealed record ConditionRow(ActorKey Applier, string Condition, bool OnHostile, int PutOn, int RoundsActive, int Damage, int Cured)
{
    /// <summary>The damage a round it was active; null before it has been active in any round.</summary>
    public double? PerRound => RoundsActive == 0 ? null : (double)Damage / RoundsActive;
}

/// <summary>The ledger of a scenario: one row per applier, condition and side.</summary>
public sealed record ConditionReport(ImmutableArray<ConditionRow> Rows)
{
    public static ConditionReport Empty { get; } = new([]);

    /// <summary>What the party's Poison and Wound did to monsters.</summary>
    public IEnumerable<ConditionRow> OnMonsters => Rows.Where(row => row.OnHostile);

    /// <summary>What the monsters' Poison and Wound did to the party's side.</summary>
    public IEnumerable<ConditionRow> OnYourSide => Rows.Where(row => !row.OnHostile);
}

/// <summary>
/// A live line and where it stands among the events, so that the ledger can see a condition gone from a figure without any event saying so
/// (a card's remove-conditions logs none).
/// </summary>
/// <param name="EventCount">How many events came before the line.</param>
public sealed record ConditionCheckpoint(int EventCount, JournalEvent Live);

/// <summary>
/// Who put Poison and Wound on whom, for how long, and what each did (docs/phase-4-review-plan.md §4i). It adds nothing to anyone's totals: it
/// breaks down damage that <see cref="ScenarioStats"/> already counts.
/// <list type="bullet">
/// <item><b>An application</b> is an <c>SEventAbilityCondition</c> (<c>ApplyToActor</c>, the condition in <c>AbilityType</c>) paired with the next
/// <c>SEventActor</c> <c>ActorApplyNegativeCondition</c>, which has the target's GUID. One with no such event after it (an immune target) is dropped.
/// A journal from plugin 0.4.0 also lists the target's conditions on that event, which confirms the pairing.</item>
/// <item><b>It ends</b> on a heal that removes it, on the figure's death, or, seen from a live line at a round start, when the line no longer
/// lists it on a figure that is still there.</item>
/// <item><b>Wound damage</b> is each tick's effective part, credited to the tick's attacker (the game's <c>WoundedBy</c>) or, when the tick has
/// none, to whoever last wounded the figure. <b>Poison damage</b> is the part of each hit that Poison added, <c>min(PoisonDamage, the hit's effective
/// part)</c>, credited to whoever last poisoned the figure, not to the attacker.</item>
/// </list>
/// </summary>
public static class ConditionLedger
{
    public const string Poison = "Poison";
    public const string Wound = "Wound";

    private const string Enemy = "Enemy";
    private const string Enemy2 = "Enemy2";
    private const string Player = "Player";
    private const string HeroSummon = "HeroSummon";
    private const string AbilityEventPrefix = "SEventAbility";
    private const string ApplyEvent = "ActorApplyNegativeCondition";
    private const string SelfCause = "Self";

    /// <summary>The applier of a condition the journal has no application for.</summary>
    public static readonly ActorKey Unknown = new("", "Unknown");

    /// <summary>The ledger of a segment: its events, with the live lines at the starts of its rounds.</summary>
    public static ConditionReport From(ScenarioSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var checkpoints = segment.RoundStarts.Select(start => new ConditionCheckpoint(start.EventCount, start.Live));
        return From(segment.Events, checkpoints);
    }

    /// <param name="events">The scenario's events, in order; other kinds of line are ignored.</param>
    /// <param name="checkpoints">Live lines and where they came among the events; none means a removal no event names is never seen.</param>
    public static ConditionReport From(IEnumerable<JournalEvent> events, IEnumerable<ConditionCheckpoint>? checkpoints = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        var replay = new Replay((checkpoints ?? []).OrderBy(checkpoint => checkpoint.EventCount).ToList());
        foreach (var entry in events.Where(e => e.Kind == JournalKind.Event))
            replay.Add(entry);
        return replay.Finish();
    }

    private static bool IsHostile(string? type) => type is Enemy or Enemy2;

    private sealed record Pending(ActorKey Applier, string Condition, string? TargetClass);

    private sealed class Span(ActorKey applier, bool hostile, int startRound)
    {
        public ActorKey Applier { get; } = applier;

        public bool Hostile { get; } = hostile;

        public int StartRound { get; } = startRound;
    }

    private sealed class Totals
    {
        public int PutOn;
        public int Rounds;
        public int Damage;
        public int Cured;
    }

    private sealed class Replay(List<ConditionCheckpoint> checkpoints)
    {
        private readonly Dictionary<(ActorKey Applier, string Condition, bool Hostile), Totals> _rows = [];
        private readonly Dictionary<(string Figure, string Condition), Span> _spans = [];
        private readonly Dictionary<(string Figure, string Condition), ActorKey> _lastApplier = [];

        /// <summary>The GUID a player or hero summon has been seen with, by class, so that a live line (which has none for them) can find their spans.</summary>
        private readonly Dictionary<string, string> _guidByClass = new(StringComparer.Ordinal);

        private Pending? _pending;
        private int _next;
        private int _eventIndex;
        private int _latestRound;

        public void Add(JournalEvent entry)
        {
            while (_next < checkpoints.Count && checkpoints[_next].EventCount <= _eventIndex)
                Check(checkpoints[_next++].Live);
            _eventIndex++;
            _latestRound = Math.Max(_latestRound, entry.Round);
            NoteGuid(entry);

            // Between the condition and the event that carries the target's GUID there are only the ability's own lines.
            var type = entry.Type;
            var isApply = type == "SEventActor" && entry.Str("ActorSubType") == ApplyEvent;
            if (!isApply && type?.StartsWith(AbilityEventPrefix, StringComparison.Ordinal) != true)
                _pending = null;

            switch (type)
            {
                case "SEventAbilityCondition": Application(entry); break;
                case "SEventActor" when isApply: Applied(entry); break;
                case "SEventActorHealed": Healed(entry); break;
                case "SEventActorDamaged": Damaged(entry); break;
            }
        }

        public ConditionReport Finish()
        {
            while (_next < checkpoints.Count)
                Check(checkpoints[_next++].Live);
            foreach (var ((_, condition), span) in _spans.ToList())
                Close(span, condition, _latestRound, cured: false, inclusive: true);
            _spans.Clear();
            return new ConditionReport([.. _rows
                .Where(pair => pair.Value.PutOn > 0 || pair.Value.Damage > 0)
                .OrderBy(pair => pair.Key.Hostile ? 0 : 1)
                .ThenBy(pair => pair.Key.Applier.ClassId, StringComparer.Ordinal)
                .ThenBy(pair => pair.Key.Condition, StringComparer.Ordinal)
                .Select(pair => new ConditionRow(pair.Key.Applier, pair.Key.Condition, pair.Key.Hostile, pair.Value.PutOn, pair.Value.Rounds, pair.Value.Damage, pair.Value.Cured))]);
        }

        private void Application(JournalEvent entry)
        {
            _pending = null;
            if (entry.Str("AbilitySubType") != "ApplyToActor" || entry.Str("AbilityType") is not { } condition || condition is not (Poison or Wound))
                return;
            var applier = KeyOf(entry.Str("ActorClassID"), entry.Str("ActorType")) ?? Unknown;
            _pending = new Pending(applier, condition, entry.Str("ActedOnByClassID"));
        }

        private void Applied(JournalEvent entry)
        {
            if (_pending is not { } pending || entry.Str("ActorClassID") != pending.TargetClass)
                return;
            _pending = null;

            // From plugin 0.4.0 the event lists the target's conditions: the one applied has to be among them.
            if (NamesOf(entry, "NegativeConditions") is { Count: > 0 } names && !names.Contains(pending.Condition, StringComparer.OrdinalIgnoreCase))
                return;

            var figure = FigureOf(entry);
            var key = (figure, pending.Condition);
            if (_spans.TryGetValue(key, out var open))
            {
                if (open.Applier == pending.Applier)
                    return;
                Close(open, pending.Condition, entry.Round, cured: false, inclusive: false);
            }
            var hostile = IsHostile(entry.Str("ActorType"));
            _spans[key] = new Span(pending.Applier, hostile, entry.Round);
            _lastApplier[key] = pending.Applier;
            Row(pending.Applier, pending.Condition, hostile).PutOn++;
        }

        private void Healed(JournalEvent entry)
        {
            var figure = FigureOf(entry);
            if (entry.Bool("PoisonRemoved"))
                End(figure, Poison, entry.Round, cured: true);
            if (entry.Bool("WoundRemoved"))
                End(figure, Wound, entry.Round, cured: true);
        }

        private void Damaged(JournalEvent entry)
        {
            if (entry.Str("CauseOfDamage") == SelfCause)
                return;
            var figure = FigureOf(entry);
            var hostile = IsHostile(entry.Str("ActorType"));
            var taken = Math.Max(0, entry.Int("DamageTaken"));
            var effective = taken - Math.Min(taken, Math.Max(0, -entry.Int("Health")));

            if (entry.Str("CauseOfDamage") == Wound)
            {
                var attacker = KeyOf(entry.Str("ActedOnByClassID"), entry.Str("ActedOnType")) ?? LastApplier(figure, Wound);
                Row(attacker, Wound, hostile).Damage += effective;
            }
            else if (entry.Int("PoisonDamage") > 0)
            {
                Row(LastApplier(figure, Poison), Poison, hostile).Damage += Math.Min(entry.Int("PoisonDamage"), effective);
            }

            if (entry.Has("Health") && entry.Int("Health") <= 0)
            {
                End(figure, Poison, entry.Round, cured: false);
                End(figure, Wound, entry.Round, cured: false);
            }
        }

        /// <summary>A live line at a round start: a condition that has been on a figure since an earlier round and is no longer listed is gone.</summary>
        private void Check(JournalEvent live)
        {
            if (_spans.Count == 0)
                return;
            foreach (var figure in LiveBoard.From(live).Figures)
            {
                var id = figure.Role == FigureRole.Monster ? figure.Guid : _guidByClass.GetValueOrDefault(figure.ClassId, figure.ClassId);
                if (string.IsNullOrEmpty(id))
                    continue;
                foreach (var condition in new[] { Poison, Wound })
                {
                    if (_spans.TryGetValue((id, condition), out var span) && span.StartRound < live.Round && !figure.Has(condition))
                        End(id, condition, live.Round, cured: true, inclusive: false);
                }
            }
        }

        private void End(string figure, string condition, int round, bool cured, bool inclusive = true)
        {
            if (!_spans.Remove((figure, condition), out var span))
                return;
            Close(span, condition, round, cured, inclusive);
        }

        private void Close(Span span, string condition, int endRound, bool cured, bool inclusive)
        {
            var row = Row(span.Applier, condition, span.Hostile);
            row.Rounds += Math.Max(0, endRound - span.StartRound + (inclusive ? 1 : 0));
            if (cured)
                row.Cured++;
        }

        private ActorKey LastApplier(string figure, string condition) => _lastApplier.GetValueOrDefault((figure, condition), Unknown);

        private Totals Row(ActorKey applier, string condition, bool hostile)
        {
            if (!_rows.TryGetValue((applier, condition, hostile), out var totals))
                _rows[(applier, condition, hostile)] = totals = new Totals();
            return totals;
        }

        private void NoteGuid(JournalEvent entry)
        {
            if (entry.Str("ActorType") is Player or HeroSummon && entry.Str("ActorClassID") is { Length: > 0 } classId && entry.Str("ActorGuid") is { Length: > 0 } guid)
                _guidByClass[classId] = guid;
        }
    }

    /// <summary>A figure by its GUID, or its class when the event has none.</summary>
    private static string FigureOf(JournalEvent entry) =>
        entry.Str("ActorGuid") is { Length: > 0 } guid ? guid : entry.Str("ActorClassID") ?? "";

    private static ActorKey? KeyOf(string? classId, string? type) =>
        string.IsNullOrEmpty(classId) || string.IsNullOrEmpty(type) || type == "Unknown" ? null : new ActorKey(classId, type);

    private static List<string>? NamesOf(JournalEvent entry, string name)
    {
        if (entry.Data.ValueKind != JsonValueKind.Object || !entry.Data.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        return [.. list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? "")];
    }
}
