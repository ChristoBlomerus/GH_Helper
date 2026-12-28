using System.Collections.Immutable;

namespace GhCoach.Engine.Journal;

/// <summary>An attack-modifier draw and the latest live line when it happened, which holds the drawing character's deck (null before the first live line).</summary>
public sealed record ModifierDraw(JournalEvent Attack, JournalEvent? Live);

/// <summary>
/// The first live line of a round and how many game events had happened by then, which marks where the round began in
/// <see cref="ScenarioSegment.Events"/>. The line is the one from card selection when the journal has it, else the round's first live line.
/// </summary>
/// <param name="Map">The latest <c>map</c> line when the round began, so what is worked out for the round start does not depend on when it was asked.</param>
public sealed record RoundStart(int Round, int EventCount, JournalEvent Live, JournalEvent? Map = null);

/// <summary>
/// One scenario within a journal: the events since it began, how far it got, and the latest live line.
/// Only <see cref="ScenarioSegmenter"/> changes it, so a segment handed out earlier keeps growing until it is closed.
/// </summary>
public sealed class ScenarioSegment
{
    private readonly List<JournalEvent> _events = [];
    private readonly List<JournalEvent> _lines = [];
    private readonly List<ModifierDraw> _modifierDraws = [];
    private readonly List<ActiveCardsStamp> _activeCards = [];
    private readonly List<PileStamp> _piles = [];
    private readonly List<RoundStart> _roundStarts = [];
    private readonly RoundAttempts _attempts = new();
    private Mark? _roundOpened;

    /// <summary>How the segment stood when a round's card selection began, which is where a replay of the round goes back to.</summary>
    private sealed record Mark(int Events, int Lines, int ModifierDraws, int ActiveCards, int Piles, JournalEvent? Live, JournalEvent? Map);

    internal ScenarioSegment(int index) => Index = index;

    /// <summary>Where each round began, in round order: what the board looked like at the start of the round, for the win outlook over time.</summary>
    public IReadOnlyList<RoundStart> RoundStarts => _roundStarts;

    private string? _gameResult;
    private string? _pluginResult;

    /// <summary>
    /// How the scenario ended: <c>win</c>, <c>lose</c> or <c>resign</c> (the players quit). The game's own finished event is the source and
    /// wins over the plugin's result line; null when neither is in the journal (still going, or it was cut short).
    /// </summary>
    public string? Result => _gameResult ?? _pluginResult;

    /// <summary>
    /// Which cards were on the board over the scenario, noted each time the set changed (nothing on the board is the starting state). It is
    /// how the stats tell that a persistent card is still out, which no event says.
    /// </summary>
    public IReadOnlyList<ActiveCardsStamp> ActiveCards => _activeCards;

    /// <summary>Every character's discard and lost piles over the scenario, noted each time one changed: how a recovery's cards are found.</summary>
    public IReadOnlyList<PileStamp> Piles => _piles;

    /// <summary>1-based, counted per journal file.</summary>
    public int Index { get; }

    /// <summary>
    /// The game's events in this scenario, in journal order. Phase, snapshot and live lines aren't kept, nor is a try at a round that was then
    /// played again.
    /// </summary>
    public IReadOnlyList<JournalEvent> Events => _events;

    /// <summary>
    /// The lines the card halves are read from (<see cref="Advisor.Recorded.RecordedHalfExtractor"/>): the game's events, the live lines and the
    /// map lines, in journal order, without a try at a round that was then played again. A half's position in the extractor's answer is an
    /// index into this list.
    /// </summary>
    public IReadOnlyList<JournalEvent> Lines => _lines;

    /// <summary>Every attack-modifier draw in this scenario, each with the live line that was current when it was drawn.</summary>
    public IReadOnlyList<ModifierDraw> ModifierDraws => _modifierDraws;

    /// <summary>The round of the first line that had one; 0 until then.</summary>
    public int StartRound { get; private set; }

