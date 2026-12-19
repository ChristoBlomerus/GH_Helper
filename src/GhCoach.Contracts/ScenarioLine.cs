using System;
using System.Collections.Generic;
using System.Globalization;

namespace GhCoach.Contracts;

/// <summary>
/// The journal's <c>scenario</c> line (docs/phase-4-plan.md §4c, decision 5): which campaign and which scenario the lines that follow belong
/// to, written once per scenario. The campaign is the game's <c>RunSessionID</c>, a random key made when the party is created. It names no
/// one. Only named members are read, never <c>PartyName</c>, <c>Name</c> or <c>Owner</c>, and a member that can't be read is left out.
/// </summary>
public static class ScenarioLine
{
    /// <summary>
    /// The campaign the game has open, reached from <c>SaveData.Instance</c> through <c>Global.CurrentAdventureData</c>; null when a link in
    /// that chain is missing (no campaign is open, or the game changed).
    /// </summary>
    public static object? CurrentAdventure(object? saveData) =>
        StateSnapshot.Member(StateSnapshot.Member(saveData, "Global"), "CurrentAdventureData");

    /// <param name="scenarioState">The game's <c>ScenarioState</c>: <c>ID</c> and <c>Level</c> of the scenario being played.</param>
    /// <param name="adventureData">The game's <c>PartyAdventureData</c> (<see cref="CurrentAdventure"/>): <c>RunSessionID</c>, <c>GameMode</c>, <c>Difficulty</c>.</param>
    /// <param name="isOnline">The game's <c>FFSNetwork.IsOnline</c>; null when it can't be read.</param>
    /// <returns>The line, or null when none of its members could be read.</returns>
    public static string? ToJson(object? scenarioState, object? adventureData, bool? isOnline)
    {
        var fields = new List<string>();
        AddText(fields, "campaign", StateSnapshot.Member(adventureData, "RunSessionID"));
        AddText(fields, "mode", StateSnapshot.Member(adventureData, "GameMode")?.ToString());
        AddText(fields, "difficulty", StateSnapshot.Member(adventureData, "Difficulty")?.ToString());
        AddText(fields, "scenario", StateSnapshot.Member(scenarioState, "ID"));
        var level = StateSnapshot.ToInt(StateSnapshot.Member(scenarioState, "Level"), -1);
        if (level >= 0)
            fields.Add("\"level\":" + level.ToString(CultureInfo.InvariantCulture));
        if (isOnline is bool online)
            fields.Add("\"online\":" + StateSnapshot.Flag(online));
        return fields.Count == 0 ? null : "{\"v\":1,\"kind\":\"scenario\"," + string.Join(",", fields) + "}";
    }

    private static void AddText(List<string> fields, string name, object? value)
    {
        if (value is string text && text.Length > 0)
            fields.Add("\"" + name + "\":" + ObjectSnapshot.Quote(text));
    }
}
