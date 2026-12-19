using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Party;

/// <summary>A character the party's plan changes: what it does instead of its own best, and when that makes it act.</summary>
/// <param name="Order">"before the Hound", "after the Bandit Guard"; null when it acts on the same side of the monsters.</param>
internal sealed record PlanChange(string Character, string Instead, string Own, string? Order);

/// <summary>The party's plan in words (docs/phase-3-party-plan.md §3v, decision 6).</summary>
internal static class PartyText
{
    public static string AtChoice(IReadOnlyList<PlanChange> changes, double gain, bool timedOut)
    {
        var said = changes.Count == 0
            ? "Each character's own best is also the best together."
            : string.Join(' ', changes.Select(change =>
                  $"The {change.Character} takes {change.Instead} instead of {change.Own}{(change.Order is null ? "." : $", and so acts {change.Order}.")}"))
              + $" Together that is worth {Health(gain)} more than each character's own best.";
        return timedOut ? said + " Time ran out before every pair was tried." : said;
    }

    public static string AtTurn(string? instead, double gain) =>
        instead is null
            ? "With your allies' turns after yours, your best play stays the best."
            : $"With your allies' turns after yours, {instead} does better than the first play: {Health(gain)} more.";

    private static string Health(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>
    /// The monsters a change of lead moves the character across, on most of the draws: "before the Hound" when they acted first under the own
    /// best and do not under the plan's, "after the Hound" the other way round; the one whose draws moved most, or null.
    /// </summary>
    /// <param name="monsterNames">Each monster class on the board with the name the player knows it by.</param>
    public static string? Order(
        int ownInitiative,
        int planInitiative,
        ImmutableArray<ImmutableDictionary<string, int>> draws,
        RulesDatabase rules,
        IReadOnlyDictionary<string, string> monsterNames)
    {
        var crossed = monsterNames
            .Select(monster =>
            {
                var initiatives = draws
                    .Select(draw => draw.TryGetValue(monster.Key, out var card) && rules.MonsterCards.TryGetValue(card, out var known) ? known.Initiative : (int?)null)
                    .OfType<int>()
                    .ToList();
                var own = initiatives.Count(initiative => initiative < ownInitiative);
                var plan = initiatives.Count(initiative => initiative < planInitiative);
                return (Name: monster.Value, Moved: plan - own, OwnFirst: own * 2 > initiatives.Count, PlanFirst: plan * 2 > initiatives.Count);
            })
            .Where(found => found.OwnFirst != found.PlanFirst)
            .OrderByDescending(found => Math.Abs(found.Moved))
            .ThenBy(found => found.Name, StringComparer.Ordinal)
            .FirstOrDefault();
        return crossed.Name is null ? null : $"{(crossed.PlanFirst ? "after" : "before")} the {crossed.Name}";
    }
}
