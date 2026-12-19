using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Draws a class ability card as data (docs/phase-4-plan.md §4d, decision 4): from the export's <c>Layout:</c> block and its language
/// file, the rows of each half as words, icons and numbers. The overlay shows the card from this, so any card the advice names can be seen.
/// </summary>
/// <remarks>
/// A row is text with marks: <c>$Key$</c> is a language key (its text may carry marks too), <c>*Ability*</c> and <c>*Ability.Range*</c> are
/// amounts read from the half's own abilities (found wherever they sit, a command's nested ones included), <c>@Ability@</c> marks an
/// enhancement slot and is dropped, <c>&lt;sprite name=X&gt;</c> is an icon, <c>£Area£</c> is a picture the face names, and the other
/// <c>&lt;…&gt;</c> are text-formatting tags. A number that can't be found is written <c>?</c>, so a missing figure is seen, not guessed.
/// </remarks>
public static partial class CardFaces
{
    /// <summary>A language text may itself hold language keys; this many levels are followed.</summary>
    private const int MaxLanguageDepth = 3;

    private const string UnknownAmount = "?";

    [GeneratedRegex(@"\$(?<key>[^$]+)\$|\*(?<amount>[^*]+)\*|@[^@]*@|<sprite name=(?<icon>[^>]+)>|£(?<picture>[^£]*)£|<[^>]*>")]
    private static partial Regex Token();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>The faces of a class's cards, in card ID order.</summary>
    public static ImmutableArray<CardFace> OfClass(RulesDatabase rules, string classId)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return [.. rules.CardsOf(classId).Select(card => Of(card, rules.Text))];
    }

    public static CardFace Of(AbilityCard card, LocalizationTable text)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(text);
        return new CardFace(
            card.Id,
            text.Lookup(card.NameKey) is not null ? text.DisplayName(card.NameKey) : $"Card {card.Id}", // as CardNames.Of: a missing key says the ID, not ABILITY_CARD_X
            card.Level,
            card.Initiative,
            Half(card.Top, card.TopPile, LayoutOf(card, "Top"), text),
            Half(card.Bottom, card.BottomPile, LayoutOf(card, "Bottom"), text));
    }

    private static ImmutableArray<YNode> LayoutOf(AbilityCard card, string half) =>
        card.Layout?[half] is YSequence sequence ? sequence.Items : [];

    private static FaceHalf Half(CardHalf half, CardPile pile, ImmutableArray<YNode> layout, LocalizationTable text)
    {
        var builder = new HalfBuilder(half, text);
        foreach (var entry in layout)
            builder.Read(entry);
        return new FaceHalf(pile, builder.Persistent, builder.RoundBonus, builder.Xp, builder.Tracker, [.. builder.Rows]);
    }

    /// <summary>Reads one half's layout entries into rows and the marks beside them.</summary>
    private sealed class HalfBuilder(CardHalf half, LocalizationTable text)
    {
        public List<ImmutableArray<FaceSegment>> Rows { get; } = [];

        private bool _active;
        private bool _persistentDuration;

        /// <summary>The half stays on the board: an active bonus, song, doom or augment, or a persistent duration, unless it only lasts the round.</summary>
        public bool Persistent => !RoundBonus && (_active || _persistentDuration);

        public bool RoundBonus { get; private set; }

        public int Xp { get; private set; } = half.Xp;

        public int Tracker { get; private set; }

        public void Read(YNode? entry)
        {
            switch (entry)
            {
                case YSequence sequence:
                    foreach (var item in sequence.Items)
                        Read(item);
                    break;
                case YScalar scalar:
                    AddRow(scalar.Value);
                    break;
                case YMapping map:
                    foreach (var (key, value) in map.Entries)
                        ReadEntry(key, value);
                    break;
            }
        }

        private void ReadEntry(string key, YNode value)
        {
            switch (key)
            {
                case "Row" or "Column": // a text, a picture such as the area, or a list of entries side by side (a row of columns)
                    Read(value);
                    break;
                case "Active" or "Song" or "Doom" or "Augment":
                    _active = true;
                    Read(LayoutOf(value));
                    break;
                case "Consume":
                    Read(value is YMapping consume ? consume["Text"] : null);
                    break;
                case "Summon" when value is YMapping summon:
                    AddSummon(summon);
                    break;
                case "XP" when value is YScalar xp && YNodeExtensions.TryParseInt(xp.Value, out var number):
                    Xp = Math.Max(Xp, number);
                    break;
                case "XPTracker" when value is YScalar ability:
                    Tracker = Math.Max(Tracker, TrackerOf(ability.Value.Trim()));
                    break;
                case "Infuse" when value is YScalar element:
                    Rows.Add([FaceSegment.Text("Infuse"), FaceSegment.Icon(element.Value.Trim())]);
                    break;
                case "Duration" when value is YScalar duration:
                    RoundBonus |= duration.Value.Trim().Equals("Round", StringComparison.OrdinalIgnoreCase);
                    _persistentDuration |= duration.Value.Trim().Equals("Persistent", StringComparison.OrdinalIgnoreCase);
                    break;
                case "Command":
                    Rows.Add([FaceSegment.Text("Command")]);
                    break;
            }
        }

        /// <summary>What an active entry shows: its <c>Layout</c>, or the layout of its bonus or its list line. A plain text stands for itself.</summary>
        private static YNode? LayoutOf(YNode value) =>
            value is YMapping map ? map["Layout"] ?? map["ActiveBonusLayout"] ?? map["ListLayout"] : value;

        /// <summary>A summon row: a summon icon and the summon's name, then the card's own words about it.</summary>
        private void AddSummon(YMapping summon)
        {
            var segments = new List<FaceSegment> { FaceSegment.Icon("Summon") };
            if (summon.Str("SummonName") is { Length: > 0 } name)
                Tokenise(name, segments, 0);
            Rows.Add([.. segments]);
            Read(summon["SpecialText"]);
        }

        private void AddRow(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return;
            var segments = new List<FaceSegment>();
            Tokenise(source, segments, 0);
            if (segments.Count > 0)
                Rows.Add([.. segments]);
        }

        private void Tokenise(string source, List<FaceSegment> output, int depth)
        {
            var position = 0;
            foreach (Match token in Token().Matches(source))
            {
                AddText(output, source[position..token.Index]);
                position = token.Index + token.Length;
                if (token.Groups["key"].Success)
                    AddKey(token.Groups["key"].Value, output, depth);
                else if (token.Groups["amount"].Success)
                    output.Add(FaceSegment.Amount(AmountOf(token.Groups["amount"].Value)));
                else if (token.Groups["icon"].Success)
                    output.Add(FaceSegment.Icon(token.Groups["icon"].Value.Trim()));
                else if (token.Groups["picture"].Success)
                    AddText(output, token.Groups["picture"].Value);
                // An enhancement slot (@…@) or a formatting tag: nothing to show.
            }
            AddText(output, source[position..]);
        }

        private void AddKey(string key, List<FaceSegment> output, int depth)
        {
            var words = text.Lookup(key);
            if (words is null)
                AddText(output, key);
            else if (depth < MaxLanguageDepth)
                Tokenise(words, output, depth + 1);
            else
                AddText(output, RichText.Strip(words));
        }

        /// <summary>Adds words to the row, joined to the words before them: spacing around marks means nothing in a segmented row.</summary>
        private static void AddText(List<FaceSegment> output, string raw)
        {
            var piece = Spaces().Replace(raw, " ").Trim();
            if (piece.Length == 0)
                return;
            if (output.Count > 0 && output[^1].Kind == FaceSegmentKind.Text)
            {
                var joiner = ",.;:)!?".Contains(piece[0]) ? string.Empty : " ";
                output[^1] = FaceSegment.Text(output[^1].Value + joiner + piece);
            }
            else
            {
                output.Add(FaceSegment.Text(piece));
            }
        }

        /// <summary>The number for <c>Ability</c> (its amount) or <c>Ability.Member</c> (such as <c>Range</c>), or <c>?</c>.</summary>
        private string AmountOf(string reference)
        {
            var parts = reference.Trim().Split('.', 2);
            if (Find(half.Raw, parts[0]) is not { } body)
                return UnknownAmount;
            try
            {
                var number = parts.Length == 1
                    ? OwnAmount(AbilityParser.Parse(parts[0], body))
                    : (Holding(body, parts[1]) ?? body).Int(parts[1]);
                return number?.ToString(CultureInfo.InvariantCulture) ?? UnknownAmount;
            }
            catch (RulesDataException)
            {
                return UnknownAmount;
            }
        }

        /// <summary>The number of boxes in the XP tracker the ability <paramref name="name"/> carries; 0 when it can't be found.</summary>
        private int TrackerOf(string name)
        {
            if (Find(half.Raw, name) is not { } body || Holding(body, "XPTracker") is not { } holder)
                return 0;
            try
            {
                return holder.IntList("XPTracker").Length;
            }
            catch (RulesDataException)
            {
                return 0;
            }
        }
    }

    /// <summary>
    /// An ability's number. A type with extra data (<c>Loot: 1</c> beside <c>LootData:</c>) reads its number from the later key, so
    /// when that has none, the number is the one written under the type's own key.
    /// </summary>
    private static int? OwnAmount(Ability ability) =>
        ability.Amount ?? (ability.Type is { } type ? ability.Body.Int(type) : null);

    /// <summary>The first mapping under <paramref name="node"/> that is the value of a key <paramref name="name"/>, at any depth.</summary>
    private static YMapping? Find(YNode node, string name)
    {
        switch (node)
        {
            case YMapping map:
                foreach (var (key, value) in map.Entries)
                {
                    if (key == name && value is YMapping found)
                        return found;
                    if (Find(value, name) is { } deeper)
                        return deeper;
                }
                return null;
            case YSequence sequence:
                return sequence.Items.Select(item => Find(item, name)).FirstOrDefault(found => found is not null);
            default:
                return null;
        }
    }

    /// <summary>The first mapping at or under <paramref name="node"/> that has a key <paramref name="key"/>, at any depth.</summary>
    private static YMapping? Holding(YNode node, string key)
    {
        switch (node)
        {
            case YMapping map:
                if (map[key] is not null)
                    return map;
                return map.Entries.Select(entry => Holding(entry.Value, key)).FirstOrDefault(found => found is not null);
            case YSequence sequence:
                return sequence.Items.Select(item => Holding(item, key)).FirstOrDefault(found => found is not null);
            default:
                return null;
        }
    }
}
