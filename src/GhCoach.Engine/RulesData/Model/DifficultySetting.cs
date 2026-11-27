namespace GhCoach.Engine.RulesData.Model;

/// <summary>One difficulty option (<c>Parser: Difficulty</c>).</summary>
/// <param name="Mode">"Campaign" or "Guildmaster".</param>
/// <param name="ScenarioLevelModifier">Added to the scenario level (Hard = +1).</param>
/// <param name="HeroHealthMultiplier">Multiplier on hero max HP (Healthy = 1.5).</param>
/// <param name="BlessCards">Bless cards added to each hero's deck.</param>
/// <param name="Threat">Guildmaster room threat multiplier, when set.</param>
public sealed record DifficultySetting(
    string Mode,
    string Key,
    string TextKey,
    int ScenarioLevelModifier,
    double HeroHealthMultiplier,
    int BlessCards,
    double? Threat,
    bool PositiveEffect);
