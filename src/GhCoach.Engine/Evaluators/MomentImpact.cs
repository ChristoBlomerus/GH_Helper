using System.Collections.Immutable;
using GhCoach.Engine.Journal.Moments;

namespace GhCoach.Engine.Evaluators;

/// <summary>
/// How big each key moment was (docs/phase-4-review-plan.md §4k, decision 2). The size is what the moment changed in the win chance, worked out the
/// way §4h's levers are (<see cref="WinChance.Of"/> over the outlook at the start of the round the moment happened in, with one input changed), so
/// moments of different kinds can be ranked together:
/// <list type="bullet">
/// <item>for a character kept in (a heal, a shield, cards lost) or exhausted: the chance as it was, less the chance with that character exhausted;</item>
/// <item>for a kill before a monster acted: what killing a monster like it was worth at that round's start (its health off the damage need, its
/// share off what the party takes), and only when the Threat forecast expected 3 damage or more from it;</item>
/// <item>for a round: the win chance at the start of the next round less the start of this one, when it moved ten points or more (not from the
/// first round start, which has no history to work from, nor with objectives the journal did not list).</item>
/// </list>
/// When the chance has no model the size is in health instead (what was restored, shielded, avoided or expected). A moment shows at 5 points or 5
/// health; an exhaustion always shows.
/// </summary>
public static class MomentImpact
{
    /// <summary>The least size, in points of win chance, that shows.</summary>
    public const double LeastPoints = 5;

    /// <summary>The least size, in health, that shows.</summary>
    public const double LeastHealth = 5;

    /// <summary>How far a round has to move the win chance, in points, to be a moment of its own.</summary>
    public const double SwingPoints = 10;

    /// <summary>The least damage the forecast has to expect of a monster for killing it before it acts to be a moment.</summary>
    public const double LeastExpectedDamage = 3;

    private const double PointsPerShare = 100;
    private const int SizeDigits = 1;

    /// <param name="found">The moments the events showed (<see cref="MomentFinder.Find"/>).</param>
    /// <param name="points">The outlook at the start of each round (<see cref="ScenarioOutlook.RoundPoints"/>); empty without rules data.</param>
    /// <returns>The moments that show, sized, with the round swings, in order of round.</returns>
    public static ImmutableArray<KeyMoment> Size(IEnumerable<KeyMoment> found, ImmutableArray<RoundPoint> points, OutlookSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(found);
        var used = settings ?? OutlookSettings.Default;

        var moments = new List<KeyMoment>();
        foreach (var moment in found)
        {
            if (SizeOf(moment, points, used) is { } sized && Shows(sized))
                moments.Add(sized);
        }
        moments.AddRange(Swings(points));
        return [.. moments.OrderBy(moment => moment.Round).ThenBy(moment => moment.Kind == MomentKind.RoundSwing ? 1 : 0).ThenBy(moment => moment.EventIndex)];
    }

    /// <summary>The biggest moments first, those sized in win chance before those sized in health; the newer of two equal ones first.</summary>
    public static ImmutableArray<KeyMoment> Ranked(IEnumerable<KeyMoment> moments)
    {
        ArgumentNullException.ThrowIfNull(moments);
        return
        [
            .. moments
                .OrderBy(moment => moment.Unit == MomentUnit.Points ? 0 : 1)
                .ThenByDescending(moment => moment.Size)
                .ThenByDescending(moment => moment.Round)
                .ThenByDescending(moment => moment.EventIndex),
        ];
    }

    private static bool Shows(KeyMoment moment) =>
        moment.Kind == MomentKind.Exhaustion
        || moment.Size >= (moment.Unit == MomentUnit.Points ? LeastPoints : LeastHealth);

    private static KeyMoment? SizeOf(KeyMoment moment, ImmutableArray<RoundPoint> points, OutlookSettings settings)
    {
        var point = points.LastOrDefault(candidate => candidate.Round <= moment.Round)?.Point;
        return moment.Kind switch
        {
            MomentKind.RoundSwing => null,
            MomentKind.KillBeforeAct => Kill(moment, point, settings),
            _ => Kept(moment, point, settings),
        };
    }

    /// <summary>A character kept in or exhausted: the chance as it was, less the chance with that character gone.</summary>
    private static KeyMoment Kept(KeyMoment moment, OutlookPoint? point, OutlookSettings settings)
    {
        if (point is not null && moment.Subject is { } subject && WinLevers.ExhaustedLoss(point, subject, settings) is { } loss)
            return moment with { Size = Points(loss), Unit = MomentUnit.Points };
        return moment with { Size = moment.Amount, Unit = MomentUnit.Health };
    }

    private static KeyMoment? Kill(KeyMoment moment, OutlookPoint? point, OutlookSettings settings)
    {
        if (point is null || moment.Subject is not { } monsterClass)
            return null;
        var sameClass = point.Enemies.Where(enemy => enemy.ClassId == monsterClass).ToList();
        if (sameClass.Count == 0)
            return null;

        // The one the hit finished had, at the round's start, at least what the hit took off it: the least such, else the healthiest.
        var left = moment.Health ?? 0;
        var monster = sameClass.Where(enemy => enemy.Health >= left).OrderBy(enemy => enemy.Health).FirstOrDefault() ?? sameClass.MaxBy(enemy => enemy.Health)!;
        var expected = monster.Share.Values.Sum();
        if (expected < LeastExpectedDamage)
            return null;

        var described = moment with { Amount = Math.Round(expected, SizeDigits) };
        return WinLevers.KillGain(point, monster, settings) is { } gain
            ? described with { Size = Points(gain), Unit = MomentUnit.Points }
            : described with { Size = described.Amount, Unit = MomentUnit.Health };
    }

    private static IEnumerable<KeyMoment> Swings(ImmutableArray<RoundPoint> points)
    {
        // The first round start has no round behind it to take a rate from, and a chance made without the objectives assumed a win nobody asked for: neither
        // is a chance to measure a swing from.
        for (var i = 1; i + 1 < points.Length; i++)
        {
            if (!points[i].Point.ObjectivesKnown || !points[i + 1].Point.ObjectivesKnown)
                continue;
            if (points[i].Point.Outlook.Chance is not { } before || points[i + 1].Point.Outlook.Chance is not { } after)
                continue;
            var moved = Math.Abs(Points(after - before));
            if (moved >= SwingPoints)
                yield return new KeyMoment(MomentKind.RoundSwing, points[i].Round, -1, null, null, 0, Size: moved, Unit: MomentUnit.Points, ChanceBefore: before, ChanceAfter: after);
        }
    }

    private static double Points(double share) => Math.Round(share * PointsPerShare, SizeDigits);
}
