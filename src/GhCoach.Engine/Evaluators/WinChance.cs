using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Evaluators;

/// <summary>The party's chance of winning and what the number rests on, so the tile can say why (docs/phase-2-m5-plan.md §3.4).</summary>
/// <param name="Chance">0 to 1; null when a required objective has no model, or none is left to estimate.</param>
/// <param name="DamagePerRound"><c>Σ r_c</c>.</param>
/// <param name="RoundsLeft"><c>H_end</c>: rounds until the race ends, whichever of the party, a deadline or fallen characters ends it.</param>
/// <param name="LimitKind"><c>cards</c> or <c>health</c> (a character), <c>characters</c> (enough have fallen) or <c>deadline</c> (a round limit).</param>
/// <param name="LimitedBy">The class of the character that sets a <c>cards</c> or <c>health</c> limit.</param>
/// <param name="DamageNeeded"><c>N</c> of the hardest objective when it is a damage one.</param>
/// <param name="RoundsNeeded">Rounds the damage takes at the party's pace, or null when it can't be done in time.</param>
/// <param name="RoundsToSurvive"><c>L</c> of the hardest objective when it is a survive one.</param>
public sealed record WinOutlook(
    double? Chance,
    double DamagePerRound,
    double RoundsLeft,
    string LimitKind,
    string? LimitedBy,
    double? DamageNeeded,
    double? RoundsNeeded,
    double? RoundsToSurvive)
{
    /// <summary>What the chance rests on, for the reasons and the what-ifs (docs/phase-4-review-plan.md §4h); null for a chance that is not worked out from a race.</summary>
    public WinRace? Race { get; init; }
}

/// <summary>V(s) v1: the damage race. Hand-tuned, explainable, not calibrated.</summary>
public static class WinChance
{
    public static WinOutlook Of(PartyOutlook party, ObjectiveAssessment assessment, OutlookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(assessment);
        ArgumentNullException.ThrowIfNull(settings);

        var race = new Race(party, assessment, settings);
        var chance = race.Judge(out var hardest);
        return race.Describe(chance, hardest);
    }

    /// <summary>The party, when each thing that can end the race arrives, and the chance of each need.</summary>
    private sealed class Race
    {
        private readonly PartyOutlook _party;
        private readonly ObjectiveAssessment _assessment;
        private readonly OutlookSettings _settings;
        private readonly double _fallen;
        private readonly double _deadline;

        public Race(PartyOutlook party, ObjectiveAssessment assessment, OutlookSettings settings)
        {
            _party = party;
            _assessment = assessment;
            _settings = settings;
            _fallen = CharactersHorizon(party, assessment);
            _deadline = assessment.Loses.Where(d => d.Kind == DeadlineKind.Rounds).Select(d => d.Amount).DefaultIfEmpty(double.PositiveInfinity).Min();
        }

        /// <summary>When the race ends for the party: the first of its last character falling, enough falling, or a round limit.</summary>
        private double End => Math.Min(_party.PartyHorizon, Math.Min(_fallen, _deadline));

        /// <summary>The chance of winning; <paramref name="hardest"/> is the need that decides it, or null when none does.</summary>
        public double? Judge(out WinNeed? hardest)
        {
            hardest = null;
            if (_assessment.Lost)
                return 0;

            var wins = _assessment.Wins;
            if (wins.Any(w => !w.Optional && w.Kind == NeedKind.Unmodelled) || wins.All(w => w.Optional))
                return null;

            var alone = wins.Where(w => w.EnoughToWinAlone && w.Kind != NeedKind.Unmodelled).ToList();
            var rest = wins.Where(w => !w.Optional && !w.EnoughToWinAlone).ToList();

            var (restChance, restHardest) = Weakest(rest);
            var (aloneChance, aloneHardest) = Strongest(alone);
            if (aloneChance > restChance)
            {
                hardest = aloneHardest;
                return aloneChance;
            }
            hardest = restHardest;
            return restChance;
        }

        public WinOutlook Describe(double? chance, WinNeed? hardest)
        {
            var (kind, by) = LimitOfRace();
            var damage = hardest is { Kind: NeedKind.Damage } ? hardest.Amount : (double?)null;
            var survive = hardest is { Kind: NeedKind.Survive } ? hardest.Amount : (double?)null;
            // A walk to goal hexes is rounds the scenario still needs, as the damage is (§3s).
            var walk = hardest is { Kind: NeedKind.Survive, Type: "ActorReachPosition" or "AnyActorReachPosition" } ? hardest.Amount : (double?)null;
            return new WinOutlook(chance, _party.DamagePerRound, Math.Min(End, _settings.NoLimit), kind, by, damage, damage is { } n ? RoundsToDeal(n) : walk, survive)
            {
                Race = RaceOf(hardest),
            };
        }

