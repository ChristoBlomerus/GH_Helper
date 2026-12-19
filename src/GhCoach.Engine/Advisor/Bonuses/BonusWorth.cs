using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Bonuses;

/// <summary>
/// What the persistent bonuses a turn leaves on the board are worth over the rounds after it (docs/phase-4-plan.md §4g, decisions 1 and 2): what
/// each does a round, for as many rounds as its uses last at the fires a round it gets, and no more than <see cref="Horizon.Cap"/> (the median
/// the journals could show is 2: they hold too few persistent cards to measure one) or the rounds the scenario still needs. There is no discount.
/// The fires of the round the card is played in are not counted: the summons act just before their owner, and when a bonus first fires in the
/// round it is played depends on the order of the turns, which the advisor does not weigh for a bonus. The forecast of what is still to come
/// this round stands for the rounds after it, as it does for a summon's wear (§3q).
/// </summary>
internal static class BonusWorth
{
    /// <summary>A buff that only some targets get is counted for this share of the attacks it covers, and uses up a use only for those.</summary>
    private const double ConditionalShare = 0.5;

    /// <summary>The Move actions a character makes in a round, each of which fires an after-your-Move bonus.</summary>
    private const double MovesARound = 1;

    /// <summary>The turns a character takes in a round, each of which fires a start or end of turn bonus.</summary>
    private const double TurnsARound = 1;

    /// <summary>The note of each priced bonus whose rounds are worth something, on the board the turn ends on.</summary>
    /// <param name="end">The state after the turn's plays.</param>
    /// <param name="coming">What the monsters are still expected to do on it.</param>
    public static ImmutableArray<BonusNote> Of(TurnState end, Coming coming, IEnumerable<PersistentBonus> bonuses)
    {
        ArgumentNullException.ThrowIfNull(end);
        ArgumentNullException.ThrowIfNull(coming);
        ArgumentNullException.ThrowIfNull(bonuses);

        var notes = ImmutableArray.CreateBuilder<BonusNote>();
        foreach (var bonus in bonuses.Where(bonus => bonus.IsPriced))
        {
            if (Price(end, coming, bonus) is { } note)
                notes.Add(note);
        }
        return notes.ToImmutable();
    }

    private static BonusNote? Price(TurnState end, Coming coming, PersistentBonus bonus) => bonus.Kind switch
    {
        BonusKind.AfterAttack => AfterAttack(end, coming, bonus),
        BonusKind.AfterAction => AfterMoves(end, coming, bonus),
        BonusKind.StartOfTurn or BonusKind.EndOfTurn => EachTurn(end, coming, bonus),
        BonusKind.AttackBuff => AttackBuff(end, bonus),
        _ => null,
    };

    /// <summary>
    /// A heal after each attack of the figures covered: each figure's heals are worth what they restore, which is no more than the damage
    /// the forecast says reaches it a round (a figure that takes nothing needs nothing healed).
    /// </summary>
    private static BonusNote? AfterAttack(TurnState end, Coming coming, PersistentBonus bonus)
    {
        var heal = bonus.Fires!.Amount;
        double perRound = 0, fires = 0;
        string? classId = null;
        foreach (var index in Covered(end, bonus))
        {
            var figure = end.Live.Figures[index];
            var attacks = end.AttackOf(figure).PerTurn;
            if (attacks <= 0)
                continue;

            // The forecast tells figures of one class apart by class alone, so each of two has half of what comes to it.
            var alike = Math.Max(1, end.Live.Figures.Count(other => other.Role == figure.Role && other.ClassId == figure.ClassId));
            perRound += Math.Min(attacks * heal, coming.Damage.GetValueOrDefault(figure.ClassId) / alike);
            fires += attacks;
            classId ??= figure.ClassId;
        }
        return Noted(end, bonus, classId, "Heal", perRound, fires);
    }

