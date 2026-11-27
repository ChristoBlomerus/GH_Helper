namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// One monster's turn to predict: the board (column-major, <c>column * Height + row</c>), who stands where, and the action card.
/// Figures: <c>A</c> the acting monster, <c>M</c> another monster, <c>C</c> a character or summon it can target, space = empty.
/// Contents: space floor, <c>X</c> wall, <c>O</c> obstacle, <c>T</c> trap, <c>H</c> hazardous terrain, <c>D</c> difficult terrain, <c>I</c> ice.
/// <see cref="Walls"/> has six flags per hex, one per edge (edge 0 up-right, counter-clockwise), for walls drawn between two hexes.
/// The arrays are read and copied, never changed.
/// </summary>
public sealed record MonsterSituation(
    int Width,
    int Height,
    MonsterRules Rules,
    MonsterAction Monster,
    char[] Figures,
    char[] Contents,
    int[] Initiatives,
    bool[][] Walls)
{
    /// <summary>
    /// What the caller shares between situations on the same board (<see cref="Agreement.PreparedBoard"/>): the solver then keeps what it
    /// works out about the board (distances, sight, travel graphs) from one monster to the next. When null, the solver builds the hex grid
    /// from <see cref="Contents"/> and <see cref="Walls"/> and works everything out again.
    /// </summary>
    internal SharedBoard? Shared { get; init; }
}

/// <summary>
/// One way the acting monster can play its turn. <see cref="Destinations"/> are the hexes it may end its move on (several when it cannot
/// reach <see cref="AttackLocation"/> this turn and the game would let the player pick among equally good approaches). When the monster
/// has nobody to attack the result is a single move with <see cref="Focus"/> and <see cref="AttackLocation"/> = -1 whose only destination
/// is the hex it already stands on.
/// </summary>
public sealed record MonsterMove(
    int Focus,
    int AttackLocation,
    IReadOnlyList<int> Destinations,
    HexSet Targets,
    IReadOnlyList<HexSet> AoePatterns);
