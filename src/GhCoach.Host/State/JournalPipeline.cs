using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <param name="File">The journal being read, or null before one opens.</param>
/// <param name="Lines">Lines read from it, good or bad.</param>
/// <param name="BadLines">Lines that weren't valid journal lines (or were too long to keep).</param>
/// <param name="LagMs">The latest measured delay from the plugin's timestamp to a publish; null when the plugin gave none.</param>
public sealed record PipelineStatus(string? File, long Lines, long BadLines, long? LagMs);

/// <summary>
/// Everything between the journal source and the overlay: parses lines, splits them into scenarios, counts, measures lag, and decides
/// when a scenario's file is written (docs/phase-1-plan.md §3.1). The source calls in from its own thread and the publisher asks for the
/// current state from another, so every member takes the same lock.
/// </summary>
public sealed class JournalPipeline(RulesHolder rules, SessionDumper dumper, TimeProvider time, RecordsStore? records = null) : IJournalConsumer
{
    private readonly object _gate = new();
    private readonly ScenarioSegmenter _segmenter = new();
    private readonly List<(string File, ScenarioSegment Segment)> _held = [];

    // Every line of the scenario being read, in order (docs/phase-4-plan.md §4f): the segment keeps only the latest live and map line, and
    // judging a round needs the ones it was played on. Cleared when a scenario or a file ends.
    private readonly List<JournalEvent> _scenarioLines = [];

    private string? _file;
    private long _lines;
    private long _badLines;
    private bool _dirty;
    private int _finishedWrittenFor;
    private long? _oldestUnpublishedTime;
    private long? _lagMs;

    /// <summary>What the review of each scenario has judged so far; <see cref="ReviewService"/> fills it, and every state and session file shows it.</summary>
    public ReviewStore Review { get; } = new();

    /// <summary>The turns judged for the team in each scenario so far; <see cref="TeamService"/> fills it (docs/phase-4-play-plan.md §4p).</summary>
    public TeamStore Team { get; } = new();

    public PipelineStatus Status
    {
        get
        {
            lock (_gate)
                return new PipelineStatus(_file, _lines, _badLines, _lagMs);
        }
    }

    public void FileOpened(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        lock (_gate)
        {
            if (_segmenter.StartNewJournal() is { } closed && _file is not null)
                Write(_file, closed, force: false);
            _file = fileName;
            _scenarioLines.Clear();
            _lines = 0;
            _badLines = 0;
            _finishedWrittenFor = 0;
        }
    }

    public void LinesRead(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        lock (_gate)
        {
            var file = _file ?? throw new InvalidOperationException("FileOpened must come before LinesRead.");
            foreach (var line in lines)
                Ingest(file, line);
            WriteFinishedScenario(file);
            _dirty = true;
        }
    }

    public void LinesDropped(int count)
    {
        lock (_gate)
        {
            _lines += count;
            _badLines += count;
        }
    }

    /// <summary>Asks for the next publish even though no line arrived (the rules finished loading, say).</summary>
    public void MarkDirty()
    {
        lock (_gate)
            _dirty = true;
    }

    /// <summary>The rules data is final: write what was held back, and redraw with names.</summary>
    public void RulesSettled()
    {
        lock (_gate)
        {
            WriteHeld();
            _dirty = true;
        }
    }

    /// <summary>The host is ending: write the open scenario and anything still held, using whatever rules there are.</summary>
    public void Complete()
    {
        lock (_gate)
        {
            if (_file is not null && _segmenter.Current is { } current)
                Write(_file, current, force: true);
            WriteHeld();
        }
    }

    /// <param name="state">The tiles, when something changed since the last call and a scenario exists.</param>
    /// <param name="lagMs">The delay from the oldest new line's timestamp to now, or null when none of the new lines had one.</param>
    public bool TryBuildState(out OverlayState? state, out long? lagMs)
    {
        lock (_gate)
        {
            state = null;
            lagMs = null;
            if (!_dirty || _segmenter.Current is not { } current || IsEmpty(current))
                return false;

            _dirty = false;
            var snapshot = rules.Current;
            state = OverlayStateBuilder.Build(current, snapshot.Database, snapshot.State, Review.Of(_file, current.Index), RecordsInputOf(_file, current), Team.Of(_file, current.Index));
            if (_oldestUnpublishedTime is { } stamped)
            {
                lagMs = Math.Max(0, time.GetUtcNow().ToUnixTimeMilliseconds() - stamped);
                _lagMs = lagMs;
            }
            _oldestUnpublishedTime = null;
            return true;
        }
    }

