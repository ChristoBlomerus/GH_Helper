using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>
/// What an episode does to a character's cards and items, on the same record the live line is read into. Each change gives a new record.
/// </summary>
internal sealed class CardPiles(RulesDatabase rules)
{
    private const int CardsNegatingFromDiscard = 2;
    private const string Spent = "Spent";

    /// <summary>The record with its piles set and its counts and health in step with them.</summary>
    public static LivePlayer With(
        LivePlayer player,
        ImmutableArray<int>? hand = null,
        ImmutableArray<int>? discard = null,
        ImmutableArray<int>? lost = null,
        ImmutableArray<int>? active = null,
        ImmutableArray<int>? round = null,
        int? health = null)
    {
        var (held, discarded, gone, up, played) =
            (hand ?? player.HandCards, discard ?? player.DiscardCards, lost ?? player.LostCards, active ?? player.ActiveCards, round ?? player.RoundCards);
        return player with
        {
            HandCards = held,
            HandCount = held.Length,
            DiscardCards = discarded,
            DiscardCount = discarded.Length,
            LostCards = gone,
            LostCount = gone.Length,
            ActiveCards = up,
            ActiveCount = up.Length,
            RoundCards = played,
            RoundCount = played.Length,
            Health = health ?? player.Health,
        };
    }

    /// <summary>
    /// A card lost instead of an attack that would take all the character's health (§3x, decision 3): the one in hand worth least, or with an
    /// empty hand the two discarded ones worth least. Null when the character has neither, and is exhausted.
    /// </summary>
    public LivePlayer? Negated(LivePlayer player)
    {
        if (!player.HandCards.IsEmpty)
        {
            var lost = Least(player, player.HandCards).First();
            return With(player, hand: player.HandCards.Remove(lost), lost: player.LostCards.Add(lost));
        }
        if (player.DiscardCards.Length < CardsNegatingFromDiscard)
            return null;
        var two = Least(player, player.DiscardCards).Take(CardsNegatingFromDiscard).ToImmutableArray();
        return With(player, discard: player.DiscardCards.RemoveRange(two), lost: player.LostCards.AddRange(two));
    }

    /// <summary>
    /// A short rest: a discarded card picked at random is lost and the rest come back to the hand. When it is one the character meant to play
    /// and it can afford the damage, it redraws, paying 1 health.
    /// </summary>
    public static LivePlayer ShortRested(LivePlayer player, IReadOnlyList<int> meant, Random dice)
    {
        var discard = player.DiscardCards;
        if (discard.IsEmpty)
            return player;
        var lost = discard[dice.Next(discard.Length)];
        var health = player.Health;
        if (meant.Contains(lost) && health > 1 && discard.Length > 1)
        {
            health--;
            var others = discard.Remove(lost);
            lost = others[dice.Next(others.Length)];
        }
        return With(player, hand: player.HandCards.AddRange(discard.Remove(lost)), discard: [], lost: player.LostCards.Add(lost), health: health) with
        {
            ShortRested = true,
        };
    }

    /// <summary>A long rest: one discarded card is lost, the rest come back to the hand, and spent items are ready again.</summary>
    /// <param name="loses">The card to lose; the one worth least when null or no longer discarded.</param>
    public LivePlayer LongRested(LivePlayer player, AbilityCard? loses)
    {
        var rested = player with { Items = Refreshed(player.Items) };
        if (player.DiscardCards.IsEmpty)
            return rested;
        var lost = loses is not null && player.DiscardCards.Contains(loses.Id) ? loses.Id : Least(player, player.DiscardCards).First();
        return With(rested, hand: player.HandCards.AddRange(player.DiscardCards.Remove(lost)), discard: [], lost: player.LostCards.Add(lost));
    }

