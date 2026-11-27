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
