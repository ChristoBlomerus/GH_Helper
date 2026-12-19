using System.Collections.Immutable;

namespace GhCoach.Engine.Evaluators;

/// <summary>One character's part in the damage race (docs/phase-4-review-plan.md §4h, H1): the figures the win chance is made of.</summary>
/// <param name="DamagePerRound"><c>r_c</c>.</param>
/// <param name="Horizon"><c>h_c</c>: the smaller of the two that follow.</param>
/// <param name="CardRounds"><c>t_c</c>: the rounds its cards last.</param>
/// <param name="HealthRounds"><c>u_c</c>: the rounds its health lasts.</param>
/// <param name="Loss"><c>i_c</c>: the net health it loses a round.</param>
/// <param name="Taken"><c>x_c</c>: the damage it takes a round.</param>
public sealed record RaceCharacter(string ClassId, double DamagePerRound, double Horizon, double CardRounds, double HealthRounds, double Loss, double Taken, LimitKind Limit);

/// <summary>
/// What the win chance rests on, so that it can say why it is what it is (docs/phase-4-review-plan.md §4h, H1): each character's figures,
/// when each thing that can end the race arrives, the need that decides it, and what the party is expected to do by then.
/// </summary>
/// <param name="PartyHorizon"><c>H_party</c>: when the last character falls.</param>
/// <param name="CharactersHorizon"><c>H_x</c>: when enough characters have fallen for a lose objective; infinite when none asks.</param>
/// <param name="Deadline"><c>L_lose</c>: the nearest round limit; infinite when there is none.</param>
/// <param name="End"><c>H_end</c>: the first of the three, no more than the no-limit mark.</param>
/// <param name="Hardest">The need that decides the chance; null when none does.</param>
/// <param name="Expected"><c>μ</c>: the damage the party is expected to deal by <paramref name="End"/>.</param>
public sealed record WinRace(
    ImmutableArray<RaceCharacter> Characters,
    double PartyHorizon,
    double CharactersHorizon,
    double Deadline,
    double End,
    WinNeed? Hardest,
    double Expected)
{
    /// <summary>Two races are the same when their figures are, the characters compared one by one: an <see cref="ImmutableArray{T}"/> is otherwise compared by reference, which would make every answer differ from the last.</summary>
    public bool Equals(WinRace? other) =>
        other is not null
        && Characters.AsSpan().SequenceEqual(other.Characters.AsSpan())
        && PartyHorizon.Equals(other.PartyHorizon)
        && CharactersHorizon.Equals(other.CharactersHorizon)
        && Deadline.Equals(other.Deadline)
        && End.Equals(other.End)
        && EqualityComparer<WinNeed?>.Default.Equals(Hardest, other.Hardest)
        && Expected.Equals(other.Expected);

    public override int GetHashCode() => HashCode.Combine(Characters.Length, PartyHorizon, CharactersHorizon, Deadline, End, Hardest, Expected);
}
