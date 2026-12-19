using System.Diagnostics;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Every class's cards, not only those of the classes in your journals (docs/phase-4-plan.md §4d D7): each half of each card is played on a
/// small fixed board through <see cref="LegalPlays"/> and <see cref="PlayValues"/>, and priced as the Cards tile prices it. The test says,
/// for each class, which effects are left out of the price ("not priced") and which cards fail to read at all. The list orders §4g's work.
/// </summary>
public sealed class AllClassesAuditTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    /// <summary>The most plays of one half that are priced: enough to meet every kind of play, not every aim of an area.</summary>
    private const int MostPlaysPriced = 40;

    private const int HandForPricing = 5;

    /// <summary>Three rows of nine hexes: room to move, to place a summon and to stand in a line.</summary>
    private static readonly BoardMap Map = BoardSketch.Map(".........", ".........", ".........");

    private sealed record Failure(string ClassId, int CardId, string Half, string Reason);

    private sealed record ClassAudit(string ClassId, int Cards, int Halves, int HalvesWithNoPlay, Dictionary<string, int> NotPriced, List<Failure> Failures);

    /// <summary>The character in the middle of the first row, enemies one and three hexes from it, an ally behind it.</summary>
    private static TurnState Board(string classId) =>
        BoardSketch.State(
            Map,
            BoardSketch.Player(classId, 4, 1),
            BoardSketch.Monster("OozeID", 5, 1),
            BoardSketch.Monster("OozeID", 7, 1),
            BoardSketch.Player("AllyID", 3, 1));

    private static ClassAudit Audit(string classId, IReadOnlyList<AbilityCard> cards)
    {
        var state = Board(classId);
        var notPriced = new Dictionary<string, int>(StringComparer.Ordinal);
        var failures = new List<Failure>();
        var withNoPlay = 0;
        foreach (var card in cards)
        {
            try
            {
                var value = CardValues.Of(card, [], HandForPricing, 0);
                foreach (var type in value.Top.Unpriced.Concat(value.Bottom.Unpriced))
                    notPriced[type] = notPriced.GetValueOrDefault(type) + 1;
            }
            catch (Exception exception)
            {
                failures.Add(new Failure(classId, card.Id, "price", exception.Message));
            }

            foreach (var (name, half) in new[] { ("top", card.Top), ("bottom", card.Bottom) })
            {
                try
                {
                    var effects = CardEffects.Of(half, card.Id);
                    var plays = LegalPlays.Of(state, effects);
                    if (plays.IsEmpty)
                        withNoPlay++;
                    foreach (var play in plays.Take(MostPlaysPriced))
                        PlayValues.Of(state, effects, play, []);
                }
                catch (Exception exception)
                {
                    failures.Add(new Failure(classId, card.Id, name, $"{exception.GetType().Name}: {exception.Message}"));
                }
            }
        }
        return new ClassAudit(classId, cards.Count, cards.Count * 2, withNoPlay, notPriced, failures);
    }

    [Fact]
    public void Every_half_of_every_classs_cards_reads_and_plays_on_a_small_board()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var clock = Stopwatch.StartNew();
        var audits = fixture.Database!.AbilityCards.Values
            .GroupBy(card => card.ClassId, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => Audit(group.Key, [.. group.OrderBy(card => card.Id)]))
            .ToList();

        output.WriteLine($"{audits.Count} classes, {audits.Sum(audit => audit.Cards)} cards, {audits.Sum(audit => audit.Halves)} halves in {clock.Elapsed.TotalSeconds:0.#} s");
        foreach (var audit in audits)
        {
            var left = audit.NotPriced.Count == 0
                ? "nothing left out"
                : string.Join(", ", audit.NotPriced.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => $"{entry.Key} {entry.Value}"));
            output.WriteLine($"{audit.ClassId}: {audit.Cards} cards, {audit.HalvesWithNoPlay} halves with no play on this board, {audit.Failures.Count} failures; not priced: {left}");
        }

        output.WriteLine("Not priced, over every class:");
        foreach (var entry in audits.SelectMany(audit => audit.NotPriced).GroupBy(entry => entry.Key, StringComparer.Ordinal).Select(group => (Type: group.Key, Count: group.Sum(one => one.Value), Classes: group.Count())).OrderByDescending(entry => entry.Count))
            output.WriteLine($"  {entry.Type}: {entry.Count} halves in {entry.Classes} classes");

        var failures = audits.SelectMany(audit => audit.Failures).ToList();
        foreach (var failure in failures.Take(40))
            output.WriteLine($"FAILED {failure.ClassId} card {failure.CardId} {failure.Half}: {failure.Reason}");
        Assert.Empty(failures);
    }
}