    /// <summary>The latest round seen; 0 until one is.</summary>
    public int Round { get; private set; }

    /// <summary>Set when the journal began in the middle of this scenario (its first round isn't 1), so totals start there.</summary>
    public int? ResumedAtRound => StartRound > 1 ? StartRound : null;

    /// <summary>The latest phase named by a phase, snapshot or live line.</summary>
    public string? Phase { get; private set; }

    /// <summary>The game said the characters finished the scenario.</summary>
    public bool Finished { get; private set; }

    /// <summary>The latest live line, if any.</summary>
    public JournalEvent? Live { get; private set; }

    /// <summary>The latest <c>map</c> line (the revealed board), if any; the plugin writes a new one when doors open or tiles are revealed.</summary>
    public JournalEvent? Map { get; private set; }

    /// <summary>
    /// Which campaign and scenario this is, from the latest <c>scenario</c> line (plugin 0.4.0); null for a journal from before it. The line
    /// comes right after the phase line that starts the scenario, so it belongs to the segment that line opened.
    /// </summary>
    public ScenarioKey? Scenario { get; private set; }

    /// <summary>The scenario has reached its first card selection, so it is properly under way.</summary>
    internal bool ReachedCardSelection { get; private set; }

    private const string ModifierDrawType = "SEventAttackModifier";
    private const string FinishedType = "SEventActorFinishedScenario";

    private static string? OutcomeOf(string? scenarioResult) => scenarioResult switch
    {
        "Win" => "win",
        "Lose" => "lose",
        "Resign" => "resign",
        _ => null,
    };

    private void NotePiles(JournalEvent live)
    {
        var byClass = PileStamp.PilesIn(live);
        if (byClass.IsEmpty)
            return;
        if (_piles.Count == 0 || !_piles[^1].SameAs(byClass))
            _piles.Add(new PileStamp(_events.Count, live.Round, byClass));
    }

    private void NoteActiveCards(JournalEvent live)
    {
        var cards = ActiveCardsStamp.CardsIn(live);
        var onBoard = _activeCards.Count > 0 ? _activeCards[^1].Cards : ImmutableHashSet<int>.Empty;
        if (!cards.SetEquals(onBoard))
            _activeCards.Add(new ActiveCardsStamp(_events.Count, cards));
    }

    /// <summary>
    /// A round's start is its first live line, until a card-selection line for the same round comes: that is the true start. A journal that
    /// begins mid-round has no selection line for that round, so the first line it has stands.
    /// </summary>
    private void NoteRoundStart(JournalEvent live)
    {
        if (live.Round < 1)
            return;
        var start = new RoundStart(live.Round, _events.Count, live, Map);
        if (_roundStarts.Count == 0 || _roundStarts[^1].Round < live.Round)
            _roundStarts.Add(start);
        else if (_roundStarts[^1].Round == live.Round && _roundStarts[^1].Live.Phase != ScenarioSegmenter.CardSelection && live.Phase == ScenarioSegmenter.CardSelection)
            _roundStarts[^1] = start;
    }

    /// <summary>
    /// Takes the segment back to where the round's card selection began: the game has reloaded the save made then, so what came after did
    /// not happen, and the stats, the monsters' decks and the advice must not count it.
    /// </summary>
    private void GoBackTo(Mark mark, int round)
    {
        _events.RemoveRange(mark.Events, _events.Count - mark.Events);
        _lines.RemoveRange(mark.Lines, _lines.Count - mark.Lines);
        _modifierDraws.RemoveRange(mark.ModifierDraws, _modifierDraws.Count - mark.ModifierDraws);
        _activeCards.RemoveRange(mark.ActiveCards, _activeCards.Count - mark.ActiveCards);
        _piles.RemoveRange(mark.Piles, _piles.Count - mark.Piles);
        _roundStarts.RemoveAll(start => start.Round >= round);
        Live = mark.Live;
        Map = mark.Map;
    }

