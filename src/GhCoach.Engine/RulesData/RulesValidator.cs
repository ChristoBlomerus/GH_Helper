using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Cross-reference and shape checks over a loaded database. Problems become diagnostics; nothing throws.</summary>
internal static class RulesValidator
{
    public static IEnumerable<ImportIssue> Validate(RulesDatabase db) =>
        CheckCards(db).Concat(CheckMonsters(db)).Concat(CheckDecks(db)).Concat(CheckPerks(db));

    private static IEnumerable<ImportIssue> CheckCards(RulesDatabase db)
    {
        foreach (var card in db.AbilityCards.Values)
        {
            var source = $"AbilityCard {card.Id}";
            if (!db.Classes.ContainsKey(card.ClassId))
                yield return Broken(source, $"class '{card.ClassId}'");
            foreach (var ability in card.Top.Abilities.Concat(card.Bottom.Abilities).Where(a => a.HasUnexpectedShape))
                yield return Shape(source, ability);
        }
    }

    private static IEnumerable<ImportIssue> CheckMonsters(RulesDatabase db)
    {
        foreach (var monster in db.Monsters.Values)
        {
            var source = $"Enemy {monster.Id}";
            foreach (var cardId in monster.AbilityCardIds.Where(candidate => !db.MonsterCards.ContainsKey(candidate)))
                yield return Broken(source, $"monster card {cardId}");
            if (monster.NonEliteVariantId is { } normal && !db.Monsters.ContainsKey(normal))
                yield return Broken(source, $"normal variant '{normal}'");
        }
        foreach (var card in db.MonsterCards.Values)
        {
            foreach (var ability in card.Abilities.Where(a => a.HasUnexpectedShape))
                yield return Shape($"EnemyCard {card.Id}", ability);
        }
    }

    private static IEnumerable<ImportIssue> CheckDecks(RulesDatabase db) =>
        from deck in db.ModifierDecks.Values
        from entry in deck.Cards
        where !db.Modifiers.ContainsKey(entry.CardName)
        select Broken($"AttackModifierDeck {deck.Name}", $"modifier '{entry.CardName}'");

    private static IEnumerable<ImportIssue> CheckPerks(RulesDatabase db)
    {
        foreach (var perk in db.Perks.Values)
        {
            var source = $"Perk {perk.Id}";
            if (!db.Classes.ContainsKey(perk.ClassId))
                yield return Broken(source, $"class '{perk.ClassId}'");
            foreach (var cardName in perk.CardsToAdd.Concat(perk.CardsToRemove).Where(candidate => !db.Modifiers.ContainsKey(candidate)))
                yield return Broken(source, $"modifier '{cardName}'");
        }
    }

    private static ImportIssue Broken(string source, string target) =>
        new(IssueKind.BrokenReference, source, $"Points at {target}, which isn't loaded.");

    private static ImportIssue Shape(string source, Ability ability) =>
        new(IssueKind.UnexpectedAbilityShape, source,
            $"Ability '{ability.Name}' has no key that sets its type (keys: {string.Join(", ", ability.Body.Entries.Select(entry => entry.Key))}).");
}
