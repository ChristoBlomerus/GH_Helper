using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// The scenario's objectives for the <c>live</c> line (docs/phase-2-m5-plan.md §3.1). Read from <c>CurrentScenarioState.WinObjectives</c> and
/// <c>LoseObjectives</c>, by member name, fields and auto-properties only: the game's <c>GetObjectiveProgress</c> and
/// <c>CheckObjectiveComplete</c> are never called, because the kill objectives write their own state when asked.
/// </summary>
/// <remarks>
/// Honest mode: only objectives the game's objective panel shows (active and not hidden). A kill objective is written as the fraction the
/// panel's bar shows, never as counts: how many monsters there are in all (rooms not yet opened, monsters still to spawn) is not public.
/// An objective that can't be read is left out, and so is any field that can't be.
/// </remarks>
public static class ObjectivesSnapshot
{
    private const int FractionDigits = 3;

    /// <param name="scenarioState">The game's <c>ScenarioState</c>. Null gives null.</param>
    /// <param name="isTileRevealed">Whether the hex at (x, y) is revealed: true, false, or null if unknown. No function (null) withholds every goal hex.</param>
    /// <returns>A JSON array, win objectives first; <c>[]</c> when there are none.</returns>
    public static string? ToJson(object? scenarioState, Func<int, int, bool?>? isTileRevealed = null)
    {
        if (scenarioState == null)
            return null;

        var partySize = StateSnapshot.Items(StateSnapshot.Member(scenarioState, "Players")).Count();
        var objectives = StateSnapshot.Items(StateSnapshot.Member(scenarioState, "WinObjectives"))
            .Concat(StateSnapshot.Items(StateSnapshot.Member(scenarioState, "LoseObjectives")))
            .Select(objective => Write(objective, partySize, isTileRevealed))
            .Where(json => json != null);
        return "[" + string.Join(",", objectives) + "]";
    }

    private static string? Write(object objective, int partySize, Func<int, int, bool?>? isTileRevealed)
    {
        var type = StateSnapshot.Member(objective, "ObjectiveType")?.ToString();
        var result = StateSnapshot.Member(objective, "Result")?.ToString();
        if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(result))
            return null;
        if (!Flag(objective, "IsActive") || Flag(objective, "IsHidden"))
            return null;

        var json = new StringBuilder("{\"type\":").Append(ObjectSnapshot.Quote(type!));
        json.Append(",\"result\":").Append(ObjectSnapshot.Quote(result!.ToLowerInvariant()));
        AppendFlag(json, "complete", Flag(objective, "IsComplete"));
        AppendFlag(json, "unable", Flag(objective, "UnableToComplete"));
        AppendFlag(json, "optional", Flag(objective, "IsOptional"));
        AppendFlag(json, "enoughToWinAlone", Flag(objective, "EnoughToWinAlone"));
        AppendFlag(json, "winsDespiteExhaustion", Flag(objective, "WinsDespiteExhaustion"));

        switch (type)
        {
            case "KillAllEnemies":
                AppendFraction(json, objective);
                break;
            case "ReachRound":
                AppendNumber(json, "reachRound", StateSnapshot.ToInt(StateSnapshot.Member(objective, "ReachRoundNumber"), 0));
                AppendFlag(json, "countFromActivation", Flag(objective, "CountFromActivationRound"));
                AppendNumber(json, "roundActivatedOn", StateSnapshot.ToInt(StateSnapshot.Member(objective, "RoundActivatedOn"), 0));
                break;
            case "LootX":
                AppendProgress(json, objective, "CurrentLootedAmount", "LootAmount", partySize);
                break;
            case "DestroyXObjects":
                AppendProgress(json, objective, "CurrentObjectsDestroyed", "DestroyAmount", partySize);
                break;
            case "XCharactersDie":
                AppendProgress(json, objective, "CurrentKills", "KillAmount", partySize);
                break;
            case "ActorReachPosition":
            case "AnyActorReachPosition":
                AppendProgress(json, objective, "CurrentReachedPosition", "ReachPositionAmounts", partySize);
                AppendPositions(json, objective, isTileRevealed);
                break;
        }
        return json.Append('}').ToString();
    }

    /// <summary>
    /// The goal hexes, as the board highlights them: only those on revealed tiles, so a goal in a room not yet opened stays out. A hex the
    /// reveal check can't vouch for is left out too (fail closed).
    /// </summary>
    private static void AppendPositions(StringBuilder json, object objective, Func<int, int, bool?>? isTileRevealed)
    {
        json.Append(",\"positions\":[");
        var written = 0;
        foreach (var tile in StateSnapshot.Items(StateSnapshot.Member(objective, "ActorTargetPositions")))
        {
            var x = StateSnapshot.ToInt(StateSnapshot.Member(tile, "X"), -1);
            var y = StateSnapshot.ToInt(StateSnapshot.Member(tile, "Y"), -1);
            if (x < 0 || y < 0 || !MapSnapshot.Revealed(isTileRevealed, x, y))
                continue;
            if (written++ > 0)
                json.Append(',');
            json.Append('[').Append(x.ToString(CultureInfo.InvariantCulture)).Append(',').Append(y.ToString(CultureInfo.InvariantCulture)).Append(']');
        }
        json.Append(']');
    }

    /// <summary>The share of enemies killed, as the panel's bar shows it; left out until the game has counted, and when it counted none.</summary>
    private static void AppendFraction(StringBuilder json, object objective)
    {
        var counted = StateSnapshot.Member(objective, "CheckedEnemies") as bool?;
        var kills = StateSnapshot.ToInt(StateSnapshot.Member(objective, "CurrentKills"), -1);
        var targets = StateSnapshot.ToInt(StateSnapshot.Member(objective, "ValidTargets"), -1);
        if (counted != true || kills < 0 || targets <= 0)
            return;
        var fraction = Math.Round(Math.Min(1.0, (double)kills / targets), FractionDigits);
        json.Append(",\"fraction\":").Append(fraction.ToString("0.###", CultureInfo.InvariantCulture));
    }

    /// <summary>How far along, and how far it has to go for this party: the target is the list entry for the party's size, as the game indexes it.</summary>
    private static void AppendProgress(StringBuilder json, object objective, string currentMember, string targetListMember, int partySize)
    {
        var current = StateSnapshot.ToInt(StateSnapshot.Member(objective, currentMember), -1);
        if (current >= 0)
            AppendNumber(json, "current", current);

        var targets = StateSnapshot.Items(StateSnapshot.Member(objective, targetListMember)).ToList();
        var index = Math.Max(0, partySize - 1);
        if (index < targets.Count)
            AppendNumber(json, "target", StateSnapshot.ToInt(targets[index], 0));
    }

    private static bool Flag(object source, string member) => StateSnapshot.Member(source, member) as bool? == true;

    private static void AppendFlag(StringBuilder json, string name, bool value) =>
        json.Append(',').Append(ObjectSnapshot.Quote(name)).Append(':').Append(value ? "true" : "false");

    private static void AppendNumber(StringBuilder json, string name, int value) =>
        json.Append(',').Append(ObjectSnapshot.Quote(name)).Append(':').Append(value.ToString(CultureInfo.InvariantCulture));
}
