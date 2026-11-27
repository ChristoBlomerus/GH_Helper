using System.Text;
using GhCoach.Host.Journal;

namespace GhCoach.Host.Tests.Journal;

/// <summary>Bytes in, complete lines out: the part of the journal follower that must survive any chunking (docs/phase-1-plan.md §3.1).</summary>
public sealed class LineSplitterTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void Returns_each_complete_line_and_keeps_the_partial_tail_for_later()
    {
        var splitter = new LineSplitter();

        var first = splitter.Append(Bytes("one\ntwo\nthr"));
        var second = splitter.Append(Bytes("ee\n"));

        Assert.Equal(["one", "two"], first);
        Assert.Equal(["three"], second);
    }

    [Fact]
    public void Returns_nothing_until_a_newline_arrives()
    {
        var splitter = new LineSplitter();

        Assert.Empty(splitter.Append(Bytes("no newline yet")));
        Assert.Equal(["no newline yet and now"], splitter.Append(Bytes(" and now\n")));
    }

    [Fact]
    public void Drops_the_carriage_return_of_windows_line_endings()
    {
        Assert.Equal(["a", "b"], new LineSplitter().Append(Bytes("a\r\nb\r\n")));
    }

    [Fact]
    public void Skips_blank_lines_without_counting_them_as_lines()
    {
        Assert.Equal(["a", "b"], new LineSplitter().Append(Bytes("a\n\n\r\nb\n")));
    }

    [Fact]
    public void Decodes_a_multi_byte_character_that_is_split_across_chunks()
    {
        var splitter = new LineSplitter();
        var bytes = Bytes("héllo ⚔ wörld\n"); // é is 2 bytes and ⚔ is 3 bytes in UTF-8

        var lines = new List<string>();
        foreach (var singleByte in bytes)
            lines.AddRange(splitter.Append([singleByte]));

        Assert.Equal(["héllo ⚔ wörld"], lines);
    }

    [Fact]
    public void Accepts_an_empty_chunk()
    {
        Assert.Empty(new LineSplitter().Append([]));
    }

    [Fact]
    public void Discards_a_line_that_grows_past_the_limit_and_carries_on_with_the_next()
    {
        var splitter = new LineSplitter(maxLineBytes: 8);

        var lines = splitter.Append(Bytes("123456789012\nok\n")).ToList();
        lines.AddRange(splitter.Append(Bytes("far too long without any end")));
        lines.AddRange(splitter.Append(Bytes(" still\nfine\n")));

        Assert.Equal(["ok", "fine"], lines);
        Assert.Equal(2, splitter.OversizedLines);
    }

    [Fact]
    public void A_line_exactly_at_the_limit_is_kept()
    {
        var splitter = new LineSplitter(maxLineBytes: 8);

        Assert.Equal(["12345678"], splitter.Append(Bytes("12345678\n")));
        Assert.Equal(0, splitter.OversizedLines);
    }

    [Fact]
    public void Flush_returns_the_unfinished_last_line_once_and_then_nothing()
    {
        var splitter = new LineSplitter();
        splitter.Append(Bytes("done\nunfinis"));
        splitter.Append(Bytes("hed\r"));

        Assert.Equal("unfinished", splitter.Flush());
        Assert.Null(splitter.Flush());
    }

    [Fact]
    public void Flush_returns_nothing_after_a_complete_line_or_a_discarded_one()
    {
        var splitter = new LineSplitter(maxLineBytes: 4);
        splitter.Append(Bytes("ok\n"));
        Assert.Null(splitter.Flush());

        splitter.Append(Bytes("far too long"));
        Assert.Null(splitter.Flush());
        Assert.Equal(["fine"], splitter.Append(Bytes("\nfine\n"))); // and it is ready for the next line
    }

    [Fact]
    public void Gives_the_same_lines_for_any_chunking_of_the_same_bytes()
    {
        var text = string.Concat(Enumerable.Range(0, 200).Select(i => $"{{\"n\":{i},\"s\":\"héllo ⚔ {new string('x', i % 17)}\"}}\r\n"));
        var bytes = Bytes(text);
        var whole = new LineSplitter().Append(bytes).ToList();

        foreach (var seed in Enumerable.Range(1, 25))
        {
            var random = new Random(seed);
            var splitter = new LineSplitter();
            var chunked = new List<string>();
            for (var offset = 0; offset < bytes.Length;)
            {
                var size = Math.Min(random.Next(1, 40), bytes.Length - offset);
                chunked.AddRange(splitter.Append(bytes.AsSpan(offset, size)));
                offset += size;
            }
            Assert.Equal(whole, chunked);
        }
        Assert.Equal(200, whole.Count);
    }
}
