using System.Collections.Immutable;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>What using one half of a card is worth, before the board is considered (docs/phase-3-plan.md, P3-M2).</summary>
/// <param name="Damage">Expected damage to one target, from the cards left in the modifier deck; the printed number when no deck is known.</param>
/// <param name="Heal">Healing, as printed.</param>
/// <param name="Shield">Shield, as printed.</param>
/// <param name="Retaliate">Retaliate, as printed.</param>
/// <param name="Move">Movement, as printed.</param>
/// <param name="LostTurns">The card-playing turns this half costs by sending the card to the lost pile (<see cref="StaminaMath.LostCardCost"/>); 0 when it is discarded.</param>
/// <param name="Unpriced">Types of effect on this half that have no price here (conditions, summons, active bonuses…), each once, so the advisor can say what it left out.</param>
public sealed record HalfValue(
    double Damage,
    double Heal,
    double Shield,
    double Retaliate,
    int Move,
    int LostTurns,
    ImmutableArray<string> Unpriced);

public sealed record CardValue(int CardId, HalfValue Top, HalfValue Bottom);

/// <summary>
/// Prices a card's two halves in the plain terms a player compares them in. It does not know where anyone stands, so damage is per target
/// and nothing about reach or line of sight is counted; the turn search (P3-M4) puts the board back in. The attacker's own bonuses (perks,
/// items, active bonuses) are not added either.
/// </summary>
public static class CardValues
{
    /// <param name="deck">The cards the next draw comes from (<c>DeckSummarizer.DrawGroups</c>); empty when unknown.</param>
    /// <param name="hand">Cards in hand now, for the stamina cost of a lost half.</param>
    /// <param name="discard">Cards in the discard pile now (cards played this round count as discarded).</param>
    public static CardValue Of(AbilityCard card, ImmutableArray<DeckGroup> deck, int hand, int discard)
    {
        ArgumentNullException.ThrowIfNull(card);
        var lostCost = StaminaMath.LostCardCost(hand, discard);
        return new CardValue(
            card.Id,
            Half(card.Top, card.TopPile, deck, lostCost),
            Half(card.Bottom, card.BottomPile, deck, lostCost));
    }

    private static HalfValue Half(CardHalf half, CardPile pile, ImmutableArray<DeckGroup> deck, int lostCost)
    {
        double damage = 0, heal = 0, shield = 0, retaliate = 0;
        var move = 0;
        var unpriced = new List<string>();
        foreach (var effect in CardEffects.Leaves(CardEffects.Of(half)))
        {
            switch (effect.Type)
            {
                case "Attack":
                    damage += ExpectedAttack(effect.Amount, deck);
                    break;
                case "Damage":
                    damage += effect.Amount;
                    break;
                case "Heal":
                    heal += effect.Amount;
                    break;
                case "Shield":
                    shield += effect.Amount;
                    break;
                case "Retaliate":
                    retaliate += effect.Amount;
                    break;
                case "Move":
                    move += effect.Amount;
                    break;
                default:
                    if (!unpriced.Contains(effect.Type))
                        unpriced.Add(effect.Type);
                    break;
            }
        }
        return new HalfValue(damage, heal, shield, retaliate, move, pile == CardPile.Discard ? 0 : lostCost, [.. unpriced]);
    }

    private static double ExpectedAttack(int amount, ImmutableArray<DeckGroup> deck) =>
        deck.IsDefaultOrEmpty ? amount : ModifierDeckOdds.Attack(deck, Math.Max(0, amount), AttackAdvantage.None).Expected;
}
