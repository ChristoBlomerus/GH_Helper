using System.Globalization;

namespace GhCoach.Engine.Evaluators;

/// <summary>Why the win chance is what it is, in three short lines (docs/phase-4-review-plan.md §4h, decision 1).</summary>
/// <param name="Need">The need that decides it and its margin.</param>
/// <param name="Ends">What ends the race first, and for whom.</param>
/// <param name="Change">Which way the chance moved since an earlier round start, and the one input that moved it most; null when it did not move a whole percent or there is no earlier round start.</param>
public sealed record WinWhy(string Need, string Ends, string? Change);

/// <summary>
/// The win chance's reasons, from the figures it rests on (<see cref="WinRace"/>): templates over numbers, no judgement of its own. The change
/// since an earlier round start names the input that moved the chance most, found by putting what each input is now into how it was
/// and working the chance out again.
/// </summary>
public static class WinReasons
{
    /// <summary>The share a chance must have moved by, as the tile shows whole percents.</summary>
    private const double LeastMove = 0.005;

    /// <summary>Below this a figure did not change.</summary>
    private const double Tiny = 1e-9;

    /// <param name="now">The outlook now.</param>
    /// <param name="earlier">The outlook at an earlier round start to compare with; null for none.</param>
    /// <param name="characterName">A character's name from its class id.</param>
    /// <returns>Null when the chance has no race behind it: an unmodelled objective, or a scenario that is over.</returns>
    public static WinWhy? Of(OutlookPoint now, RoundPoint? earlier, OutlookSettings settings, Func<string, string> characterName)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(characterName);
        if (now.Outlook.Chance is null || now.Outlook.Race is not { Hardest: not null } race)
            return null;

