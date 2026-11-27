using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>One enemy turn as the journal recorded it, with the board before and after.</summary>
/// <param name="Guid">The game's id of the acting monster (<c>CurrentPhaseActorGuid</c>); the live lines have none.</param>
/// <param name="CardId">The monster ability card drawn for the turn.</param>
/// <param name="MoveStrength">The move the game reported for the turn, or null when the card has no move.</param>
/// <param name="Before">Everyone's tile just before the monster acted.</param>
/// <param name="After">Everyone's tile at the end of the turn; null when the journal ends first.</param>
/// <param name="Map">The last <c>map</c> line before the turn; null when the journal has none.</param>
/// <param name="TargetsHit">Class ids of the figures the monster's attack landed on or missed (one entry each, in order).</param>
public sealed record RecordedMonsterTurn(
    int Round,
    string Guid,
    string ClassId,
    int CardId,
    int? MoveStrength,
    LiveBoard Before,
    LiveBoard? After,
    BoardMap? Map,
    ImmutableArray<string> TargetsHit);

/// <summary>Finds the enemy turns in a journal. A turn starts at a monster's first move or attack ability event and ends at the next <c>EndTurn</c> phase.</summary>
public static class MonsterTurnExtractor
{
    private const string EndTurnPhase = "EndTurn";
    private const string EnemyActor = "Enemy";

    public static IReadOnlyList<RecordedMonsterTurn> Extract(IReadOnlyList<JournalEvent> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var turns = new List<RecordedMonsterTurn>();
        JournalEvent? lastLive = null;
        JournalEvent? lastMap = null;
        BoardMap? map = null;
        Open? open = null;
        var chosen = new ChosenCards();

        foreach (var entry in entries)
        {
            switch (entry.Kind)
            {
                case JournalKind.Map:
                    lastMap = entry;
                    map = null;
                    break;

                case JournalKind.Live:
                    if (open is not null && open.After is null && entry.Phase == EndTurnPhase)
                    {
                        open.After = entry;
                        turns.Add(open.Close(Map(lastMap, ref map)));
                        open = null;
                    }
                    lastLive = entry;
                    chosen.Note(LiveBoard.From(entry));
                    break;

                case JournalKind.Event when IsEnemyAbilityStart(entry):
                    var guid = entry.Str("CurrentPhaseActorGuid") ?? "";
                    if (open is not null && open.Guid != guid)
                    {
                        turns.Add(open.Close(Map(lastMap, ref map)));
                        open = null;
                    }
                    if (open is null && lastLive is not null)
                        open = new Open(entry.Round, guid, entry.Str("ActorClassID") ?? "", entry.Int("CardID"), lastLive, chosen.Snapshot());
                    if (open is not null && entry.Type == "SEventAbilityMove" && open.MoveStrength is null)
                        open.MoveStrength = entry.Int("Strength");
                    break;

                case JournalKind.Event when open is not null && entry is { Type: "SEventActorDamaged" } && entry.Str("ActedOnByGUID") == open.Guid && entry.Str("AbilityType") == "Attack":
                    open.TargetsHit.Add(entry.Str("ActorClassID") ?? "");
                    break;
            }
        }

        if (open is not null)
            turns.Add(open.Close(Map(lastMap, ref map)));
        return turns;
    }

    private static bool IsEnemyAbilityStart(JournalEvent entry) =>
        entry.Type is "SEventAbilityMove" or "SEventAbilityAttack"
        && entry.Str("AbilitySubType") == "AbilityStart"
        && entry.Str("ActorType") == EnemyActor
        && entry.Str("CardType") == "MonsterAbility";

    private static BoardMap? Map(JournalEvent? line, ref BoardMap? cached) =>
        line is null ? null : cached ??= BoardMap.From(line);

    /// <summary>
    /// The ability cards each player chose for the current round. A live line lists only the cards still to be played, so once a player has
    /// acted theirs is empty, yet their initiative still decides the monsters' focus. Lists are empty before the selection and full right
    /// after it (checked on a real journal), so the first non-empty list of a round is the whole choice.
    /// </summary>
    private sealed class ChosenCards
    {
        private readonly Dictionary<string, ImmutableArray<int>> _cards = [];
        private int _round = int.MinValue;

        public void Note(LiveBoard live)
        {
            if (live.Round != _round)
            {
                _cards.Clear();
                _round = live.Round;
            }
            foreach (var player in live.Figures.Where(f => f.Role == FigureRole.Player && !f.CardsPlayed.IsEmpty))
                _cards.TryAdd(player.ClassId, player.CardsPlayed);
        }

        public ImmutableDictionary<string, ImmutableArray<int>> Snapshot() => _cards.ToImmutableDictionary();
    }

    private sealed class Open(int round, string guid, string classId, int cardId, JournalEvent before, ImmutableDictionary<string, ImmutableArray<int>> chosen)
    {
        public string Guid { get; } = guid;

        /// <summary>Gives a player whose cards are already played the ones they chose, so their initiative is known.</summary>
        private LiveBoard WithChosenCards(LiveBoard board) => board with
        {
            Figures =
            [
                .. board.Figures.Select(figure =>
                    figure.Role == FigureRole.Player && figure.CardsPlayed.IsEmpty && chosen.TryGetValue(figure.ClassId, out var cards)
                        ? figure with { CardsPlayed = cards }
                        : figure),
            ],
        };

        public int? MoveStrength { get; set; }

        public JournalEvent? After { get; set; }

        public List<string> TargetsHit { get; } = [];

        public RecordedMonsterTurn Close(BoardMap? map) => new(
            round,
            Guid,
            classId,
            cardId,
            MoveStrength,
            WithChosenCards(LiveBoard.From(before)),
            After is null ? null : LiveBoard.From(After),
            map,
            [.. TargetsHit]);
    }
}
