using System.Globalization;
using System.Text;

namespace GhCoach.Engine.Journal;

/// <summary>Plain-text view of a <see cref="ScenarioReport"/>, for the journal CLI and for pasting into notes. Pure: returns a string.</summary>
public static class ScenarioReportText
{
    private static readonly string[] Columns = ["Actor", "Dealt", "Overkill", "Taken", "Self", "Prevented", "HealGiven", "HealSelf", "HealGot", "Attacks", "ModAvg"];

    public static string Format(ScenarioReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var rows = report.Actors.Values
            .OrderByDescending(actor => actor.DamageDealt)
            .ThenBy(actor => actor.Key.ClassId, StringComparer.Ordinal)
            .Select(Row)
            .Prepend(Columns)
            .ToList();
        var widths = Columns.Select((_, i) => rows.Max(row => row[i].Length)).ToArray();

        var text = new StringBuilder();
        foreach (var row in rows)
            text.AppendLine(string.Join("  ", row.Select((cell, i) => i == 0 ? cell.PadRight(widths[i]) : cell.PadLeft(widths[i]))).TrimEnd());
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Total damage dealt: {report.TotalDamageDealt}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Effective damage: {report.TotalEffectiveDamage} (overkill {report.TotalOverkill})");
        foreach (var (round, damage) in report.DamageDealtByRound)
            text.AppendLine(CultureInfo.InvariantCulture, $"Round {round}: {damage}");
        return text.ToString();
    }

    private static string[] Row(ActorStats actor) =>
    [
        $"{actor.Key.ClassId} ({actor.Key.Type})",
        Number(actor.DamageDealt),
        Number(actor.Overkill),
        Number(actor.DamageTaken),
        Number(actor.SelfDamage),
        Number(actor.DamagePrevented),
        Number(actor.HealingGiven),
        Number(actor.HealingSelf),
        Number(actor.HealingReceived),
        Number(actor.Attacks),
        actor.ModifierAverage.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture),
    ];

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
