using GhCoach.Host.Rules;

namespace GhCoach.Host.Tests.Rules;

/// <summary>Reading an export folder from disk or a share, never outside it.</summary>
public sealed class DirectoryExportSourceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghcoach-export-tests", Guid.NewGuid().ToString("N"));

    public DirectoryExportSourceTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Global", "Character"));
        File.WriteAllText(Path.Combine(_root, "Global", "Character", "b.yml"), "b");
        File.WriteAllText(Path.Combine(_root, "Global", "Character", "a.yml"), "a");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Lists_files_with_forward_slashes_in_a_fixed_order_and_reads_them()
    {
        var source = new DirectoryExportSource(_root);

        Assert.Equal(["Global/Character/a.yml", "Global/Character/b.yml"], source.ListFiles("Global/Character"));
        Assert.Equal("a", source.ReadAllText("Global/Character/a.yml"));
    }

    [Fact]
    public void Lists_the_folders_directly_inside_a_folder_by_name_in_a_fixed_order_and_no_files()
    {
        Directory.CreateDirectory(Path.Combine(_root, "DLC_Solo", "Global"));
        Directory.CreateDirectory(Path.Combine(_root, "DLC_JoTL", "Global"));
        File.WriteAllText(Path.Combine(_root, "LanguageExport.csv"), "x");
        var source = new DirectoryExportSource(_root);

        Assert.Equal(["DLC_JoTL", "DLC_Solo", "Global"], source.ListDirectories(string.Empty));
        Assert.Equal(["Character"], source.ListDirectories("Global"));
        Assert.Empty(source.ListDirectories("Nope"));
    }

    [Fact]
    public void Lists_nothing_for_a_folder_that_does_not_exist()
    {
        Assert.Empty(new DirectoryExportSource(_root).ListFiles("Nope"));
    }

    [Fact]
    public void Refuses_a_path_that_leaves_the_export_folder()
    {
        var source = new DirectoryExportSource(_root);

        Assert.Throws<ArgumentException>(() => source.ReadAllText("../outside.yml"));
        Assert.Throws<ArgumentException>(() => source.ListFiles("Global/../../.."));
    }

    [Fact]
    public void Works_when_the_export_folder_is_a_drive_root()
    {
        var source = new DirectoryExportSource(Path.GetPathRoot(_root)!);

        Assert.Empty(source.ListFiles("ghcoach-no-such-folder"));
    }
}
