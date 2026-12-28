using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Recorded;

/// <summary>A moment of a journal at which the characters chose their cards for a round, and what each of them chose.</summary>
/// <param name="Line">The live line of the selection phase: every character's hand, discard and lost piles, and the board.</param>
/// <param name="Board">The same line as a board.</param>
/// <param name="Map">The last map line before the selection (or the first after it, when the journal had none yet); null when the journal has none.</param>
/// <param name="EntriesBefore">How many lines of the journal came before <paramref name="Line"/>: the history the monsters' decks are rebuilt from.</param>
/// <param name="Chosen">The two cards each character who played this round took from their hand, the first being the one whose initiative counts.</param>
/// <param name="Rested">The characters who took a long rest instead.</param>
public sealed record RecordedSelection(
    int Round,
    JournalEvent Line,
    LiveBoard Board,
    BoardMap? Map,
    int EntriesBefore,
    ImmutableDictionary<string, ImmutableArray<int>> Chosen,
    ImmutableArray<string> Rested)
{
    /// <summary>
    /// The characters among <see cref="Chosen"/> whose line says they short rested before choosing (plugin 0.3.0's <c>shortRested</c>): the pair they
    /// took was chosen from the hand and the discard pile together, and one discarded card was lost to it. Empty for a journal that does not say.
    /// </summary>
    public ImmutableArray<string> ShortRested { get; init; } = [];
}

/// <summary>
/// Finds where a journal shows the cards of a round being chosen (docs/phase-3-plan.md, P3-M5). The game writes a live line when the
/// selection phase opens, with the hands and empty piles of cards played this round, and the next live line, at the next phase, has the two
/// cards each character took in that list, or the character resting.
/// </summary>
public static class RecordedSelections
{
    private const string Selecting = "SelectAbilityCardsOrLongRest";
    private const int CardsInATurn = 2;

    public static ImmutableArray<RecordedSelection> Of(IReadOnlyList<JournalEvent> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var selections = ImmutableArray.CreateBuilder<RecordedSelection>();
        BoardMap? map = null;
        Open? open = null;

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            switch (entry.Kind)
            {
                case JournalKind.Map:
                    map = BoardMap.From(entry);
                    open = open is { Map: null } waiting ? waiting with { Map = map } : open;
                    break;

                case JournalKind.Live when entry.Phase == Selecting:
                    // The same selection written again keeps its first line; one of another round replaces a selection nobody finished.
                    if (open is null || open.Line.Round != entry.Round)
                        open = new Open(entry, index, map);
                    break;

                case JournalKind.Live when open is not null:
                    selections.Add(Close(open, entry));
                    open = null;
                    break;
            }
        }
        return selections.ToImmutable();
    }

    private static RecordedSelection Close(Open open, JournalEvent after)
    {
        var chosen = ImmutableDictionary.CreateBuilder<string, ImmutableArray<int>>();
        var rested = ImmutableArray.CreateBuilder<string>();
        var shortRested = ImmutableArray.CreateBuilder<string>();
        foreach (var player in LiveState.From(after).Players)
        {
            if (player.LongResting)
                rested.Add(player.ClassId);
            else if (player.RoundCards.Length >= CardsInATurn)
            {
                chosen[player.ClassId] = [.. player.RoundCards.Take(CardsInATurn)];
                if (player.ShortRested == true)
                    shortRested.Add(player.ClassId);
            }
        }
        return new RecordedSelection(open.Line.Round, open.Line, LiveBoard.From(open.Line), open.Map, open.Index, chosen.ToImmutable(), rested.ToImmutable())
        {
            ShortRested = shortRested.ToImmutable(),
        };
    }

    private sealed record Open(JournalEvent Line, int Index, BoardMap? Map);
}
