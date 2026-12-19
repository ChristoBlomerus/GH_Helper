using System.Collections.Immutable;
using System.Globalization;

namespace GhCoach.Engine.Evaluators;

/// <summary>What a lever does.</summary>
public enum LeverKind
{
    /// <summary>Killing an enemy: its health off the need, and its share off what the party takes.</summary>
    Kill,

    /// <summary>One more round of cards for the character whose cards run out first.</summary>
    Cards,

    /// <summary>Health for the character whose health ends the race.</summary>
    Heal,

    /// <summary>One less damage taken a round for that character.</summary>
    Shield,

    /// <summary>One more damage a round from a character.</summary>
    Damage,
}

/// <summary>One thing a player could do and what it would add to the win chance (docs/phase-4-review-plan.md §4h, H3).</summary>
/// <param name="Subject">The class of the character or monster it is about.</param>
/// <param name="Gain">The chance it would add, as a share (0.09 is nine percentage points), to whole percents.</param>
/// <param name="Text">The lever in words.</param>
public sealed record WinLever(LeverKind Kind, string Subject, double Gain, string Text);

/// <summary>
/// What would raise the win chance (docs/phase-4-review-plan.md §4h, decision 2): each lever works the chance out again with one input
/// changed (<see cref="WinChance.Of"/> is a pure function over immutable records), and the three that add most are shown. Only things a
/// player can do are levers, and a lever under one percent is hidden.
/// </summary>
public static class WinLevers
{
    /// <summary>The most levers shown.</summary>
    public const int Most = 3;

    /// <summary>The least gain shown: one percent, as the tile shows whole percents.</summary>
    public const double LeastGain = 0.01;

    private const int HealthGiven = 3;
    private const double ShieldGiven = 1;
    private const double DamageGiven = 1;
    private const double CardRoundGiven = 1;
    private const double NoDamage = 1e-9;

    /// <param name="characterName">A character's name from its class id.</param>
    /// <param name="monsterName">A monster's name from its class id.</param>
    public static ImmutableArray<WinLever> Of(OutlookPoint point, OutlookSettings settings, Func<string, string> characterName, Func<string, string> monsterName)
    {
        ArgumentNullException.ThrowIfNull(point);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(characterName);
        ArgumentNullException.ThrowIfNull(monsterName);
        if (point.Party is not { } party || point.Outlook.Chance is not { } now || point.Assessment.Lost || point.Outlook.Race is null)
            return [];

        double GainOf(PartyOutlook changed, ObjectiveAssessment? assessment = null) =>
            (WinChance.Of(changed, assessment ?? point.Assessment, settings).Chance ?? now) - now;
        PartyOutlook With(CharacterOutlook one, CharacterOutlook changed) =>
            party.With([.. party.Characters.Select(character => character.ClassId == one.ClassId ? changed : character)]);

        var levers = new List<WinLever>();
        if (KillOf(point, party, settings, monsterName, GainOf) is { } kill)
            levers.Add(kill);

        // The character whose cards run out first, and the one whose health ends the race.
        if (party.Characters.Where(character => character.Limit == LimitKind.Cards).MinBy(character => character.Horizon) is { } thin)
        {
            levers.Add(new WinLever(LeverKind.Cards, thin.ClassId, GainOf(With(thin, Changed(thin, settings, cards: thin.CardRounds + CardRoundGiven))),
                $"One more round of cards for the {characterName(thin.ClassId)}: a rest in time, or a card fewer lost"));
        }
        if (party.Characters.Where(character => character.Limit == LimitKind.Health).MinBy(character => character.Horizon) is { } frail)
        {
            levers.Add(new WinLever(LeverKind.Heal, frail.ClassId, GainOf(With(frail, Changed(frail, settings, health: frail.Health + HealthGiven))),
                string.Create(CultureInfo.InvariantCulture, $"Heal the {characterName(frail.ClassId)} by {HealthGiven}")));
            levers.Add(new WinLever(LeverKind.Shield, frail.ClassId, GainOf(With(frail, Changed(frail, settings, loss: Math.Max(0, frail.Loss - ShieldGiven)))),
                $"One less damage a round for the {characterName(frail.ClassId)}: a shield"));
        }

        var strongest = party.Characters
            .Select(character => new WinLever(LeverKind.Damage, character.ClassId, GainOf(With(character, Changed(character, settings, damage: character.DamagePerRound + DamageGiven))),
                $"One more damage a round from the {characterName(character.ClassId)}"))
            .MaxBy(lever => lever.Gain);
        if (strongest is not null)
            levers.Add(strongest);

        return
        [
            .. levers
                .Select(lever => lever with { Gain = Math.Round(lever.Gain, 2) })
                .Where(lever => lever.Gain >= LeastGain)
                .OrderByDescending(lever => lever.Gain)
                .ThenBy(lever => lever.Kind)
                .Take(Most),
        ];
    }

