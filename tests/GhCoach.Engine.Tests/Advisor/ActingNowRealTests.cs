using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Who is acting, read on every turn of your saved journals (docs/phase-3-plan.md, P3-M6). At the first action selection of a turn, which is
/// when the key would be pressed, with only the events before it, <see cref="ActingNow"/> says who is acting. The truth is whose chosen
/// cards were played by the end of the turn. A character it cannot name yet is "not known", which is allowed; a wrong name is not.
/// Skipped unless GHCOACH_JOURNAL_DIR is set, like the other real tests.
/// </summary>
public sealed class ActingNowRealTests(ITestOutputHelper output)
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string TurnStartPhase = "StartTurn";
    private const string SelectionPhase = "ActionSelection";
    private const string TurnEndPhase = "EndTurn";

    private enum Verdict
    {
        CharacterRight,
        OtherRight,
        CharacterNotKnown,
        OtherNotKnown,
        Wrong,
    }

    private sealed record Turn(string Journal, int Index, string? Truth, ActingActor Said, Verdict Verdict, bool MonstersHaveGuids);

    private static string SavedJournals()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    [Fact]
    public void The_acting_figure_is_never_named_wrongly_on_a_recorded_turn()
    {
        var turns = new List<Turn>();
        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
            turns.AddRange(TurnsOf(Path.GetFileName(journal), JournalReader.Read(File.ReadLines(journal)).Events));
        Assert.SkipWhen(turns.Count == 0, "None of the saved journals has a turn.");

        var counts = turns.GroupBy(turn => turn.Verdict).ToDictionary(group => group.Key, group => group.Count());
        int Count(Verdict verdict) => counts.GetValueOrDefault(verdict);
        output.WriteLine($"{turns.Count} turns: a character named rightly in {Count(Verdict.CharacterRight)}, a monster or summon named rightly in {Count(Verdict.OtherRight)}, ");
        output.WriteLine($"  not known on a character's turn in {Count(Verdict.CharacterNotKnown)} (the first turn of a character that has not acted yet), not known on another turn in {Count(Verdict.OtherNotKnown)}, wrong in {Count(Verdict.Wrong)}");
        var unknownOther = turns.Where(turn => turn.Verdict == Verdict.OtherNotKnown).ToList();
        output.WriteLine($"  of the {unknownOther.Count} not known on another turn, the live line had monster guids in {unknownOther.Count(turn => turn.MonstersHaveGuids)} and none in {unknownOther.Count(turn => !turn.MonstersHaveGuids)}");
        foreach (var journal in turns.GroupBy(turn => turn.Journal))
            output.WriteLine($"  {journal.Key}: {string.Join(", ", journal.GroupBy(turn => turn.Verdict).Select(group => $"{group.Key} {group.Count()}"))}");
        foreach (var group in turns.Where(turn => turn.Verdict == Verdict.Wrong).GroupBy(turn => turn.Journal))
            output.WriteLine($"  wrong in {group.Key}: {group.Count()}, first at entry {group.First().Index}: truth {group.First().Truth ?? "no character"}, said {group.First().Said.Kind} {group.First().Said.ClassId}");

        Assert.Equal(0, Count(Verdict.Wrong));
    }

    /// <summary>Each turn: what is said at its first action selection, and who played their cards by its end.</summary>
    private static IEnumerable<Turn> TurnsOf(string journal, ImmutableArray<JournalEvent> entries)
    {
        var started = false;
        (int Index, LiveBoard Board, ImmutableDictionary<string, int> Cards)? open = null;

        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            if (entry.Kind != JournalKind.Live)
                continue;

            if (entry.Phase == TurnStartPhase)
            {
                started = true;
                open = null;
            }
            else if (entry.Phase == SelectionPhase && started && open is null)
            {
                var board = LiveBoard.From(entry);
                open = (index, board, CardsLeft(board));
                started = false;
            }
            else if (entry.Phase == TurnEndPhase && open is { } turn)
            {
                yield return Judge(journal, entries, turn.Index, turn.Board, turn.Cards, LiveBoard.From(entry));
                open = null;
            }
        }
    }

    private static Turn Judge(string journal, ImmutableArray<JournalEvent> entries, int index, LiveBoard board, ImmutableDictionary<string, int> before, LiveBoard after)
    {
        // A turn in which a character's cards were played is that character's. A turn in which none were is a monster's, a summon's or a long rest's,
        // and a long rest is the only one of those a character can have: naming a character that is not resting is wrong, naming anything else cannot be contradicted.
        var played = CardsLeft(after).Where(pair => before.TryGetValue(pair.Key, out var was) && pair.Value < was).Select(pair => pair.Key).ToList();
        // A character can also have a turn without a card from its list: a long rest, a skipped turn, or abilities of its own started during the turn (an item, a persistent bonus).
        var withoutCards = board.Figures.Where(figure => figure.Role == FigureRole.Player && figure.LongResting).Select(figure => figure.ClassId)
            .Concat(StartedDuringTurn(entries, index, board)).ToList();
        var truth = played.Count > 0 ? string.Join('/', played) : null;
        var said = ActingNow.Of(new Prefix(entries, index), board);

        var verdict = (truth, said) switch
        {
            (not null, { Kind: ActorKind.Character, ClassId: { } named }) => played.Contains(named) ? Verdict.CharacterRight : Verdict.Wrong,
            (not null, { Kind: ActorKind.Unknown }) => Verdict.CharacterNotKnown,
            (not null, _) => Verdict.Wrong,
            (null, { Kind: ActorKind.Character, ClassId: { } named }) => withoutCards.Contains(named) ? Verdict.CharacterRight : Verdict.Wrong,
            (null, { Kind: ActorKind.Unknown }) => Verdict.OtherNotKnown,
            (null, _) => Verdict.OtherRight,
        };
        return new Turn(journal, index, truth, said, verdict, board.Figures.Any(figure => figure.Role == FigureRole.Monster && figure.Guid.Length > 0));
    }

    /// <summary>
    /// The characters that start an ability, or end their turn, under the guid the first event after the selection names, for as long as the
    /// game keeps that guid (it moves to the next actor when the turn ends).
    /// </summary>
    private static IEnumerable<string> StartedDuringTurn(ImmutableArray<JournalEvent> entries, int from, LiveBoard board)
    {
        var characters = board.Figures.Where(figure => figure.Role == FigureRole.Player).Select(figure => figure.ClassId).ToHashSet(StringComparer.Ordinal);
        var started = new List<string>();
        string? guid = null;
        for (var index = from; index < entries.Length; index++)
        {
            var entry = entries[index];
            if (entry.Kind != JournalKind.Event || entry.Str("CurrentPhaseActorGuid") is not { Length: > 0 } current)
                continue;
            guid ??= current;
            if (current != guid)
                break;
            if ((entry.Str("AbilitySubType") == "AbilityStart" || entry.Type == "SEventActorEndTurn")
                && entry.Str("ActorType") == "Player"
                && entry.Str("ActorClassID") is { Length: > 0 } classId
                && characters.Contains(classId))
                started.Add(classId);
        }
        return started;
    }

    private static ImmutableDictionary<string, int> CardsLeft(LiveBoard board) =>
        board.Figures.Where(figure => figure.Role == FigureRole.Player).ToImmutableDictionary(figure => figure.ClassId, figure => figure.CardsPlayed.Length);

    /// <summary>The first <paramref name="count"/> entries of a journal, without copying them: what was known before a moment.</summary>
    private sealed class Prefix(IReadOnlyList<JournalEvent> source, int count) : IReadOnlyList<JournalEvent>
    {
        public int Count => count;

        public JournalEvent this[int index] => index < count ? source[index] : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<JournalEvent> GetEnumerator() => source.Take(count).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