    /// <summary>
    /// The piles after a turn: the two cards chosen, and any other the turn played from the hand, go to the lost pile when a half says so, on
    /// the board while their song is up, and are discarded otherwise. A song no longer up is discarded, lost cards a half brings back return,
    /// and cards paid to keep health from the ground are lost.
    /// </summary>
    /// <param name="turn">The turn taken; null when there was none, which discards the two cards.</param>
    /// <param name="songs">The songs of this character up when the round ends.</param>
    public LivePlayer Played(LivePlayer player, TurnOption? turn, ImmutableArray<BoardSong> songs)
    {
        var used = (turn?.Halves ?? []).GroupBy(half => half.CardId).ToDictionary(group => group.Key, group => group.Any(half => half.Loses));
        var singing = songs.Select(song => song.Song.CardId).ToHashSet();
        var (hand, discard, lost, active) = (player.HandCards, player.DiscardCards, player.LostCards, player.ActiveCards);

        foreach (var card in player.ActiveCards.Where(card => IsSong(card) && !singing.Contains(card)))
        {
            active = active.Remove(card);
            discard = discard.Add(card);
        }
        foreach (var card in player.RoundCards.Concat(used.Keys).Distinct())
        {
            if (!player.RoundCards.Contains(card))
            {
                if (!hand.Contains(card))
                    continue;
                hand = hand.Remove(card);
            }
            if (singing.Contains(card))
                active = active.Contains(card) ? active : active.Add(card);
            else if (used.GetValueOrDefault(card))
                lost = lost.Add(card);
            else
                discard = discard.Add(card);
        }

        var after = With(player, hand: hand, discard: discard, lost: lost, active: active, round: []);
        if (turn is null)
            return after;

        for (var paid = 0; paid < turn.GroundCards; paid++)
            after = Negated(after) ?? after;
        after = Recovered(after, turn.Halves.Sum(half => half.Value.Recovered), fromLost: true);
        after = Recovered(after, turn.Halves.Sum(half => half.Value.Discards), fromLost: false);
        return after with { Items = Used(after.Items, turn) };
    }

    /// <summary>The <paramref name="count"/> lost or discarded cards worth most, back in the hand.</summary>
    private LivePlayer Recovered(LivePlayer player, int count, bool fromLost)
    {
        var from = fromLost ? player.LostCards : player.DiscardCards;
        if (count <= 0 || from.IsEmpty)
            return player;
        var back = Least(player, from).Reverse().Take(count).ToImmutableArray();
        var left = from.RemoveRange(back);
        return fromLost
            ? With(player, hand: player.HandCards.AddRange(back), lost: left)
            : With(player, hand: player.HandCards.AddRange(back), discard: left);
    }

    /// <summary>The cards, the one worth least first.</summary>
    private IEnumerable<int> Least(LivePlayer player, ImmutableArray<int> cards)
    {
        var deck = TurnAdvisor.DeckOf(rules, [player], player.ClassId);
        return cards
            .OrderBy(id => rules.AbilityCards.TryGetValue(id, out var card) ? CardValues.Worth(card, deck, player.HandCount, player.DiscardCount) : default)
            .ThenBy(id => id);
    }

    private bool IsSong(int id) => rules.AbilityCards.TryGetValue(id, out var card) && SongReader.Of(card) is not null;

    private ImmutableArray<LiveItem>? Used(ImmutableArray<LiveItem>? items, TurnOption turn)
    {
        if (items is not { } carried)
            return items;
        var used = turn.Halves.SelectMany(half => half.Value.Used).Concat(turn.AfterItems).Select(use => use.Id).ToHashSet();
        return
        [
            .. carried.Select(item => used.Contains(item.Id) && UsageOf(item.Id) is { } usage and not ItemUsage.Unrestricted
                ? item with { State = usage.ToString() }
                : item),
        ];
    }

    private ItemUsage? UsageOf(int id) => rules.Items.Values.FirstOrDefault(card => card.Id == id) is { } card ? ItemKit.Read(card).Usage : null;

    private static ImmutableArray<LiveItem>? Refreshed(ImmutableArray<LiveItem>? items) =>
        items is { } carried ? [.. carried.Select(item => item.State == Spent ? item with { State = "Equipped" } : item)] : items;
}
