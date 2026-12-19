using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor;

/// <summary>A monster that goes for someone else once a figure of yours it was after is dead (docs/phase-3-completion-plan.md §3n, N6).</summary>
/// <param name="Monster">The monster's <see cref="MonsterReply.KeyOf"/>.</param>
/// <param name="Chance">The chance the figure it was after is dead by the time it acts.</param>
public sealed record MonsterRedirect(
    string Monster,
    string MonsterClass,
    string DeadClass,
    FigureRole DeadRole,
    string TargetClass,
    FigureRole TargetRole,
    double Chance);

/// <summary>
/// What the monsters still to act are expected to do to the party on a board, as the turn search asks for it: the total for each party
/// class, and, when the forecast says, what each monster does on its own, so that a monster the turn probably kills can be counted for the
/// part of the time it is still there (docs/phase-3-plan.md, P3-M4).
/// </summary>
/// <param name="ToParty">Expected damage to each party class, by class id, before shields.</param>
public sealed record MonsterReply(ImmutableDictionary<string, double> ToParty)
{
    /// <summary>
    /// Expected damage to each party class from each monster, by <see cref="KeyOf"/>, adding up to <see cref="ToParty"/>; a monster that reaches
    /// no one is not listed. Null when the reply does not say, and then a monster is counted as it stands on the board.
    /// </summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, double>>? ByMonster { get; init; }

    /// <summary>
    /// How many attacks each monster is expected to make on each party class, and from how many hexes away (<see cref="KeyOf"/>, then class id,
    /// then distance). A shield takes its amount off each attack, and a retaliate answers those made from within its range. Null when the
    /// reply does not say, and then every class is counted as attacked once, which is how a shield was worth the damage it took off.
    /// </summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>? Attacks { get; init; }

    /// <summary>
    /// What each monster still to act does with each card its deck may still draw (by <see cref="KeyOf"/>), those that reach no one
    /// included: this is what splits the round by who acts first (docs/phase-3-plan.md §3i, item 9). Null when the reply does not say, and in
    /// the views made from one that does.
    /// </summary>
    public ImmutableDictionary<string, MonsterByCard>? Cards { get; init; }

    /// <summary>
    /// The monsters were played in turn (<see cref="OrderedForecast"/>), so what the later ones do already takes a summon's death in, and the
    /// reply is not made again without it to pass its attacks on (docs/phase-3-completion-plan.md §3n, decision 3).
    /// </summary>
    public bool Ordered { get; init; }

    /// <summary>The monsters that change whom they go for as figures of yours die; only an <see cref="Ordered"/> reply says.</summary>
    public ImmutableArray<MonsterRedirect> Redirects { get; init; } = [];

    /// <summary>
    /// What comes before a character that acts at <paramref name="lead"/>'s initiative: each monster's cards below it, out of the cards its
    /// deck may draw. A reply without <see cref="Cards"/> counts each monster for the chance its deck comes first.
    /// </summary>
    public MonsterReply Before(Lead lead)
    {
        ArgumentNullException.ThrowIfNull(lead);
        var view = Viewed(again => again.Before(lead));
        return Cards is null
            ? ComingFirst(monster => lead.ChanceOf(ClassOf(monster))) with { Alone = view }
            : OfCards(cards => [.. cards.Parts.Where(part => part.Initiative < lead.Initiative)], cards => cards.Parts.Length) with { Alone = view };
    }

    /// <summary>What still comes after a character that acts at <paramref name="lead"/>'s initiative; with <see cref="Before"/> it adds up to the whole.</summary>
    public MonsterReply After(Lead lead)
    {
        ArgumentNullException.ThrowIfNull(lead);
        var view = Viewed(again => again.After(lead));
        if (Cards is not null)
            return OfCards(cards => [.. cards.Parts.Where(part => part.Initiative >= lead.Initiative)], cards => cards.Parts.Length) with { Alone = view };

        var first = ComingFirst(monster => lead.ChanceOf(ClassOf(monster)));
        return this with
        {
            ToParty = ToParty.ToImmutableDictionary(pair => pair.Key, pair => pair.Value - first.ToParty.GetValueOrDefault(pair.Key)),
            ByMonster = ByMonster?.ToImmutableDictionary(pair => pair.Key, pair => Scaled(pair.Value, 1 - lead.ChanceOf(ClassOf(pair.Key)))),
            Attacks = Attacks?.ToImmutableDictionary(pair => pair.Key, pair => Scaled(pair.Value, 1 - lead.ChanceOf(ClassOf(pair.Key)))),
            Alone = view,
        };
    }