    /// <summary>The best kill: each enemy in view, its health off the damage need and its share of the forecast off what the party takes.</summary>
    private static WinLever? KillOf(OutlookPoint point, PartyOutlook party, OutlookSettings settings, Func<string, string> monsterName, Func<PartyOutlook, ObjectiveAssessment?, double> gainOf)
    {
        WinLever? best = null;
        foreach (var monster in point.Enemies.DistinctBy(enemy => (enemy.ClassId, enemy.Health)))
        {
            var (changed, assessment) = KillChange(point, party, settings, monster);
            var gain = gainOf(changed, assessment);
            if (best is null || gain > best.Gain)
                best = new WinLever(LeverKind.Kill, monster.ClassId, gain, string.Create(CultureInfo.InvariantCulture, $"Kill the {monsterName(monster.ClassId)} ({monster.Health} health)"));
        }
        return best;
    }

    /// <summary>The party and objectives as they would be with one enemy dead: its health off the damage need, its share off what each character takes.</summary>
    private static (PartyOutlook Party, ObjectiveAssessment Assessment) KillChange(OutlookPoint point, PartyOutlook party, OutlookSettings settings, LeverMonster monster)
    {
        var assessment = point.Assessment with
        {
            Wins = [.. point.Assessment.Wins.Select(need => need.Kind == NeedKind.Damage ? need with { Amount = Math.Max(0, need.Amount - monster.Health) } : need)],
        };
        var characters = party.Characters
            .Select(character => Changed(character, settings, loss: Math.Max(0, character.Loss - monster.Share.GetValueOrDefault(character.ClassId))))
            .ToImmutableArray();
        return (party.With(characters), assessment);
    }

    /// <summary>What killing <paramref name="monster"/> would add to the win chance at <paramref name="point"/>; null when the point has no chance to change.</summary>
    internal static double? KillGain(OutlookPoint point, LeverMonster monster, OutlookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(point);
        ArgumentNullException.ThrowIfNull(monster);
        if (point.Party is not { } party || point.Outlook.Chance is not { } now || point.Assessment.Lost)
            return null;
        var (changed, assessment) = KillChange(point, party, settings, monster);
        return (WinChance.Of(changed, assessment, settings).Chance ?? now) - now;
    }

    /// <summary>What the chance would lose if <paramref name="classId"/> were exhausted at <paramref name="point"/>; null when it has no chance to change or no such character.</summary>
    internal static double? ExhaustedLoss(OutlookPoint point, string classId, OutlookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(point);
        if (point.Party is not { } party || point.Outlook.Chance is not { } now || point.Assessment.Lost
            || !party.Characters.Any(character => character.ClassId == classId))
            return null;
        var changed = party.With([.. party.Characters.Select(character => character.ClassId == classId ? Changed(character, settings, health: 0) : character)]);
        return now - (WinChance.Of(changed, point.Assessment, settings).Chance ?? now);
    }

    /// <summary>The character as it would be with one input changed: its horizon and what ends it follow from them.</summary>
    internal static CharacterOutlook Changed(CharacterOutlook character, OutlookSettings settings, int? health = null, double? loss = null, double? cards = null, double? damage = null)
    {
        ArgumentNullException.ThrowIfNull(character);
        var hp = health ?? character.Health;
        var net = loss ?? character.Loss;
        var cardRounds = cards ?? character.CardRounds;
        var healthRounds = hp <= 0 ? 0 : net <= NoDamage ? settings.NoLimit : Math.Min(settings.NoLimit, hp / net);
        return character with
        {
            DamagePerRound = damage ?? character.DamagePerRound,
            Health = hp,
            Loss = net,
            CardRounds = cardRounds,
            HealthRounds = healthRounds,
            Horizon = Math.Min(cardRounds, healthRounds),
            Limit = cardRounds <= healthRounds ? LimitKind.Cards : LimitKind.Health,
        };
    }
}
