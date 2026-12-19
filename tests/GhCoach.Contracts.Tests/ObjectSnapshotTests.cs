using GhCoach.Contracts;

namespace GhCoach.Contracts.Tests;

/// <summary>Turns a game event object into one JSON line by reading its public members (docs/game-internals.md §4.4).</summary>
public sealed class ObjectSnapshotTests
{
    private enum Kind
    {
        Damage,
        Heal,
    }

    private sealed class Sample
    {
        public int Round { get; set; } = 3;

        public string Name { get; set; } = "Inox \"Guard\"\n";

        public bool Avoided { get; set; }

        public double Ratio { get; set; } = 1.5;

        public Kind Type { get; set; } = Kind.Heal;

        public string? Missing { get; set; }

        public List<string> Tags { get; set; } = ["a", "b"];

        public int[] Numbers { get; set; } = [1, 2];

        public Sample? Inner { get; set; }

        public int Field = 7;

        public int Throws => throw new InvalidOperationException("boom");

        public string UnusedStrings { get; set; } = "hidden";

        private int Secret { get; set; } = 9;

        public int ReadSecret() => Secret;
    }

    private static string Json(object source, Func<string, bool>? exclude = null) => ObjectSnapshot.ToJson(source, exclude);

    [Fact]
    public void Writes_primitives_enums_and_fields_and_names_the_type()
    {
        var json = Json(new Sample());

        Assert.StartsWith("{\"$type\":\"Sample\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Round\":3", json, StringComparison.Ordinal);
        Assert.Contains("\"Avoided\":false", json, StringComparison.Ordinal);
        Assert.Contains("\"Ratio\":1.5", json, StringComparison.Ordinal);
        Assert.Contains("\"Type\":\"Heal\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Field\":7", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Escapes_strings()
    {
        Assert.Contains("\"Name\":\"Inox \\\"Guard\\\"\\n\"", Json(new Sample()), StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_lists_and_arrays_of_plain_values()
    {
        var json = Json(new Sample());

        Assert.Contains("\"Tags\":[\"a\",\"b\"]", json, StringComparison.Ordinal);
        Assert.Contains("\"Numbers\":[1,2]", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Omits_nulls_nested_objects_private_members_and_getters_that_throw()
    {
        var json = Json(new Sample { Inner = new Sample() });

        Assert.DoesNotContain("Missing", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Inner", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Throws", json, StringComparison.Ordinal);
    }

    private sealed class WithComputed
    {
        public static int Calls;

        public int Plain { get; set; } = 1;

        public int Computed
        {
            get
            {
                Calls++;
                return 2;
            }
        }
    }

    [Fact]
    public void Never_calls_getters_that_run_code()
    {
        WithComputed.Calls = 0;

        var json = Json(new WithComputed());

        Assert.Equal(0, WithComputed.Calls);
        Assert.Contains("\"Plain\":1", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Computed\"", json, StringComparison.Ordinal);
    }

    private sealed class WithChangingList
    {
        public IEnumerable<int> Lazy => throw new InvalidOperationException("Collection was modified");

        public List<int> Items { get; set; } = [1];

        public IEnumerable<int> Sequence { get; set; } = Enumerable.Range(0, 3).Select(i => i == 1 ? throw new InvalidOperationException("Collection was modified") : i);
    }

    [Fact]
    public void Skips_lazy_sequences_and_lists_that_fail_while_being_read()
    {
        var json = Json(new WithChangingList());

        Assert.Contains("\"Items\":[1]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Lazy", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Sequence", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Drops_members_the_caller_excludes()
    {
        var json = Json(new Sample(), name => name.StartsWith("Unused", StringComparison.Ordinal));

        Assert.DoesNotContain("UnusedStrings", json, StringComparison.Ordinal);
        Assert.Contains("\"Round\":3", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_long_lists()
    {
        var json = Json(new Sample { Numbers = [.. Enumerable.Range(0, 500)] });

        Assert.Equal(ObjectSnapshot.MaxListItems, json.Split("\"Numbers\":[")[1].Split(']')[0].Split(',').Length);
    }

    // The shapes of docs/phase-4-plan.md §4c, decision 6. The classes are named as the game's types are, because the plugin matches by name.

    private sealed class TileIndex
    {
        public int X;

        public int Y;
    }

    private enum Condition
    {
        Poison,
        Wound,
    }

    private sealed class NegativeConditionPair
    {
        public Condition NegativeCondition;

        public int RoundDuration = 2;
    }

    private sealed class PushedActorStats
    {
        public string Name = "Jane's Hero";

        public int DistanceMoved;

        public TileIndex? MovedFromPoint;

        public TileIndex? MovedToPoint;
    }

    private sealed class MoveEvent
    {
        public TileIndex MovedFromPoint { get; set; } = new() { X = 2, Y = 5 };

        public TileIndex MovedToPoint { get; set; } = new() { X = 4, Y = 5 };

        public int TilesMoved { get; set; } = 2;
    }

    private sealed class PushEvent
    {
        public List<PushedActorStats> ActorsDistanceMoved { get; set; } = [];
    }

    private sealed class ConditionEvent
    {
        public List<NegativeConditionPair> NegativeConditions { get; set; } = [];
    }

    private static PushedActorStats Push(int distance, TileIndex? from, TileIndex? to) =>
        new() { DistanceMoved = distance, MovedFromPoint = from, MovedToPoint = to };

    [Fact]
    public void Writes_the_two_hexes_of_a_move_as_x_and_y()
    {
        var json = Json(new MoveEvent());

        Assert.Contains("\"MovedFromPoint\":[2,5]", json, StringComparison.Ordinal);
        Assert.Contains("\"MovedToPoint\":[4,5]", json, StringComparison.Ordinal);
        Assert.Contains("\"TilesMoved\":2", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_a_push_as_distance_and_two_hexes_and_never_the_name()
    {
        var json = Json(new PushEvent
        {
            ActorsDistanceMoved =
            [
                Push(1, new TileIndex { X = 3, Y = 3 }, new TileIndex { X = 4, Y = 3 }),
                Push(2, new TileIndex { X = 6, Y = 1 }, new TileIndex { X = 6, Y = 3 }),
            ],
        });

        Assert.Contains("\"ActorsDistanceMoved\":[[1,[3,3],[4,3]],[2,[6,1],[6,3]]]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Jane", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Name", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_null_for_a_pushed_hex_that_cant_be_read_and_keeps_the_distance()
    {
        var json = Json(new PushEvent { ActorsDistanceMoved = [Push(1, null, new TileIndex { X = 4, Y = 3 })] });

        Assert.Contains("\"ActorsDistanceMoved\":[[1,null,[4,3]]]", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_each_condition_by_its_name_without_its_duration()
    {
        var json = Json(new ConditionEvent
        {
            NegativeConditions =
            [
                new NegativeConditionPair { NegativeCondition = Condition.Poison, RoundDuration = 3 },
                new NegativeConditionPair { NegativeCondition = Condition.Wound },
            ],
        });

        Assert.Contains("\"NegativeConditions\":[\"Poison\",\"Wound\"]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("RoundDuration", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_an_empty_list_of_conditions_as_an_empty_list()
    {
        Assert.Contains("\"NegativeConditions\":[]", Json(new ConditionEvent()), StringComparison.Ordinal);
    }

    private sealed class MixedList
    {
        public List<object> Items { get; set; } = [new TileIndex { X = 1, Y = 1 }, new Sample()];
    }

    [Fact]
    public void Skips_a_list_that_holds_an_object_other_than_the_known_shapes()
    {
        Assert.DoesNotContain("Items", Json(new MixedList()), StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_a_long_list_of_conditions()
    {
        var json = Json(new ConditionEvent { NegativeConditions = [.. Enumerable.Range(0, 500).Select(_ => new NegativeConditionPair())] });

        Assert.Equal(ObjectSnapshot.MaxListItems, json.Split("\"NegativeConditions\":[")[1].Split(']')[0].Split(',').Length);
    }

    [Fact]
    public void Writes_infinity_and_nan_as_null_so_the_line_stays_valid_json()
    {
        var json = Json(new Sample { Ratio = double.PositiveInfinity });

        Assert.DoesNotContain("Infinity", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Output_is_a_single_line()
    {
        Assert.DoesNotContain('\n', Json(new Sample()));
    }

    [Fact]
    public void Quotes_and_escapes_a_string_literal()
    {
        Assert.Equal("\"a\\\"b\\\\c\\n\"", ObjectSnapshot.Quote("a\"b\\c\n"));
        Assert.Throws<ArgumentNullException>(() => ObjectSnapshot.Quote(null!));
    }

    [Fact]
    public void Rejects_a_null_source() =>
        Assert.Throws<ArgumentNullException>(() => ObjectSnapshot.ToJson(null!));
}
