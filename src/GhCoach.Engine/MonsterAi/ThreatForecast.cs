using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi;

/// <summary>What one kind of monster is expected to do to a character this round.</summary>
/// <param name="MonsterClassId">The kind, by its normal variant (elites and normals share a deck, so they are one source).</param>
public sealed record ThreatSource(string MonsterClassId, double Expected);

/// <summary>The damage the monsters still to act this round are expected to do to one character, summon or allied monster.</summary>
/// <param name="Health">Current health; 0 when the live line did not say.</param>
/// <param name="Expected">Expected damage before shields, summed over every monster still to act.</param>
/// <param name="ChanceHit">The chance of taking any damage at all.</param>
/// <param name="ChanceDown">The chance the damage is at least <paramref name="Health"/>; 0 when the health is not known.</param>
/// <param name="Sources">The kinds of monster behind <paramref name="Expected"/>, most damaging first; kinds that do nothing are left out.</param>
public sealed record TargetThreat(
    string ClassId,
    FigureRole Role,
    int Health,
    double Expected,
    double ChanceHit,
    double ChanceDown,
    ImmutableArray<ThreatSource> Sources);

/// <summary>
/// What one monster still to act is expected to do to the party this round, on its own: what the forecast would lose if it were not there,
/// to a first approximation (the others' plays are not worked out again without it).
/// </summary>
/// <param name="Figure">Its position in the figures of the board that was forecast.</param>
/// <param name="Expected">Expected damage to each party class by class id, before shields; the classes it does not reach are left out.</param>
public sealed record MonsterShare(int Figure, string ClassId, int X, int Y, ImmutableDictionary<string, double> Expected)
{
    /// <summary>
    /// How many attacks the monster is expected to make on each party class (by class id), by how many hexes away it makes them (counted as
    /// range is, around walls): the cards are equally likely, and an attack it may make on one of several characters is split between them.
    /// A shield takes its amount off each of these, and a retaliate answers the ones made from within its range.
    /// </summary>
    public ImmutableDictionary<string, ImmutableDictionary<int, double>> Attacks { get; init; } = ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty;
}

/// <summary>A tile a monster may end its turn on when it plays one card, and the chance it is that one.</summary>
/// <param name="Share">0 to 1; the shares of one card's tiles add to 1.</param>
public sealed record EndTile(int X, int Y, double Share);

/// <summary>What one monster does with one of the cards its deck may still draw, before the cards are averaged.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Initiative">When the monster acts if its kind draws this card; it splits the round into before and after a character's turn.</param>
/// <param name="Expected">Expected damage to each party class by class id, before shields; the classes it does not reach are left out.</param>
public sealed record CardPart(int Card, int Initiative, ImmutableDictionary<string, double> Expected)
{
    /// <summary>The attacks the card is expected to make on each party class, by how many hexes away they are made from.</summary>
    public ImmutableDictionary<string, ImmutableDictionary<int, double>> Attacks { get; init; } = ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty;

    /// <summary>Where the monster ends its turn with this card; filled only when the forecast is asked for the ends.</summary>
    public ImmutableArray<EndTile> Ends { get; init; } = [];
}

/// <summary>One monster still to act and what it does with each card its deck may still draw, each as likely as the others.</summary>
/// <param name="Figure">Its position in the figures of the board that was forecast.</param>
/// <param name="Deck">The kind whose deck it draws from, by its normal variant: elites and normals share one.</param>
public sealed record MonsterByCard(int Figure, string Deck, ImmutableArray<CardPart> Parts);

/// <summary>
/// A monster that goes for someone else once a figure of yours it was after is dead (<see cref="OrderedForecast"/>), by their places among
/// the board's figures.
/// </summary>
/// <param name="Chance">The chance the one it was after is dead by the time the monster acts.</param>
public sealed record Redirect(int Monster, int Dead, int Target, double Chance);

/// <summary>The threat to everyone on the board for the rest of the round (see <see cref="ThreatForecaster"/>).</summary>
/// <param name="Acting">How many monsters have yet to act this round.</param>
/// <param name="ModelledShare">The share (0 to 1) of the (monster, card) cases the forecast could model; cards with summons, a second attack and the like add nothing and lower it. 1 when no monster is left to act.</param>
public sealed record ThreatForecast(ImmutableArray<TargetThreat> Targets, int Acting, double ModelledShare)
{
    /// <summary>The monsters that are expected to do the damage, one each, apart from the monsters that reach no one.</summary>
    public ImmutableArray<MonsterShare> Monsters { get; init; } = [];

    /// <summary>Every monster still to act, card by card, including the ones that reach no one: they may on another board.</summary>
    public ImmutableArray<MonsterByCard> ByCard { get; init; } = [];

    /// <summary>The monsters that change whom they go for as figures of yours die; only the ordered forecast says.</summary>
    public ImmutableArray<Redirect> Redirects { get; init; } = [];
}
