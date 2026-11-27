namespace GhCoach.Engine.RulesData.Model;

/// <summary>How a formula's result becomes a whole number (the game's <c>EStatIsBasedOnXRoundingType</c>).</summary>
public enum FormulaRounding
{
    /// <summary>Half away from zero: 2.5 → 3. The game's default.</summary>
    RoundOff,
    ToFloor,
    ToCeil,
}

/// <summary>
/// A stat computed from game state (<c>StatIsBasedOnX</c>), such as boss HP = <c>Multiplier</c> × party size.
/// Fields and defaults follow the game's parser (docs/game-internals.md §5.3).
/// </summary>
/// <param name="BasedOn">The variable the stat depends on, e.g. <c>InitialPlayerCharacterCount</c> or <c>ActorCount</c>.</param>
/// <param name="Multiplier">The formula's X.</param>
/// <param name="SecondVariable">The formula's Y.</param>
/// <param name="AddTo">True when the result is added to the plain stat instead of replacing it.</param>
/// <param name="MinValue">Lower clamp, applied after rounding.</param>
/// <param name="MaxValue">Upper clamp, applied after the lower one, so it wins if the two cross (as in the game).</param>
/// <param name="Raw">The whole formula map, kept for fields such as <c>Filter</c>.</param>
public sealed record StatFormula(
    string BasedOn,
    double Multiplier,
    double SecondVariable,
    FormulaRounding Rounding,
    bool AddTo,
    int MinValue,
    int MaxValue,
    YMapping Raw)
{
    /// <summary>
    /// The formula's value for a party size and scenario level, rounded and clamped as the game does.
    /// Null when it depends on live state (actor counts, hexes moved, …): use the value from game state then.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="partySize"/> is less than 1, or <paramref name="level"/> is negative.</exception>
    public int? Evaluate(int partySize, int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(partySize, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(level);

        // The game computes in float; matching it keeps the results identical at rounding edges.
        float x = (float)Multiplier, y = (float)SecondVariable, characters = partySize;
        float? value = BasedOn switch
        {
            "InitialPlayerCharacterCount" => characters * x,
            "XAddedToYTimesLevel" => x + (int)Math.Round(y * level), // the game's inner Math.Round rounds half to even
            "InitialPlayerCharacterCountMinusYTimesX" => x * (characters - y),
            _ => null,
        };
        return value is { } result ? Math.Min(MaxValue, Math.Max(MinValue, Round(result))) : null;
    }

    /// <summary>The stat for a party and level: the formula's value, or the plain stat plus it when <see cref="AddTo"/> is set; never below 0.</summary>
    /// <remarks>This is how the game applies formulas to Health, Shield, Retaliate, RetaliateRange and Pierce.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="partySize"/> is less than 1, or <paramref name="level"/> is negative.</exception>
    public int? ApplyTo(int plainValue, int partySize, int level) =>
        Evaluate(partySize, level) is { } value ? Math.Max(0, (AddTo ? plainValue : 0) + value) : null;

    private int Round(double value) => Rounding switch
    {
        FormulaRounding.ToFloor => (int)Math.Floor(value),
        FormulaRounding.ToCeil => (int)Math.Ceiling(value),
        _ => (int)Math.Round(value, MidpointRounding.AwayFromZero),
    };
}
