using System.Globalization;

namespace GhCoach.Engine.RulesData.Model;

public enum ModifierOperation
{
    Add,
    Multiply,
}

/// <summary>A modifier's effect on the attack value: <c>+1</c>, <c>-2</c>, <c>*2</c> (critical) or <c>*0</c> (null).</summary>
public readonly record struct ModifierMath(ModifierOperation Operation, int Value)
{
    public override string ToString() => Operation == ModifierOperation.Multiply
        ? $"*{Value.ToString(CultureInfo.InvariantCulture)}"
        : Value.ToString("+0;-0;+0", CultureInfo.InvariantCulture);
}

/// <summary>An attack modifier card (<c>Parser: AttackModifier</c>).</summary>
/// <param name="Shuffle">The deck reshuffles at round end after this card is drawn.</param>
/// <param name="Raw">The whole file, which keeps extra abilities and attack overrides.</param>
public sealed record AttackModifierCard(
    string Name,
    ModifierMath MathModifier,
    bool Shuffle,
    bool Rolling,
    bool IsBless,
    bool IsCurse,
    bool AddTarget,
    YMapping Raw)
{
    public bool IsNull => MathModifier == new ModifierMath(ModifierOperation.Multiply, 0);

    public bool IsCritical => MathModifier == new ModifierMath(ModifierOperation.Multiply, 2);
}
