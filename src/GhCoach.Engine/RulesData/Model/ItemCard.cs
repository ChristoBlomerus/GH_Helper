namespace GhCoach.Engine.RulesData.Model;

/// <summary>An item (<c>Parser: ItemCard</c>). Its effects stay in <c>Raw</c> until the engine needs them typed.</summary>
public sealed record ItemCard(
    int Id,
    string StringId,
    string NameKey,
    string Slot,
    string Usage,
    string Trigger,
    string Rarity,
    int Cost,
    int TotalInGame,
    int? ProsperityRequirement,
    YMapping Raw);
