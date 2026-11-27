using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// How the conditions a play puts on figures are written into its steps (docs/phase-3-plan.md §3h). The text says what the card does,
/// counted or not, and leaves out what would change nothing: a condition every target is immune to, and one a figure has already, but a
/// curse, which is a card in the monster deck, so each one counts.
/// </summary>
internal static class ConditionText
{
    private static readonly ImmutableDictionary<string, (string Do, string Doing)> Verbs = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        [CardConditions.Poison] = ("poison", "poisoning"),
        [CardConditions.Curse] = ("curse", "cursing"),
        ["Wound"] = ("wound", "wounding"),
        ["Stun"] = ("stun", "stunning"),
        ["Immobilize"] = ("immobilize", "immobilizing"),
        ["Disarm"] = ("disarm", "disarming"),
        ["Muddle"] = ("muddle", "muddling"),
        ["Bless"] = ("bless", "blessing"),
        ["Strengthen"] = ("strengthen", "strengthening"),
        ["Invisible"] = ("hide", "hiding"),
    }.ToImmutableDictionary(StringComparer.Ordinal);

    /// <summary>"curse and muddle": what an ability that is a condition does to its targets.</summary>
    public static string VerbsOf(TargetStep step) =>
        step.Inflicts.IsEmpty
            ? step.Type.ToLowerInvariant()
            : string.Join(" and ", step.Inflicts.Select(condition => Verbs.TryGetValue(condition, out var verb) ? verb.Do : condition.ToLowerInvariant()));

    /// <summary>What follows a target's name when it is immune to any of what the step puts on it.</summary>
    public static string ImmunitiesOf(TurnState state, TargetStep step, int target)
    {
        var immune = step.Inflicts.Where(condition => state.ConditionRules.IsImmune(state.Live.Figures[target], condition)).ToList();
        return immune.Count == 0 ? "" : $" (immune to {string.Join(" and ", immune)})";
    }

    /// <summary>", poisoning it": what an attack does to its targets besides the damage.</summary>
    public static string RidersOf(TurnState state, TargetStep attack)
    {
        var doing = attack.Inflicts
            .Where(condition => attack.Targets.Any(target => Takes(state, target, condition)))
            .Select(condition => Verbs.TryGetValue(condition, out var verb) ? verb.Doing : $"adding {condition}")
            .ToList();
        return doing.Count == 0 ? "" : $", {string.Join(" and ", doing)} {(attack.Targets.Length == 1 ? "it" : "them")}";
    }

    /// <summary>" (poisons …)": whom of its own side an attack poisons who is not poisoned yet.</summary>
    /// <param name="nameOf">How a figure is named in a step.</param>
    public static string FriendsOf(TurnState state, TargetStep attack, Func<int, string> nameOf)
    {
        var poisoned = attack.PoisonsFriends.Where(friend => !state.IsPoisoned(friend)).Select(nameOf).ToList();
        return poisoned.Count == 0 ? "" : $" (poisons {string.Join(" and ", poisoned)})";
    }

    /// <summary>"immobilizing and muddling": what a play did to a monster, as a saving names it.</summary>
    public static string Doing(IEnumerable<string> conditions) =>
        string.Join(" and ", conditions.Select(condition => Verbs.TryGetValue(condition, out var verb) ? verb.Doing : $"adding {condition}"));

    private static bool Takes(TurnState state, int target, string condition) =>
        !state.ConditionRules.IsImmune(state.Live.Figures[target], condition)
        && (condition == CardConditions.Curse || !state.HasCondition(target, condition));
}