        /// <summary>The figures the chance is made of, as they stand now.</summary>
        private WinRace RaceOf(WinNeed? hardest)
        {
            var end = Math.Min(End, _settings.NoLimit);
            var characters = _party.Characters
                .Select(c => new RaceCharacter(c.ClassId, c.DamagePerRound, c.Horizon, c.CardRounds, c.HealthRounds, c.Loss, c.Taken, c.Limit))
                .ToImmutableArray();
            return new WinRace(
                characters,
                _party.PartyHorizon,
                _fallen,
                _deadline,
                end,
                hardest,
                _party.Characters.Sum(c => c.DamagePerRound * Math.Min(c.Horizon, end)));
        }

        private (double Chance, WinNeed? Need) Weakest(List<WinNeed> needs)
        {
            if (needs.Count == 0)
                return (0, null);
            var best = needs.Select(n => (Chance: ChanceOf(n), Need: n)).MinBy(pair => pair.Chance);
            return (best.Chance, best.Need);
        }

        private (double Chance, WinNeed? Need) Strongest(List<WinNeed> needs)
        {
            if (needs.Count == 0)
                return (0, null);
            var best = needs.Select(n => (Chance: ChanceOf(n), Need: n)).MaxBy(pair => pair.Chance);
            return (best.Chance, best.Need);
        }

        private double ChanceOf(WinNeed need) => need.Kind switch
        {
            NeedKind.Done => 1,
            NeedKind.Damage => DamageChance(need.Amount),
            NeedKind.Survive => SurviveChance(need),
            _ => 0, // Failed (and, never reached, Unmodelled)
        };

        /// <summary><c>P = Φ((μ − N) / sqrt(V + (τN)²))</c>, with each character contributing for as long as it lasts, up to the end of the race.</summary>
        private double DamageChance(double need)
        {
            if (need <= 0)
                return 1;
            if (_party.Characters.IsEmpty)
                return 0;

            var contribution = _party.Characters.Select(c => (c.DamagePerRound, Rounds: Math.Min(c.Horizon, End))).ToList();
            var mean = contribution.Sum(c => c.DamagePerRound * c.Rounds);
            var rate = _party.DamagePerRound;
            var spread = rate <= 0 ? 0 : _party.Variance * contribution.Sum(c => c.DamagePerRound / rate * c.Rounds);
            var doubt = _settings.ModelDoubt * need;
            return Normal.Cdf((mean - need) / Math.Sqrt(spread + doubt * doubt));
        }

        /// <summary>A win that only asks the party to last holds despite exhaustion when the objective says so: only a deadline then ends it.</summary>
        private double SurviveChance(WinNeed need)
        {
            if (need.Amount <= 0)
                return 1;
            if (_party.Characters.IsEmpty && !need.WinsDespiteExhaustion)
                return 0;

            var lasts = Math.Min(need.WinsDespiteExhaustion ? _settings.NoLimit : _party.PartyHorizon, Math.Min(_fallen, _deadline));
            return Normal.Cdf((Math.Min(lasts, _settings.NoLimit) - need.Amount) / (1 + _settings.SurviveSpread * need.Amount));
        }

        /// <summary>The first whole round by which the party's damage, each character stopping when it runs out, covers the need; null if it never does.</summary>
        private double? RoundsToDeal(double need)
        {
            if (need <= 0)
                return 0;
            var last = (int)Math.Ceiling(Math.Min(End, _settings.NoLimit));
            for (var round = 1; round <= last; round++)
            {
                var dealt = _party.Characters.Sum(c => c.DamagePerRound * Math.Min(c.Horizon, Math.Min(End, round)));
                if (dealt >= need)
                    return round;
            }
            return null;
        }

        private (string Kind, string? By) LimitOfRace()
        {
            if (_deadline < _party.PartyHorizon && _deadline <= _fallen)
                return ("deadline", null);
            if (_fallen < _party.PartyHorizon)
                return ("characters", null);

            var longest = _party.Characters.FirstOrDefault(c => c.ClassId == _party.LongestLasting);
            return (longest?.Limit == LimitKind.Cards ? "cards" : "health", longest?.ClassId);
        }

        /// <summary>When enough characters have fallen for a lose objective: the horizon of the X-th character to go, never when there are fewer than X.</summary>
        private static double CharactersHorizon(PartyOutlook party, ObjectiveAssessment assessment)
        {
            var horizons = party.Characters.Select(c => c.Horizon).Order().ToList();
            return assessment.Loses
                .Where(d => d.Kind == DeadlineKind.Characters)
                .Select(d => d.Amount <= horizons.Count ? horizons[Math.Max(0, (int)Math.Ceiling(d.Amount) - 1)] : double.PositiveInfinity)
                .DefaultIfEmpty(double.PositiveInfinity)
                .Min();
        }
    }
}
