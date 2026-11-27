using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

public sealed class ScenarioReportTextTests
{
    private static string Damage(string victim, string attacker, int taken, int round) =>
        "{\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"" + victim + "\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"" + attacker +
        "\",\"ActedOnType\":\"Player\",\"DamageTaken\":" + taken + ",\"Round\":" + round + "}}";

    [Fact]
    public void Lists_each_actor_and_the_rounds_with_totals()
    {
        var report = ScenarioStats.From(JournalReader.Read([Damage("Boss", "Axe", 3, 1), Damage("Boss", "Doc", 4, 2)]).Events);

        var text = ScenarioReportText.Format(report);

        Assert.Contains("Axe", text);
        Assert.Contains("Doc", text);
        Assert.Contains("Total damage dealt: 7", text);
        Assert.Contains("Round 1: 3", text);
        Assert.Contains("Round 2: 4", text);
    }

    [Fact]
    public void Reports_effective_damage_and_overkill()
    {
        var line = "{\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"Axe\",\"ActedOnType\":\"Player\",\"DamageTaken\":16,\"Health\":-3,\"Round\":1}}";

        var text = ScenarioReportText.Format(ScenarioStats.From(JournalReader.Read([line]).Events));

        Assert.Contains("Total damage dealt: 16", text);
        Assert.Contains("Effective damage: 13 (overkill 3)", text);
    }

    [Fact]
    public void Says_so_when_nothing_happened()
    {
        var text = ScenarioReportText.Format(ScenarioStats.From([]));

        Assert.Contains("Total damage dealt: 0", text);
        Assert.DoesNotContain("Round ", text);
    }

    [Fact]
    public void Rejects_a_null_report() =>
        Assert.Throws<ArgumentNullException>(() => ScenarioReportText.Format(null!));
}