    /// <summary>
    /// What the monsters still to act do when each draws a card at <paramref name="atLeast"/> or above, as one that has not acted by a turn
    /// at that initiative must: the average of those cards. A monster whose deck holds none keeps the whole deck. A reply without
    /// <see cref="Cards"/> is taken as it is.
    /// </summary>
    public MonsterReply Given(int atLeast)
    {
        if (Cards is null)
            return this;

        ImmutableArray<CardPart> Possible(MonsterByCard cards) =>
            cards.Parts.Any(part => part.Initiative >= atLeast) ? [.. cards.Parts.Where(part => part.Initiative >= atLeast)] : cards.Parts;

        return OfCards(Possible, cards => Possible(cards).Length) with { Alone = Viewed(again => again.Given(atLeast)) };
    }

    /// <summary>
    /// The reply with each card of each monster counted for the chance <paramref name="survives"/> gives it, by the monster's
    /// <see cref="KeyOf"/> and the card's initiative: another character's summon may kill the monster before it acts with that card
    /// (item 12a). It keeps <see cref="Cards"/>, so it is split afterwards. A reply without them is taken as it is.
    /// </summary>
    public MonsterReply Thinned(Func<string, int, double> survives)
    {
        ArgumentNullException.ThrowIfNull(survives);
        if (Cards is null)
            return this;

        var thinned = Cards.ToImmutableDictionary(
            pair => pair.Key,
            pair => pair.Value with { Parts = [.. pair.Value.Parts.Select(part => Scaled(part, survives(pair.Key, part.Initiative)))] });
        return (this with { Cards = thinned }).OfCards(cards => cards.Parts, cards => cards.Parts.Length) with
        {
            Cards = thinned,
            Alone = Viewed(again => again.Thinned(survives)),
        };
    }

    /// <summary>
    /// The reply with the deck of <paramref name="deck"/> cut to the cards <paramref name="keep"/> picks, each of those as likely as the others:
    /// the case where the kind came first, or where it didn't (docs/phase-3-plan.md §3l, L1). It keeps <see cref="Cards"/>, so it is split
    /// afterwards. A reply without them is taken as it is.
    /// </summary>
    public MonsterReply Keeping(string deck, Func<CardPart, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(keep);
        if (Cards is null)
            return this;

        var kept = Cards.ToImmutableDictionary(
            pair => pair.Key,
            pair => pair.Value.Deck == deck ? pair.Value with { Parts = [.. pair.Value.Parts.Where(keep)] } : pair.Value);
        return (this with { Cards = kept }).OfCards(cards => cards.Parts, cards => cards.Parts.Length) with
        {
            Cards = kept,
            Alone = Viewed(again => again.Keeping(deck, keep)),
        };
    }

    /// <summary>
    /// The reply made of the cards <paramref name="counted"/> picks of each monster, summed and divided by <paramref name="outOf"/>. A
    /// monster whose picked cards do nothing and attack no one is left out, and the cards go with the view, which is not split again.
    /// </summary>
    private MonsterReply OfCards(Func<MonsterByCard, ImmutableArray<CardPart>> counted, Func<MonsterByCard, int> outOf)
    {
        var byMonster = ImmutableDictionary.CreateBuilder<string, ImmutableDictionary<string, double>>(StringComparer.Ordinal);
        var attacks = ImmutableDictionary.CreateBuilder<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>(StringComparer.Ordinal);
        foreach (var (monster, cards) in Cards!)
        {
            var parts = counted(cards);
            var share = 1.0 / outOf(cards);
            var does = parts.SelectMany(part => part.Expected)
                .GroupBy(pair => pair.Key)
                .ToImmutableDictionary(group => group.Key, group => group.Sum(pair => pair.Value) * share);
            if (!does.IsEmpty)
                byMonster[monster] = does;
            var made = parts.SelectMany(part => part.Attacks)
                .GroupBy(pair => pair.Key)
                .ToImmutableDictionary(
                    byClass => byClass.Key,
                    byClass => byClass.SelectMany(pair => pair.Value)
                        .GroupBy(pair => pair.Key)
                        .ToImmutableDictionary(byDistance => byDistance.Key, byDistance => byDistance.Sum(pair => pair.Value) * share));
            if (!made.IsEmpty)
                attacks[monster] = made;
        }

        var all = byMonster.ToImmutable();
        var party = ToParty.Keys.Union(all.Values.SelectMany(does => does.Keys));
        return this with
        {
            ToParty = party.ToImmutableDictionary(classId => classId, classId => all.Values.Sum(does => does.GetValueOrDefault(classId))),
            ByMonster = all,
            Attacks = attacks.ToImmutable(),
            Cards = null,
        };
    }