    /// <summary>
    /// Poison after the caster's Moves, on the figures next to where this play leaves her: a Poison on an enemy is worth what §3h prices it
    /// at, and one on her own side costs the attacks it will add to, less the ones the figure has already. Where she stands then is not
    /// known, so where she ends this play stands for it.
    /// </summary>
    private static BonusNote? AfterMoves(TurnState end, Coming coming, PersistentBonus bonus)
    {
        var fires = bonus.Fires!;
        var range = fires.Range ?? 1;
        var enemies = Wants(fires, "Enemy") ? Targeting.Foes(end, end.ActorHex, range) : [];
        var friends = Wants(fires, "Ally") ? Targeting.Allies(end, end.ActorHex, range) : [];
        var perMove = enemies.Sum(figure => ConditionPricing.PoisonWorth(end, figure)) - friends.Sum(figure => PoisonCost(end, coming, figure));
        return Noted(end, bonus, end.Actor.ClassId, CardConditions.Poison, perMove * MovesARound, MovesARound);
    }

    /// <summary>An ability the caster plays once each round: a heal on herself, or an attack when a foe is in its range from where she ends.</summary>
    private static BonusNote? EachTurn(TurnState end, Coming coming, PersistentBonus bonus)
    {
        var fires = bonus.Fires!;
        var actor = end.Actor;
        if (fires.Type == "Heal")
            return Noted(end, bonus, actor.ClassId, "Heal", Math.Min(fires.Amount, coming.Damage.GetValueOrDefault(actor.ClassId)), TurnsARound);

        var inReach = Targeting.Foes(end, end.ActorHex, fires.Range);
        var drawn = inReach.IsEmpty ? 0 : AllyAttacks.Profile(fires.Amount, end.DeckOf(actor.ClassId)).Drawn;
        return Noted(end, bonus, actor.ClassId, "Attack", drawn, TurnsARound);
    }

    /// <summary>Strength on each of the caster's attacks, for the attacks she makes a round: the bonus times them, which the tracker's uses run out at.</summary>
    private static BonusNote? AttackBuff(TurnState end, PersistentBonus bonus)
    {
        var attacks = end.AttackOf(end.Actor).PerTurn * (bonus.Conditional ? ConditionalShare : 1.0);
        return Noted(end, bonus, end.Actor.ClassId, "Strength", attacks * bonus.Amount, attacks);
    }

    private static BonusNote? Noted(TurnState end, PersistentBonus bonus, string? classId, string effect, double perRound, double firesPerRound)
    {
        var rounds = RoundsOf(end, bonus, firesPerRound);
        return classId is not null && rounds > 0 && perRound != 0 ? new BonusNote(bonus, classId, effect, perRound, rounds) : null;
    }

    /// <summary>The rounds after this one the bonus works in: its uses over the fires a round, at most <see cref="Horizon.Cap"/> and the rounds the scenario still needs.</summary>
    private static double RoundsOf(TurnState end, PersistentBonus bonus, double firesPerRound)
    {
        if (firesPerRound <= 0)
            return 0;

        var byUses = bonus.Uses > 0 ? bonus.Uses / firesPerRound : double.PositiveInfinity;
        return Math.Max(0, Math.Min(byUses, Math.Min(Horizon.Cap, end.Stamina.RoundsNeeded)));
    }

    /// <summary>The figures a bonus covers: the character that has it, and the summons of its classes that are on the board.</summary>
    private static IEnumerable<int> Covered(TurnState end, PersistentBonus bonus)
    {
        var figures = end.Live.Figures;
        for (var index = 0; index < figures.Length; index++)
        {
            var onItself = bonus.Covers.HasFlag(BonusCover.Self) && index == end.ActorIndex;
            var onSummon = bonus.Covers.HasFlag(BonusCover.Summons) && figures[index].Role == FigureRole.HeroSummon && bonus.SummonClasses.Contains(figures[index].ClassId);
            if (onItself || onSummon)
                yield return index;
        }
    }

    /// <summary>Whether the ability's filter names the side; one that names none is read as naming both.</summary>
    private static bool Wants(CardEffect fires, string side) => fires.Filter.IsEmpty || fires.Filter.Contains(side);

    /// <summary>What a Poison costs a figure of the party: the one more damage each attack on it does, for the attacks the forecast has, no more than its health; nothing when it is poisoned.</summary>
    private static double PoisonCost(TurnState end, Coming coming, int index)
    {
        if (end.HasCondition(index, CardConditions.Poison))
            return 0;

        var figure = end.Live.Figures[index];
        var alike = Math.Max(1, end.Live.Figures.Count(other => other.Role == figure.Role && other.ClassId == figure.ClassId));
        var attacks = coming.AttacksOn(figure.ClassId) / alike;
        return figure.Health > 0 ? Math.Min(figure.Health, attacks) : attacks;
    }
}