        return new WinWhy(NeedLine(now.Outlook, race, settings), EndsLine(race, settings, characterName), earlier is null ? null : ChangeLine(now, earlier, settings, characterName));
    }

    private static string NeedLine(WinOutlook outlook, WinRace race, OutlookSettings settings)
    {
        var need = race.Hardest!;
        switch (need.Kind)
        {
            case NeedKind.Damage:
                var enough = race.End >= settings.NoLimit ? "with nothing to stop it" : $"for about {Num(race.End)} rounds";
                var spare = race.Expected - need.Amount;
                var margin = spare >= 0 ? $"{Whole(spare)} to spare" : $"short by {Whole(-spare)}";
                return $"Needs {Whole(need.Amount)} enemy health; the party deals {Num(outlook.DamagePerRound)} a round {enough}: {Whole(race.Expected)} expected, {margin}";
            case NeedKind.Survive when need.Type is "ActorReachPosition" or "AnyActorReachPosition":
                return $"Needs about {Num(need.Amount)} rounds to walk to the goal; the party lasts about {Num(Lasts(race, need, settings))}";
            case NeedKind.Survive:
                return $"Must last {Num(need.Amount)} more rounds; the party lasts about {Num(Lasts(race, need, settings))}";
            case NeedKind.Done:
                return "The objective is met";
            default:
                return "The objective can no longer be met";
        }
    }

    /// <summary>How long the party lasts for a need that asks it to last: its horizon, or the nearest deadline when the objective holds despite exhaustion.</summary>
    private static double Lasts(WinRace race, WinNeed need, OutlookSettings settings) =>
        Math.Min(Math.Min(need.WinsDespiteExhaustion ? settings.NoLimit : race.PartyHorizon, Math.Min(race.CharactersHorizon, race.Deadline)), settings.NoLimit);

    private static string EndsLine(WinRace race, OutlookSettings settings, Func<string, string> characterName)
    {
        if (race.Deadline < race.PartyHorizon && race.Deadline <= race.CharactersHorizon)
            return $"The round limit comes first ({Num(race.End)} rounds)";
        if (race.CharactersHorizon < race.PartyHorizon)
            return $"Enough characters fall first ({Num(race.End)} rounds)";
        if (race.Characters.IsEmpty)
            return "No character is left to play";

        // The first to run out is when the damage starts to fall; the last is when the race ends.
        var first = race.Characters.MinBy(character => character.Horizon)!;
        var last = race.Characters.MaxBy(character => character.Horizon)!;
        var line = Running(first, characterName);
        return race.Characters.Length > 1 && last.ClassId != first.ClassId ? $"{line}; the race ends with the {characterName(last.ClassId)}'s {Words(last)} ({Num(last.Horizon)} rounds)" : line;
    }

    /// <summary>"Cards run out first for the Sawbones (3.5 rounds)": the character whose horizon is the shortest, and what sets it.</summary>
    private static string Running(RaceCharacter character, Func<string, string> characterName)
    {
        var name = characterName(character.ClassId);
        return character.Limit == LimitKind.Cards
            ? $"Cards run out first for the {name} ({Num(character.Horizon)} rounds)"
            : $"Health runs out first for the {name} ({Num(character.Horizon)} rounds at {Num(character.Loss)} taken a round)";
    }

    private static string Words(RaceCharacter character) => character.Limit == LimitKind.Cards ? "cards" : "health";

    private static string? ChangeLine(OutlookPoint now, RoundPoint earlier, OutlookSettings settings, Func<string, string> characterName)
    {
        if (now.Outlook.Chance is not { } after || earlier.Point.Outlook.Chance is not { } before || now.Party is not { } partyNow || earlier.Point.Party is not { } partyThen)
            return null;
        var move = after - before;
        if (Math.Abs(move) < LeastMove)
            return null;

        // Each input on its own: what it is now, put into how it was.
        var assessmentThen = earlier.Point.Assessment;
        double Effect(PartyOutlook party, ObjectiveAssessment assessment) => (WinChance.Of(party, assessment, settings).Chance ?? before) - before;
        var inputs = new List<(double Effect, string Text)>();

        if (Hardest(earlier.Point) is { } then && Hardest(now) is { } here && then.Kind == here.Kind && then.Kind is NeedKind.Damage or NeedKind.Survive)
        {
            var text = then.Kind == NeedKind.Damage ? "the enemy health to remove" : "the rounds to last";
            inputs.Add((Effect(partyThen, now.Assessment), $"{text} {Moved(then.Amount, here.Amount)}"));
        }

        var thenByClass = partyThen.Characters.ToDictionary(character => character.ClassId);
        var both = partyNow.Characters.Where(character => thenByClass.ContainsKey(character.ClassId)).ToList();
        if (both.Count > 0)
        {
            var rates = partyThen.With([.. partyThen.Characters.Select(character => both.FirstOrDefault(other => other.ClassId == character.ClassId) is { } current ? character with { DamagePerRound = current.DamagePerRound } : character)]);
            inputs.Add((Effect(rates, assessmentThen), $"the party's damage a round {Moved(partyThen.DamagePerRound, partyNow.DamagePerRound)}"));

        }

        // Each character's cards and health on their own, so that the one named is the one that carried the effect.
        PartyOutlook Put(CharacterOutlook changed) => partyThen.With([.. partyThen.Characters.Select(character => character.ClassId == changed.ClassId ? changed : character)]);
        foreach (var current in both)
        {
            var was = thenByClass[current.ClassId];
            var name = characterName(current.ClassId);
            if (Math.Abs(current.CardRounds - was.CardRounds) > Tiny)
                inputs.Add((Effect(Put(WinLevers.Changed(was, settings, cards: current.CardRounds)), assessmentThen), $"the {name}'s cards last {MovedRounds(was.CardRounds, current.CardRounds, settings)}"));
            if (Math.Abs(current.HealthRounds - was.HealthRounds) > Tiny)
                inputs.Add((Effect(Put(WinLevers.Changed(was, settings, health: current.Health, loss: current.Loss)), assessmentThen), $"the {name}'s health lasts {MovedRounds(was.HealthRounds, current.HealthRounds, settings)}"));
        }

        // The reason must have pushed the chance the way it went: an input that pulled against the move cannot be what explains it.
        var agreeing = inputs.Where(input => input.Effect * move > 0).ToList();
        var biggest = agreeing.Count == 0 ? default : agreeing.MaxBy(input => Math.Abs(input.Effect));
        var sign = move > 0 ? "+" : "-";
        var points = Math.Round(Math.Abs(move) * 100).ToString("0", CultureInfo.InvariantCulture);
        var because = biggest.Text is null || Math.Abs(biggest.Effect) < LeastMove / 2 ? "the board changed" : biggest.Text;
        return $"{sign}{points}% since round {earlier.Round}: {because}";
    }

    private static WinNeed? Hardest(OutlookPoint point) => point.Outlook.Race?.Hardest;

    /// <summary>"fell from 56 to 38" or "rose from 2.1 to 3.4": the direction first, so that it reads as a change.</summary>
    private static string Moved(double was, double now) => $"{(now < was ? "fell" : "rose")} from {Num(was)} to {Num(now)}";

    /// <summary>"fell from 8 to 3 rounds", or "rose from 3.4 rounds to no limit" when either end is the no-limit mark (a horizon nothing bounds).</summary>
    private static string MovedRounds(double was, double now, OutlookSettings settings)
    {
        var direction = now < was ? "fell" : "rose";
        if (was < settings.NoLimit && now < settings.NoLimit)
            return $"{direction} from {Num(was)} to {Rounds(now)}";
        return $"{direction} from {(was >= settings.NoLimit ? "no limit" : Rounds(was))} to {(now >= settings.NoLimit ? "no limit" : Rounds(now))}";
    }

    private static string Rounds(double rounds) => $"{Num(rounds)} {(Num(rounds) == "1" ? "round" : "rounds")}";

    private static string Num(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Whole(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);
}
