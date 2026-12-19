using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>
/// The monsters' ability decks of an episode, each shuffled into an order that follows from the episode's seed (§3x, decision 2). Only this
/// holds the order: a player is told a card once it is drawn.
/// </summary>
internal sealed class MonsterPiles
{
    private readonly RulesDatabase _rules;
    private readonly int _seed;
    private readonly Dictionary<string, ImmutableArray<int>> _full = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _left = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _shuffles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _drawn = new(StringComparer.Ordinal);

    /// <param name="draws">The decks of the monsters on the board as the room starts, with the cards each has left.</param>
    public MonsterPiles(RulesDatabase rules, MonsterDraws draws, LiveBoard board, int seed)
    {
        _rules = rules;
        _seed = seed;
        foreach (var monster in board.Figures.Where(RoomStart.IsEnemy))
        {
            var deck = DeckOf(monster.ClassId);
            if (!draws.Left.TryGetValue(deck, out var left) || _left.ContainsKey(deck))
                continue;
            _full[deck] = rules.Monsters[monster.ClassId].AbilityCardIds;
            _left[deck] = Shuffled(deck, left);
        }
    }

    /// <summary>The top card of each deck whose monsters are on the board, by monster class.</summary>
    public ImmutableDictionary<string, int> Draw(LiveBoard board)
    {
        var cards = ImmutableDictionary.CreateBuilder<string, int>(StringComparer.Ordinal);
        foreach (var classId in board.Figures.Where(RoomStart.IsEnemy).Select(figure => figure.ClassId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var deck = DeckOf(classId);
            if (!_left.TryGetValue(deck, out var left))
                continue;
            cards[classId] = left[0];
            _drawn.Add(deck);
        }
        return cards.ToImmutable();
    }

    /// <summary>Takes the round's cards off their decks, and shuffles a deck whose card has the shuffle mark or that has none left.</summary>
    public void EndRound()
    {
        foreach (var deck in _drawn.Order(StringComparer.Ordinal))
        {
            var left = _left[deck];
            var card = left[0];
            left.RemoveAt(0);
            if (left.Count == 0 || (_rules.MonsterCards.TryGetValue(card, out var known) && known.Shuffle))
                _left[deck] = Shuffled(deck, _full[deck]);
        }
        _drawn.Clear();
    }

    private string DeckOf(string classId) =>
        _rules.Monsters.TryGetValue(classId, out var monster) ? monster.NonEliteVariantId ?? monster.Id : classId;

    private List<int> Shuffled(string deck, IEnumerable<int> cards)
    {
        _shuffles[deck] = _shuffles.GetValueOrDefault(deck) + 1;
        var order = cards.ToArray();
        new Random(Seeds.Of(_seed, deck, _shuffles[deck])).Shuffle(order);
        return [.. order];
    }
}

/// <summary>Seeds that are the same from one run of the program to the next, which a string's own hash code is not.</summary>
internal static class Seeds
{
    public static int Of(int seed, string what, int count)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var letter in $"{seed}|{what}|{count}")
                hash = (hash ^ letter) * 16777619u;
            return (int)hash;
        }
    }
}
