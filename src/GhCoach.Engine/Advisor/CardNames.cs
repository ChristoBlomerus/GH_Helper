using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>How the advisors and the tiles name an ability card.</summary>
public static class CardNames
{
    /// <summary>The card's English name; a key the language files don't have would read like <c>ABILITY_CARD_X</c>, so it says the ID instead.</summary>
    public static string Of(RulesDatabase rules, AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(card);
        return rules.Text.Lookup(card.NameKey) is not null ? rules.DisplayName(card.NameKey) : $"Card {card.Id}";
    }
}