    /// <summary>
    /// What "what should I do next?" is worked out from (docs/phase-3-plan.md, P3-M6): the current scenario's game events in order, then its
    /// latest map line and its latest live line, which is the board as it stands. A copy, so the pipeline goes on taking lines while the
    /// advisor takes seconds over it.
    /// </summary>
    /// <param name="input">Null when there is no scenario yet or it has no live line.</param>
    public bool TryGetAskInput(out IReadOnlyList<JournalEvent>? input)
    {
        lock (_gate)
        {
            input = null;
            if (_segmenter.Current is not { Live: { } live } current)
                return false;

            var copy = new List<JournalEvent>(current.Events.Count + 2);
            copy.AddRange(current.Events);
            if (current.Map is { } map)
                copy.Add(map);
            copy.Add(live);
            input = copy;
            return true;
        }
    }

    /// <summary>
    /// What the review is worked out from (docs/phase-4-plan.md §4f): every line of the current scenario. A copy, so the pipeline goes on
    /// taking lines while the advisor takes seconds over a round.
    /// </summary>
    /// <param name="input">Null when there is no scenario yet.</param>
    public bool TryGetReviewInput(out ReviewInput? input)
    {
        lock (_gate)
        {
            input = null;
            if (_file is not { } file || _segmenter.Current is not { } current || _scenarioLines.Count == 0)
                return false;
            input = new ReviewInput(file, current.Index, [.. _scenarioLines]);
            return true;
        }
    }

    private void Ingest(string file, string line)
    {
        _lines++;
        if (!JournalReader.TryParseLine(line, out var entry))
        {
            _badLines++;
            return;
        }
        if (entry is null)
            return; // a blank line or a kind this version doesn't know: ignored, as the journal format promises
        if (entry.Time is { } stamped)
            _oldestUnpublishedTime = Math.Min(_oldestUnpublishedTime ?? stamped, stamped);
        if (_segmenter.Add(entry) is { } closed)
        {
            Write(file, closed, force: false);
            _scenarioLines.Clear(); // this line is the first of the next scenario
        }
        _scenarioLines.Add(entry);
    }

    /// <summary>A finished scenario is written as soon as it finishes, then again when it ends, which is the file replay must match.</summary>
    private void WriteFinishedScenario(string file)
    {
        if (_segmenter.Current is { Finished: true } current && _finishedWrittenFor != current.Index)
        {
            Write(file, current, force: false);
            _finishedWrittenFor = current.Index;
        }
    }

    /// <summary>Writes the scenario, or holds it while the rules are still loading so its names and cards are right.</summary>
    private void Write(string file, ScenarioSegment segment, bool force)
    {
        if (IsEmpty(segment))
            return;
        var snapshot = rules.Current;
        if (snapshot.State == RulesState.Loading && !force)
        {
            _held.RemoveAll(held => held.File == file && held.Segment.Index == segment.Index);
            _held.Add((file, segment));
            return;
        }
        _held.RemoveAll(held => held.File == file && held.Segment.Index == segment.Index);
        dumper.Write(file, OverlayStateBuilder.Build(segment, snapshot.Database, snapshot.State, Review.Of(file, segment.Index), RecordsInputOf(file, segment), Team.Of(file, segment.Index)));
        KeepRecords(file, segment, snapshot.Database);
    }

    /// <summary>The campaign's records for the scenario's tile; null when records are off. A journal that names no campaign has the "No campaign" records.</summary>
    private RecordsInput? RecordsInputOf(string? file, ScenarioSegment segment)
    {
        if (records is not { IsOn: true } || file is null)
            return null;
        return new RecordsInput(RecordsBook.AttemptIdOf(file, segment.Index), records.Load(RecordsBook.CampaignOf(segment)));
    }

    /// <summary>Puts the scenario into its campaign's records (docs/phase-4-review-plan.md §4l, L3).</summary>
    private void KeepRecords(string file, ScenarioSegment segment, RulesDatabase? database)
    {
        if (records is not { IsOn: true })
            return;
        RecordsBook.Keep(records, RecordsBook.AttemptIdOf(file, segment.Index), segment, OverlayStateBuilder.RecordFigures(segment, database), time.GetUtcNow().ToUnixTimeSeconds());
    }

    /// <summary>A game launch that never loaded a scenario leaves only the <c>start</c> line: nothing to show or to keep.</summary>
    private static bool IsEmpty(ScenarioSegment segment) => segment.Events.Count == 0 && segment.Live is null && segment.Round == 0 && segment.Phase is null;

    private void WriteHeld()
    {
        var held = _held.ToList();
        _held.Clear();
        foreach (var (file, segment) in held)
            Write(file, segment, force: true);
    }
}
