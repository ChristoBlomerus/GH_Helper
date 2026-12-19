using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Bonuses;

/// <summary>What the advisor does today with a half whose ability is typed as an attack but is a bonus (docs/phase-4-plan.md §4g): printed, to see.</summary>
public sealed class PersistentAsAttackProbeTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private static readonly BoardMap Map = BoardSketch.Map(".........", ".........", ".........");

    private static TurnState Board(string classId) =>
        BoardSketch.State(
            Map,
            BoardSketch.Player(classId, 4, 1),
            BoardSketch.Monster("OozeID", 5, 1),
            BoardSketch.Monster("OozeID", 7, 1),
            BoardSketch.Player("AllyID", 3, 1));

    [Fact]
    public void Every_ability_with_a_bonus_that_has_a_behaviour_is_listed_by_type_behaviour_and_duration()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var groups = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var card in fixture.Database!.AbilityCards.Values.OrderBy(card => card.Id))
        {
            foreach (var effect in CardEffects.Leaves(CardEffects.Of(card.Top, card.Id).Concat(CardEffects.Of(card.Bottom, card.Id))))
            {
                if (effect.Raw["ActiveBonus"] is not YMapping bonus || SongReader.IsSong(effect))
                    continue;
                var key = $"{effect.Type} | {bonus.Str("Behaviour") ?? "(none)"} | {bonus.Str("Duration")}";
                if (!groups.TryGetValue(key, out var ids))
                    groups[key] = ids = [];
                ids.Add(card.Id);
            }
        }
        foreach (var (key, ids) in groups.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Key, StringComparer.Ordinal))
            output.WriteLine($"{key}: {ids.Count} ({string.Join(", ", ids.Take(8))})");
    }

    [Fact]
    public void The_persistent_attack_bonuses_are_printed_with_the_keys_that_shape_them()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        foreach (var card in fixture.Database!.AbilityCards.Values.OrderBy(card => card.Id))
        {
            foreach (var effect in CardEffects.Leaves(CardEffects.Of(card.Top, card.Id).Concat(CardEffects.Of(card.Bottom, card.Id))))
            {
                if (effect.Raw["ActiveBonus"] is not YMapping bonus || bonus.Str("Behaviour") is not ("BuffAttack" or "BuffMove" or "BuffTarget") || bonus.Str("Duration") != "Persistent")
                    continue;
                var own = string.Join(",", effect.Raw.Entries.Select(entry => entry.Key).Where(key => key is not ("ActiveBonus" or "AnimOverload")));
                var inBonus = string.Join(",", bonus.Entries.Select(entry => entry.Key).Where(key => key is not ("Duration" or "Behaviour")));
                output.WriteLine($"{card.Id} {bonus.Str("Behaviour")} amount {effect.Amount} uses {(bonus["XPTracker"] as YSequence)?.Items.Length ?? 0}: ability [{own}] bonus [{inBonus}]");
            }
        }
    }

    [Fact]
    public void Halves_that_set_up_an_attack_bonus_are_printed_with_what_the_advisor_gives_them()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        foreach (var id in new[] { 26, 40, 58, 69, 88, 103 })
        {
            var card = fixture.Database!.AbilityCards[id];
            var state = Board(card.ClassId);
            foreach (var (name, half) in new[] { ("top", card.Top), ("bottom", card.Bottom) })
            {
                var effects = CardEffects.Of(half, id);
                var bonus = effects.Where(effect => effect.Raw["ActiveBonus"] is not null).ToList();
                if (bonus.Count == 0)
                    continue;
                var plays = LegalPlays.Of(state, effects);
                var best = plays.Select(play => PlayValues.Of(state, effects, play, [])).OrderByDescending(value => value.Damage + value.Healing).FirstOrDefault();
                output.WriteLine($"card {id} {name}: {string.Join(", ", bonus.Select(effect => $"{effect.Type} {effect.Amount} {effect.Duration}"))}; {plays.Length} plays; "
                    + (best is null ? "none" : $"best: damage {best.Damage:0.##}, healing {best.Healing:0.##}, hits {best.Hits.Length}, unpriced [{string.Join(", ", best.Unpriced)}]"));
            }
        }
    }
}
