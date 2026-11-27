using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor;

/// <summary>One monster's part of what is coming (docs/phase-3-plan.md §3g): how likely it is to still be there, the health it has to lose, and its attacks.</summary>
/// <param name="ClassId">Its class, which says what attack modifier deck it draws from; empty when the board does not have it.</param>
/// <param name="Alive">The chance the plays so far have not killed it.</param>
/// <param name="Health">The health it has left; 0 when the line does not say, and then nothing caps what a retaliate does to it.</param>
/// <param name="Damage">The damage it is expected to do to the party if it is there, before shields; 0 when the reply does not say.</param>
/// <param name="Attacks">The attacks it is expected to make, by the class it attacks and how many hexes away it makes them.</param>
internal sealed record MonsterComing(string ClassId, double Alive, int Health, double Damage, ImmutableDictionary<string, ImmutableDictionary<int, double>> Attacks);

/// <summary>
/// What the monsters are still expected to do to the party on a board, each monster counted for the chance it is still there: the damage to
/// each class and, when the reply says, how many attacks it comes in and which monster makes them. A shield takes its amount off every attack,
/// and a retaliate answers the ones made from within its range, so both need the attacks and not only the damage.
/// </summary>
internal sealed class Coming
{
    private readonly ImmutableDictionary<string, double>? _attacks;

    private Coming(ImmutableDictionary<string, double> damage, ImmutableDictionary<string, double>? attacks, ImmutableArray<MonsterComing> monsters)
    {
        Damage = damage;
        _attacks = attacks;
        Monsters = monsters;
    }

    /// <summary>Expected damage to each party class, by class id, before shields.</summary>
    public ImmutableDictionary<string, double> Damage { get; }

    /// <summary>Each monster that attacks, with its attacks; empty when the reply does not say.</summary>
    public ImmutableArray<MonsterComing> Monsters { get; }

    /// <summary>How many attacks the class is expected to take. One each when the reply does not say, which is how a shield was worth the damage it took off.</summary>
    public double AttacksOn(string classId) => _attacks is null ? 1.0 : _attacks.GetValueOrDefault(classId);

    /// <summary>The same before <see cref="Counting"/> took any share off; null when it never has.</summary>
    public Coming? Whole { get; private init; }

    /// <summary>
    /// The same with what comes to each class counted for its share in <paramref name="shares"/>, one not listed in full: the damage and the
    /// attacks on it, by every monster. <see cref="Whole"/> keeps what came before.
    /// </summary>
    public Coming Counting(IReadOnlyDictionary<string, double> shares)
    {
        ArgumentNullException.ThrowIfNull(shares);
        double Share(string classId) => shares.GetValueOrDefault(classId, 1.0);

        return new Coming(
            Damage.ToImmutableDictionary(pair => pair.Key, pair => pair.Value * Share(pair.Key)),
            _attacks?.ToImmutableDictionary(pair => pair.Key, pair => pair.Value * Share(pair.Key)),
            [
                .. Monsters.Select(monster => monster with
                {
                    Attacks = monster.Attacks.ToImmutableDictionary(
                        byClass => byClass.Key,
                        byClass => byClass.Value.ToImmutableDictionary(byRange => byRange.Key, byRange => byRange.Value * Share(byClass.Key))),
                }),
            ])
        {
            Whole = Whole ?? this,
        };
    }

    /// <param name="board">The board the reply was made for: where the health of each monster is read.</param>
    /// <param name="casualties">The monsters the plays may have killed. A reply that does not say which monster does what is taken as it is.</param>
    public static Coming Of(MonsterReply reply, LiveBoard board, ImmutableDictionary<string, Casualty>? casualties = null) =>
        WeighedBy(reply, board, casualties is { IsEmpty: false } ? monster => casualties.TryGetValue(monster, out var casualty) ? casualty.CountedInReply : 1.0 : null);

    /// <summary>
    /// What the monsters are expected to do, each counted for the chance <paramref name="alive"/> gives it (by <see cref="MonsterReply.KeyOf"/>): a
    /// monster the plays surely killed is 0, which a casualty list cannot say. A reply that does not say which monster does what is taken as it is.
    /// </summary>
    /// <param name="alive">The chance each monster is still there; every monster is when null.</param>
    internal static Coming WeighedBy(MonsterReply reply, LiveBoard board, Func<string, double>? alive)
    {
        ArgumentNullException.ThrowIfNull(reply);
        ArgumentNullException.ThrowIfNull(board);

        var weighs = alive is not null && reply.ByMonster is not null;
        double Alive(string monster) => weighs ? alive!(monster) : 1.0;

        var damage = weighs ? Weighed(reply, Alive) : reply.ToParty;
        if (reply.Attacks is null)
            return new Coming(damage, null, []);

        var standing = board.Figures.Where(figure => figure.Role == FigureRole.Monster).ToLookup(MonsterReply.KeyOf);
        var monsters = reply.Attacks
            .Select(monster =>
            {
                var figure = standing[monster.Key].FirstOrDefault();
                var does = reply.ByMonster?.GetValueOrDefault(monster.Key)?.Values.Sum() ?? 0;
                return new MonsterComing(figure?.ClassId ?? "", Alive(monster.Key), figure?.Health ?? 0, does, monster.Value);
            })
            .ToImmutableArray();
        var attacks = monsters
            .SelectMany(monster => monster.Attacks.Select(byClass => (Class: byClass.Key, Count: monster.Alive * byClass.Value.Values.Sum())))
            .GroupBy(pair => pair.Class)
            .ToImmutableDictionary(group => group.Key, group => group.Sum(pair => pair.Count));
        return new Coming(damage, attacks, monsters);
    }

    private static ImmutableDictionary<string, double> Weighed(MonsterReply reply, Func<string, double> alive)
    {
        var weighed = reply.ByMonster!
            .SelectMany(monster => monster.Value.Select(target => (Target: target.Key, Share: target.Value * alive(monster.Key))))
            .GroupBy(pair => pair.Target)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Share));
        return reply.ToParty.ToImmutableDictionary(pair => pair.Key, pair => weighed.GetValueOrDefault(pair.Key));
    }
}