    internal void Apply(JournalEvent entry)
    {
        switch (_attempts.See(entry))
        {
            case RoundLine.Opens:
                _roundOpened = new Mark(_events.Count, _lines.Count, _modifierDraws.Count, _activeCards.Count, _piles.Count, Live, Map);
                break;
            case RoundLine.PlayedAgain when _roundOpened is { } mark:
                GoBackTo(mark, entry.Round);
                break;
        }

        if (entry.Round >= 1)
        {
            if (StartRound == 0)
                StartRound = entry.Round;
            Round = entry.Round;
        }
        if (entry.Phase is { } phase)
        {
            Phase = phase;
            ReachedCardSelection |= entry.Kind == JournalKind.Phase && phase == ScenarioSegmenter.CardSelection;
        }
        if (entry.Kind is JournalKind.Event or JournalKind.Live or JournalKind.Map)
            _lines.Add(entry);
        switch (entry.Kind)
        {
            case JournalKind.Event:
                _events.Add(entry);
                if (entry.Type == ModifierDrawType)
                    _modifierDraws.Add(new ModifierDraw(entry, Live));
                if (entry.Type == FinishedType)
                {
                    Finished = true;
                    _gameResult = OutcomeOf(entry.Str("ScenarioResult")) ?? _gameResult;
                }
                break;
            case JournalKind.Live:
                Live = entry;
                NoteActiveCards(entry);
                NotePiles(entry);
                NoteRoundStart(entry);
                break;
            case JournalKind.Result:
                if (entry.Str("result") is "win" or "lose")
                {
                    _pluginResult = entry.Str("result");
                    Finished = true;
                }
                break;
            case JournalKind.Map:
                Map = entry;
                break;
            case JournalKind.Scenario:
                Scenario = ScenarioKey.From(entry);
                break;
        }
    }
}

/// <summary>
/// Splits one journal (one game launch) into scenarios, line by line (docs/phase-1-plan.md §4.3). A new scenario starts when the round
/// number drops, when the game announces <c>StartScenarioEffects</c>, or at the next card selection after the last one finished.
/// A start is only believed once the current scenario has reached its first card selection or finished, because one restart shows
/// up as several of those signals within a few lines.
/// </summary>
public sealed class ScenarioSegmenter
{
    internal const string CardSelection = "SelectAbilityCardsOrLongRest";
    private const string ScenarioStart = "StartScenarioEffects";

    private int _index;
    private int _lastRound;

    /// <summary>The scenario the latest line belongs to; null before the first line of a journal.</summary>
    public ScenarioSegment? Current { get; private set; }

    /// <returns>The scenario this line closed, or null if it belongs to the current one.</returns>
    public ScenarioSegment? Add(JournalEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ScenarioSegment? closed = null;
        if (Current is null)
        {
            Current = new ScenarioSegment(++_index);
        }
        else if (StartsNewScenario(entry, Current))
        {
            closed = Current;
            Current = new ScenarioSegment(++_index);
        }

        Current.Apply(entry);
        if (entry.Round >= 1)
            _lastRound = entry.Round;
        return closed;
    }

    /// <summary>A new journal file begins: the current scenario ends and round numbers are no longer compared with the old file's.</summary>
    /// <returns>The scenario that was open, or null if none was.</returns>
    public ScenarioSegment? StartNewJournal()
    {
        var closed = Current;
        Current = null;
        _index = 0;
        _lastRound = 0;
        return closed;
    }

    private bool StartsNewScenario(JournalEvent entry, ScenarioSegment current)
    {
        if (!current.ReachedCardSelection && !current.Finished)
            return false;
        var roundDropped = entry.Round >= 1 && _lastRound > 0 && entry.Round < _lastRound;
        var announced = entry.Kind == JournalKind.Phase && entry.Phase == ScenarioStart;
        var nextSelectionAfterFinish = current.Finished && entry.Kind == JournalKind.Phase && entry.Phase == CardSelection;
        return roundDropped || announced || nextSelectionAfterFinish;
    }
}
