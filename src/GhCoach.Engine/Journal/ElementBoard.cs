using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>The column an element stands in; it can be used up while it is not <see cref="Inert"/>.</summary>
public enum ElementStrength
{
    Inert,
    Waning,
    Strong,
}

/// <summary>
/// The elements on the board (docs/phase-3-completion-plan.md §3o): each one's column, and what the turn being taken has infused, which is
/// Strong only once that turn ends (<c>ElementInfusionBoardManager.cs:97-135, 205-223</c>). The default value is a board with every element
/// Inert.
/// </summary>
public readonly record struct ElementBoard
{
    /// <summary>A consume that names no element in particular.</summary>
    public const string Any = "Any";

    private const int BitsPerColumn = 2;
    private const int ColumnMask = (1 << BitsPerColumn) - 1;

    private readonly int _columns;
    private readonly int _pending;

    private ElementBoard(int columns, int pending)
    {
        _columns = columns;
        _pending = pending;
    }

    /// <summary>The six elements, in the order the game lays them out.</summary>
    public static ImmutableArray<string> Names { get; } = ["Fire", "Ice", "Air", "Earth", "Light", "Dark"];

    public static ElementBoard None => default;

    /// <summary>The board as a <c>live</c> line writes it: element name to column name.</summary>
    public static ElementBoard From(JsonElement line)
    {
        if (!line.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Object)
            return None;

        var board = None;
        foreach (var pair in elements.EnumerateObject())
        {
            if (pair.Value.ValueKind == JsonValueKind.String && Enum.TryParse<ElementStrength>(pair.Value.GetString(), out var strength))
                board = board.With(pair.Name, strength);
        }
        return board;
    }

    public ElementStrength Of(string element)
    {
        var at = Names.IndexOf(element);
        return at < 0 ? ElementStrength.Inert : (ElementStrength)((_columns >> (at * BitsPerColumn)) & ColumnMask);
    }

    public bool IsAvailable(string element) => Of(element) != ElementStrength.Inert;

    /// <summary>The elements that can be used up now.</summary>
    public IEnumerable<string> Available()
    {
        var board = this;
        return Names.Where(board.IsAvailable);
    }

    public ElementBoard With(string element, ElementStrength strength)
    {
        var at = Names.IndexOf(element);
        if (at < 0)
            return this;
        var shift = at * BitsPerColumn;
        return new ElementBoard((_columns & ~(ColumnMask << shift)) | ((int)strength << shift), _pending);
    }

    public ElementBoard Consume(string element) => With(element, ElementStrength.Inert);

    /// <summary>The element infused by the turn being taken: it lands when the turn ends.</summary>
    public ElementBoard Infuse(string element)
    {
        var at = Names.IndexOf(element);
        return at < 0 ? this : new ElementBoard(_columns, _pending | (1 << at));
    }

    public ElementBoard EndTurn()
    {
        var board = new ElementBoard(_columns, 0);
        for (var at = 0; at < Names.Length; at++)
        {
            if ((_pending & (1 << at)) != 0)
                board = board.With(Names[at], ElementStrength.Strong);
        }
        return board;
    }

    /// <summary>The board at the start of the next round: what waits to land lands, then every element falls one column.</summary>
    public ElementBoard EndRound()
    {
        var board = EndTurn();
        foreach (var element in Names)
        {
            if (board.IsAvailable(element))
                board = board.With(element, board.Of(element) - 1);
        }
        return board;
    }

    /// <summary>
    /// Every way the elements a consume names can be taken from those there, each as the names taken: the named ones first, then what
    /// <c>Any</c> takes, one combination at a time. None when they are not all there.
    /// </summary>
    public IEnumerable<ImmutableArray<string>> WaysToTake(ImmutableArray<string> named)
    {
        var board = this;
        ImmutableArray<string> fixedOnes = [.. named.Where(element => element != Any)];
        if (!fixedOnes.All(board.IsAvailable) || fixedOnes.Distinct().Count() != fixedOnes.Length)
            return [];

        ImmutableArray<string> rest = [.. board.Available().Where(element => !fixedOnes.Contains(element))];
        return Chosen(rest, named.Length - fixedOnes.Length, 0).Select(chosen => fixedOnes.AddRange(chosen));
    }

    /// <summary>Every combination of <paramref name="count"/> of the elements from <paramref name="from"/> on, in their order.</summary>
    private static IEnumerable<ImmutableArray<string>> Chosen(ImmutableArray<string> elements, int count, int from)
    {
        if (count == 0)
        {
            yield return [];
            yield break;
        }
        for (var at = from; at <= elements.Length - count; at++)
        {
            foreach (var others in Chosen(elements, count - 1, at + 1))
                yield return others.Insert(0, elements[at]);
        }
    }

    /// <summary>The board written out, to follow what a cache tells boards apart by; empty when nothing is there or on its way.</summary>
    public string Key() => _columns == 0 && _pending == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"~e{_columns}.{_pending}");
}
