namespace GhCoach.Contracts.Tests;

/// <summary>
/// The overlay's override of whose cards are listed (docs/phase-4-plan.md §4c, decision 2): a small JSON file the plugin asks about at each
/// phase. A valid file sets the mode; no file, or one it can't use, sets nothing, and an unknown word never turns sharing on.
/// </summary>
public sealed class SharingFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ghcoach-sharing-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    public SharingFileTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string FilePath => Path.Combine(_folder, SharingFile.FileName);

    private SharingFile Open() => new(FilePath, _log.Add);

    private void Write(string text, int secondsAfterStart = 0)
    {
        File.WriteAllText(FilePath, text);
        File.SetLastWriteTimeUtc(FilePath, new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc).AddSeconds(secondsAfterStart));
    }

    [Fact]
    public void Without_a_file_there_is_no_override_and_nothing_is_logged()
    {
        Assert.Null(Open().Current());
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData("{\"cardSharing\":\"all\"}", CardSharing.All)]
    [InlineData("{\"cardSharing\":\"yours\"}", CardSharing.Yours)]
    [InlineData("{\"cardSharing\":\"none\"}", CardSharing.None)]
    [InlineData("{\"cardSharing\":\"ALL\"}", CardSharing.All)]
    [InlineData("{ \"other\": 1,\n  \"cardSharing\" : \"None\" }", CardSharing.None)]
    public void A_valid_file_sets_the_mode_whatever_the_case_or_spacing(string text, CardSharing expected)
    {
        Write(text);

        Assert.Equal(expected, Open().Current());
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData("this is not json")]
    [InlineData("{}")]
    [InlineData("{\"cardSharing\":\"everyone\"}")]
    [InlineData("{\"cardSharing\":\"1\"}")]
    [InlineData("{\"cardSharing\":1}")]
    [InlineData("")]
    public void A_file_it_cant_use_sets_nothing_and_is_logged_once(string text)
    {
        Write(text);
        var file = Open();

        Assert.Null(file.Current());
        Assert.Null(file.Current());
        Assert.Single(_log);
    }

    [Fact]
    public void A_log_line_never_carries_the_files_contents()
    {
        Write("{\"cardSharing\":\"a secret word\"}");

        Open().Current();

        Assert.DoesNotContain("secret", Assert.Single(_log));
    }

    [Fact]
    public void A_rewritten_file_is_read_again()
    {
        var file = Open();
        Write("{\"cardSharing\":\"all\"}", secondsAfterStart: 0);
        Assert.Equal(CardSharing.All, file.Current());

        Write("{\"cardSharing\":\"none\"}", secondsAfterStart: 5);

        Assert.Equal(CardSharing.None, file.Current());
    }

    [Fact]
    public void A_file_that_did_not_change_is_not_read_again()
    {
        var file = Open();
        Write("{\"cardSharing\":\"all\"}");
        Assert.Equal(CardSharing.All, file.Current());

        // Same length and same write time: the answer comes from memory, not from the (different) text.
        Write("{\"cardSharing\":\"yes\"}");

        Assert.Equal(CardSharing.All, file.Current());
    }

    [Fact]
    public void A_deleted_file_gives_the_plugins_own_setting_back()
    {
        var file = Open();
        Write("{\"cardSharing\":\"all\"}");
        Assert.Equal(CardSharing.All, file.Current());

        File.Delete(FilePath);

        Assert.Null(file.Current());
    }

    [Fact]
    public void A_file_being_written_keeps_the_last_answer_and_is_read_at_the_next_phase()
    {
        var file = Open();
        Write("{\"cardSharing\":\"all\"}", secondsAfterStart: 0);
        Assert.Equal(CardSharing.All, file.Current());
        Write("{\"cardSharing\":\"none\"}", secondsAfterStart: 5);

        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(CardSharing.All, file.Current());
            Assert.Equal(CardSharing.All, file.Current());
            Assert.Single(_log);
        }

        Assert.Equal(CardSharing.None, file.Current());
    }
}
