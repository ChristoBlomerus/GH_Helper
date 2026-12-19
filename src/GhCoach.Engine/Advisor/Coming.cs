using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor;

/// <summary>One monster's part of what is coming (docs/phase-3-plan.md §3g): how likely it is to still be there, the health it has to lose, and its attacks.</summary>
/// <param name="Key">Which monster it is (<see cref="MonsterReply.KeyOf"/>), so that the same one is found in the forecast of another board.</param>
/// <param name="ClassId">Its class, which says what attack modifier deck it draws from; empty when the board does not have it.</param>
/// <param name="Alive">The chance the plays so far have not killed it.</param>
/// <param name="Health">The health it has left; 0 when the line does not say, and then nothing caps what a retaliate does to it.</param>
/// <param name="DamageByClass">The damage it is expected to do to each party class if it is there, before shields; empty when the reply does not say.</param>
/// <param name="Attacks">The attacks it is expected to make, by the class it attacks and how many hexes away it makes them.</param>
internal sealed record MonsterComing(
    string Key,
    string ClassId,
    double Alive,
    int Health,
    ImmutableDictionary<string, double> DamageByClass,
    ImmutableDictionary<string, ImmutableDictionary<int, double>> Attacks)
{
    /// <summary>The damage it is expected to do to the party in all.</summary>
    public double Damage => DamageByClass.Values.Sum();
}

/// <summary>
/// What the monsters are still expected to do to the party on a board, each monster counted for the chance it is still there: the damage to
/// each class and, when the reply says, how many attacks it comes in and which monster makes them. A shield takes its amount off every attack,
/// and a retaliate answers the ones made from within its range, so both need the attacks and not only the damage.
/// </summary>
internal sealed class Coming
{
    private readonly ImmutableDictionary<string, double>? _attacks;

    /// <summary>Whether the reply it was made from says what each monster does, without which it can't be made again without figures.</summary>
    private readonly bool _saysWhoDoesWhat;

    private readonly Remakes? _remakes;

    private Coming(
        ImmutableDictionary<string, double> damage,
        ImmutableDictionary<string, double>? attacks,
        ImmutableArray<MonsterComing> monsters,
        bool saysWhoDoesWhat,
        Remakes? remakes = null)
    {
        Damage = damage;
        _attacks = attacks;
        Monsters = monsters;
        _saysWhoDoesWhat = saysWhoDoesWhat;
        _remakes = remakes;
    }

    /// <summary>Expected damage to each party class, by class id, before shields.</summary>
    public ImmutableDictionary<string, double> Damage { get; }

    /// <summary>Each monster that attacks, with its attacks; empty when the reply does not say.</summary>
    public ImmutableArray<MonsterComing> Monsters { get; }

    /// <summary>The reply's <see cref="MonsterReply.Redirects"/>, as it gave them.</summary>
    public ImmutableArray<MonsterRedirect> Redirects { get; private init; } = [];

    /// <summary>How many attacks the class is expected to take. One each when the reply does not say, which is how a shield was worth the damage it took off.</summary>
    public double AttacksOn(string classId) => _attacks is null ? 1.0 : _attacks.GetValueOrDefault(classId);

    /// <summary>
    /// The same forecast made on its board without the figures at these places, by the same steps; null when it can't be made again, as when
    /// its reply does not say which monster does what. Each set of figures is made once. Only a summon is ever taken off, and the summons
    /// come before the monsters, so a summon keeps its place on a board that has lost monsters or been given them back.
    /// </summary>
    public Coming? Without(ImmutableArray<int> figures) => _remakes?.Of(figures);

    /// <summary>
    /// This forecast, with <paramref name="again"/> to make it on its board without figures (<see cref="BoardWithout"/>); as it is when its
    /// reply does not say which monster does what.
    /// </summary>
    public Coming RemadeBy(Func<ImmutableArray<int>, Coming> again)
    {
        ArgumentNullException.ThrowIfNull(again);
        return _saysWhoDoesWhat ? new Coming(Damage, _attacks, Monsters, _saysWhoDoesWhat, new Remakes(again)) : this;
    }

    /// <summary>The board without the figures at these places.</summary>
    internal static LiveBoard BoardWithout(LiveBoard board, ImmutableArray<int> figures) =>
        board with { Figures = [.. board.Figures.Where((_, index) => !figures.Contains(index))] };

    /// <summary>
    /// The same with each monster of <see cref="Monsters"/> doing what the one at its place in <paramref name="monsters"/> does, and the
    /// totals changed by the difference, for the chance it is there. What it comes to can't be made again without figures.
    /// </summary>
    internal Coming WithMonsters(ImmutableArray<MonsterComing> monsters)
    {
        var damage = Damage.ToBuilder();
        var attacks = _attacks?.ToBuilder();
        for (var index = 0; index < monsters.Length; index++)
        {
            var (was, now) = (Monsters[index], monsters[index]);
            if (ReferenceEquals(was, now))
                continue;

            foreach (var classId in was.DamageByClass.Keys.Union(now.DamageByClass.Keys))
                damage[classId] = Math.Max(0, damage.GetValueOrDefault(classId) + (was.Alive * (now.DamageByClass.GetValueOrDefault(classId) - was.DamageByClass.GetValueOrDefault(classId))));
            if (attacks is null)
                continue;

            foreach (var classId in was.Attacks.Keys.Union(now.Attacks.Keys))
                attacks[classId] = Math.Max(0, attacks.GetValueOrDefault(classId) + (was.Alive * (CountOn(now, classId) - CountOn(was, classId))));
        }

        return new Coming(damage.ToImmutable(), attacks?.ToImmutable(), monsters, _saysWhoDoesWhat);
    }

    private static double CountOn(MonsterComing monster, string classId) =>
        monster.Attacks.TryGetValue(classId, out var byRange) ? byRange.Values.Sum() : 0;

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
        // A reply that played the monsters in turn is not made again without figures: see MonsterReply.Ordered.
        var saysWho = reply.ByMonster is not null && !reply.Ordered;
        if (reply.Attacks is null)
            return new Coming(damage, null, [], saysWho) { Redirects = reply.Redirects };

        var standing = board.Figures.Where(figure => figure.Role == FigureRole.Monster).ToLookup(MonsterReply.KeyOf);
        var monsters = reply.Attacks
            .Select(monster =>
            {
                var figure = standing[monster.Key].FirstOrDefault();
                var does = reply.ByMonster?.GetValueOrDefault(monster.Key) ?? ImmutableDictionary<string, double>.Empty;
                return new MonsterComing(monster.Key, figure?.ClassId ?? "", Alive(monster.Key), figure?.Health ?? 0, does, monster.Value);
            })
            .ToImmutableArray();
        var attacks = monsters
            .SelectMany(monster => monster.Attacks.Select(byClass => (Class: byClass.Key, Count: monster.Alive * byClass.Value.Values.Sum())))
            .GroupBy(pair => pair.Class)
            .ToImmutableDictionary(group => group.Key, group => group.Sum(pair => pair.Count));
        return new Coming(damage, attacks, monsters, saysWho) { Redirects = reply.Redirects };
    }

    /// <summary>A forecast made again without figures, each set of them once; the pairs of a hand are weighed on several threads that share it.</summary>
    private sealed class Remakes(Func<ImmutableArray<int>, Coming> again)
    {
        private readonly ConcurrentDictionary<string, Lazy<Coming>> _made = new(StringComparer.Ordinal);

        public Coming Of(ImmutableArray<int> figures) =>
            _made.GetOrAdd(string.Join(',', figures), _ => new Lazy<Coming>(() => again(figures), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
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
