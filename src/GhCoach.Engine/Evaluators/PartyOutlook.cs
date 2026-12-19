using System.Collections.Immutable;

namespace GhCoach.Engine.Evaluators;

/// <summary>What ends a character's part in the scenario first.</summary>
public enum LimitKind
{
    Cards,
    Health,
}

/// <summary>What the journal says about one living character, as plain numbers for the damage race.</summary>
/// <param name="CardRounds">Rounds the cards can still pay for, long-rest rounds included (<c>StaminaMath.RoundsLeft</c>). It is in rounds
/// because the damage per round it is set against counts rest rounds too; the Pace tile's turns leave them out.</param>
/// <param name="RoundsPlayed">Completed rounds this character has been in.</param>
/// <param name="EffectiveDamage">Damage that removed enemy health in those rounds, summons included.</param>
/// <param name="EnemyDamageTaken">Health lost to enemies in those rounds.</param>
/// <param name="HealingReceived">Health restored in those rounds.</param>
/// <param name="ForecastDamage">The Threat forecast's expected damage for a full round; null when there is no forecast, which falls back to the prior.</param>
public sealed record CharacterForm(
    string ClassId,
    int Health,
    int CardRounds,
    int RoundsPlayed,
    double EffectiveDamage,
    double EnemyDamageTaken,
    double HealingReceived,
    double? ForecastDamage = null);

/// <param name="DamagePerRound"><c>r_c</c>: effective damage per round, shrunk toward the prior.</param>
/// <param name="Horizon"><c>h_c</c>: the rounds this character can still contribute, the smaller of what its cards and its health allow.</param>
public sealed record CharacterOutlook(string ClassId, double DamagePerRound, double Horizon, LimitKind Limit)
{
    /// <summary>The health it has now.</summary>
    public int Health { get; init; }

    /// <summary><c>t_c</c>: the rounds its cards can still pay for.</summary>
    public double CardRounds { get; init; }

    /// <summary><c>u_c</c>: the rounds its health lasts at the net loss it takes a round; the no-limit mark when it takes none.</summary>
    public double HealthRounds { get; init; }

    /// <summary><c>i_c</c>: the health it loses a round to enemies, less what it is healed.</summary>
    public double Loss { get; init; }

    /// <summary><c>x_c</c>: the damage it takes a round, shrunk toward the forecast.</summary>
    public double Taken { get; init; }

    /// <summary>The healing it receives a round.</summary>
    public double Healed { get; init; }
}

/// <summary>The party as the damage race sees it (docs/phase-2-m5-plan.md §3.4).</summary>
/// <param name="DamagePerRound"><c>Σ r_c</c>.</param>
/// <param name="Variance"><c>σ²</c>: the spread of the party's damage per round, observed and prior mixed.</param>
/// <param name="PartyHorizon"><c>H_party</c>: the longest any character lasts, so when the last one falls.</param>
/// <param name="LongestLasting">The class of the character that sets <paramref name="PartyHorizon"/>; null for an empty party.</param>
public sealed record PartyOutlook(
    ImmutableArray<CharacterOutlook> Characters,
    double DamagePerRound,
    double Variance,
    double PartyHorizon,
    string? LongestLasting)
{
    private const double NoDamage = 1e-9;

    /// <param name="characters">The living characters; summons are folded into their owner by the caller.</param>
    /// <param name="sampleVariance">The sample variance of the party's effective damage per completed round.</param>
    /// <param name="completedRounds">How many rounds that variance was taken over.</param>
    public static PartyOutlook From(IReadOnlyList<CharacterForm> characters, double sampleVariance, int completedRounds, OutlookSettings settings)
    {
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(settings);
        var built = characters.Select(form => Outlook(form, settings)).ToImmutableArray();
        var rate = built.Sum(c => c.DamagePerRound);

        // One round's spread says nothing, so it only counts from two rounds on.
        var weight = completedRounds >= 2 ? completedRounds : 0;
        var prior = Math.Pow(settings.PriorVariationCoefficient * rate, 2);
        var variance = (weight * sampleVariance + settings.PriorWeightRounds * prior) / (weight + settings.PriorWeightRounds);

        var longest = built.IsEmpty ? null : built.MaxBy(c => c.Horizon);
        return new PartyOutlook(built, rate, variance, longest?.Horizon ?? 0, longest?.ClassId);
    }

    private static CharacterOutlook Outlook(CharacterForm form, OutlookSettings settings)
    {
        var rounds = form.RoundsPlayed;
        var weight = settings.PriorWeightRounds;
        var rate = (form.EffectiveDamage + weight * settings.PriorDamagePerRound) / (rounds + weight);

        var forecast = form.ForecastDamage ?? settings.PriorDamageTaken;
        var taken = (form.EnemyDamageTaken + weight * forecast) / (rounds + weight);
        var healed = rounds > 0 ? form.HealingReceived / rounds : 0;
        var loss = Math.Max(0, taken - healed);

        var healthRounds = form.Health <= 0 ? 0 : loss <= NoDamage ? settings.NoLimit : Math.Min(settings.NoLimit, form.Health / loss);
        var cardRounds = form.CardRounds;
        var limit = cardRounds <= healthRounds ? LimitKind.Cards : LimitKind.Health;
        return new CharacterOutlook(form.ClassId, rate, Math.Min(cardRounds, healthRounds), limit)
        {
            Health = form.Health,
            CardRounds = cardRounds,
            HealthRounds = healthRounds,
            Loss = loss,
            Taken = taken,
            Healed = healed,
        };
    }

    /// <summary>
    /// The same party with its characters changed, which is how a what-if is made (docs/phase-4-review-plan.md §4h): the rate and the longest
    /// horizon follow from them, and the spread stays as it was.
    /// </summary>
    public PartyOutlook With(ImmutableArray<CharacterOutlook> characters)
    {
        var longest = characters.IsEmpty ? null : characters.MaxBy(c => c.Horizon);
        return this with { Characters = characters, DamagePerRound = characters.Sum(c => c.DamagePerRound), PartyHorizon = longest?.Horizon ?? 0, LongestLasting = longest?.ClassId };
    }
}
