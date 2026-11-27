namespace GhCoach.Engine.RulesData.Model;

/// <summary>
/// The game's own weight for a monster type when it builds Guildmaster rooms (<c>MonsterData</c> → <c>Threats</c>).
/// A prior for the threat model, not expected damage.
/// </summary>
public sealed record MonsterThreat(string MonsterId, int Normal, int Elite);