    /// <summary>
    /// For a reply that does not say what each card does: each monster counted for the chance <paramref name="chance"/> gives it of coming
    /// first. A total, which does not say which monster does what, cannot be split, so none of it comes first.
    /// </summary>
    private MonsterReply ComingFirst(Func<string, double> chance)
    {
        var byMonster = ByMonster?.ToImmutableDictionary(pair => pair.Key, pair => Scaled(pair.Value, chance(pair.Key)));
        return this with
        {
            ToParty = ToParty.ToImmutableDictionary(pair => pair.Key, pair => byMonster?.Values.Sum(does => does.GetValueOrDefault(pair.Key)) ?? 0.0),
            ByMonster = byMonster ?? ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty,
            Attacks = Attacks?.ToImmutableDictionary(pair => pair.Key, pair => Scaled(pair.Value, chance(pair.Key))),
        };
    }

    /// <summary>The same view of the reply that forecasts a monster again with conditions on it, each made once.</summary>
    private Func<string, ImmutableArray<string>, MonsterReply>? Viewed(Func<MonsterReply, MonsterReply> view)
    {
        if (Alone is not { } alone)
            return null;

        var made = new ConcurrentDictionary<string, MonsterReply>(StringComparer.Ordinal);
        return (monster, conditions) => made.GetOrAdd($"{monster}|{string.Join('+', conditions)}", _ => view(alone(monster, conditions)));
    }

    private static ImmutableDictionary<string, double> Scaled(ImmutableDictionary<string, double> damage, double share) =>
        damage.ToImmutableDictionary(pair => pair.Key, pair => pair.Value * share);

    private static ImmutableDictionary<string, ImmutableDictionary<int, double>> Scaled(ImmutableDictionary<string, ImmutableDictionary<int, double>> attacks, double share) =>
        attacks.ToImmutableDictionary(byClass => byClass.Key, byClass => byClass.Value.ToImmutableDictionary(byDistance => byDistance.Key, byDistance => byDistance.Value * share));

    private static CardPart Scaled(CardPart part, double share) =>
        share >= 1 ? part : part with { Expected = Scaled(part.Expected, share), Attacks = Scaled(part.Attacks, share) };

    /// <summary>
    /// One monster of the board this reply is for, forecast again with conditions put on it besides its own, the others standing where they
    /// are (docs/phase-3-plan.md §3h, Step 2): takes its <see cref="KeyOf"/> and the conditions, and gives a reply with that monster alone.
    /// Null when the reply cannot forecast a monster again; a Stun or a Disarm still takes the monster out then, but an Immobilize or a
    /// Muddle changes nothing.
    /// </summary>
    public Func<string, ImmutableArray<string>, MonsterReply>? Alone { get; init; }

    /// <summary>
    /// The reply with what <paramref name="monster"/> does replaced by what <paramref name="alone"/> says it does, or taken out when
    /// <paramref name="alone"/> is null or has it doing nothing. A reply that does not say what each monster does is given back as it is.
    /// </summary>
    public MonsterReply Replacing(string monster, MonsterReply? alone)
    {
        if (ByMonster is null)
            return this;

        var now = alone?.ByMonster?.GetValueOrDefault(monster);
        var attacks = alone?.Attacks?.GetValueOrDefault(monster);
        var toParty = ToParty;
        foreach (var (classId, damage) in ByMonster.GetValueOrDefault(monster) ?? ImmutableDictionary<string, double>.Empty)
            toParty = toParty.SetItem(classId, Math.Max(0, toParty.GetValueOrDefault(classId) - damage));
        foreach (var (classId, damage) in now ?? ImmutableDictionary<string, double>.Empty)
            toParty = toParty.SetItem(classId, toParty.GetValueOrDefault(classId) + damage);

        return this with
        {
            ToParty = toParty,
            ByMonster = now is null ? ByMonster.Remove(monster) : ByMonster.SetItem(monster, now),
            Attacks = attacks is null ? Attacks?.Remove(monster) : Attacks?.SetItem(monster, attacks),
            Cards = null, // they would no longer add up to it
        };
    }

    /// <summary>A reply that only gives the total.</summary>
    public static MonsterReply Total(ImmutableDictionary<string, double> toParty) => new(toParty);

    /// <summary>A function that gives the total on a board, as one that gives a reply.</summary>
    public static Func<LiveBoard, MonsterReply> Totals(Func<LiveBoard, ImmutableDictionary<string, double>> toParty)
    {
        ArgumentNullException.ThrowIfNull(toParty);
        return board => Total(toParty(board));
    }

    /// <summary>Which monster it is, wherever the plays have moved it (<see cref="BoardFigure.Id"/>).</summary>
    public static string KeyOf(BoardFigure monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        return monster.Id;
    }

    /// <summary>The class of the monster a <see cref="KeyOf"/> names.</summary>
    public static string ClassOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var at = key.IndexOf('@', StringComparison.Ordinal);
        return at < 0 ? key : key[..at];
    }
}
