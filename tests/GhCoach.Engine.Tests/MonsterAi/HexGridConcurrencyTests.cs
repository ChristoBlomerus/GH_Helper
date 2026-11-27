using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// One grid is asked by several threads at once when the advisor weighs the pairs of a hand (docs/phase-3-plan.md, P3-M5). Its distances,
/// ranges and lines of sight are worked out the first time they are asked and kept, so threads meet while those are filled in.
/// </summary>
public sealed class HexGridConcurrencyTests
{
    private const int Side = 20;
    private const int Threads = 16;
    private const int Rounds = 6;
    private const int SightStep = 7;
    private const int Range = 3;

    private static HexGrid Open() =>
        new(Side, Side, Enumerable.Range(0, Side * Side).Select(_ => new bool[6]).ToArray(), Enumerable.Repeat(' ', Side * Side).ToArray());

    /// <summary>Everything the grid keeps for a hex: its distances, the hexes in range, and which of a sample of hexes it sees, under both rules.</summary>
    private static string Answers(HexGrid grid, int hex) =>
        string.Join(
            '|',
            string.Join(',', grid.ProximityDistances(hex)),
            string.Join(',', grid.LocationsWithinRange(hex, Range)),
            string.Join(',', Enumerable.Range(0, Side * Side).Where(other => other % SightStep == 0).Select(other => $"{grid.HasSight(hex, other, true)}{grid.HasSight(hex, other, false)}")));

    [Fact]
    public void Threads_asking_one_grid_at_once_get_the_answers_one_thread_gets()
    {
        var hexes = Enumerable.Range(0, Side * Side).ToArray();
        var expected = hexes.Select(hex => Answers(Open(), hex)).ToArray();

        for (var round = 0; round < Rounds; round++)
        {
            var shared = Open();
            var actual = new string[hexes.Length];

            Parallel.For(0, hexes.Length, new ParallelOptions { MaxDegreeOfParallelism = Threads }, hex => actual[hex] = Answers(shared, hex));

            Assert.Equal(expected, actual);
        }
    }
}
