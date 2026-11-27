using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Recorded;

/// <summary>One character's turn in a round, as the journal recorded it: the halves it played, in order.</summary>
public sealed record RecordedTurn(int Round, string Actor, ImmutableArray<RecordedHalf> Halves)
{
    /// <summary>The first half: the board before it is the board the turn started on.</summary>
    public RecordedHalf Start => Halves[0];
}

/// <summary>Groups the halves <see cref="RecordedHalfExtractor"/> finds into turns: the halves one character plays in a row in one round.</summary>
public static class RecordedTurns
{
    public static ImmutableArray<RecordedTurn> Of(IEnumerable<RecordedHalf> halves)
    {
        ArgumentNullException.ThrowIfNull(halves);

        var turns = ImmutableArray.CreateBuilder<RecordedTurn>();
        var current = new List<RecordedHalf>();
        foreach (var half in halves)
        {
            if (current.Count > 0 && (current[0].Round != half.Round || current[0].Actor != half.Actor))
                Close(turns, current);
            current.Add(half);
        }
        Close(turns, current);
        return turns.ToImmutable();
    }

    private static void Close(ImmutableArray<RecordedTurn>.Builder turns, List<RecordedHalf> current)
    {
        if (current.Count == 0)
            return;
        turns.Add(new RecordedTurn(current[0].Round, current[0].Actor, [.. current]));
        current.Clear();
    }
}
