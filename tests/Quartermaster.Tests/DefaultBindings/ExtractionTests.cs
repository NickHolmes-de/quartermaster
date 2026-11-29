using Quartermaster.DefaultBindings;
using Quartermaster.Tests.DefaultBindings.Archive;

namespace Quartermaster.Tests.DefaultBindings;

public sealed class ExtractionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("extraction-").FullName;
    private readonly string _channel;
    private readonly string _table;

    public ExtractionTests()
    {
        _channel = Directory.CreateDirectory(Path.Combine(_root, "StarCitizen", "LIVE")).FullName;
        _table = Path.Combine(_root, "repo", "DefaultActions.g.cs");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_AChannelWithTheProfileAndText_WritesTheTable()
    {
        WriteArchive(withLabels: true);
        File.WriteAllText(Path.Combine(_channel, "build_manifest.id"), """{ "Data": { "Branch": "sc-alpha-4.10.0", "Version": "4.10.201.48085" } }""");

        var result = Extraction.Run(_channel, _table);

        Assert.Equal(new ExtractionResult(7, "LIVE, sc-alpha-4.10.0, 4.10.201.48085", HasLabels: true), result);
        Assert.Contains("""new("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "Flight - Movement", "Landing System (Toggle)"),""", File.ReadAllText(_table), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AnArchiveWithNoText_WritesTheTableWithoutDisplayNames()
    {
        WriteArchive(withLabels: false);

        var result = Extraction.Run(_channel, _table);

        Assert.Equal(new ExtractionResult(7, "LIVE", HasLabels: false), result);
        Assert.Contains("""new("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "spaceship_movement", ""),""", File.ReadAllText(_table), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AnArchiveWithNoProfile_Throws()
    {
        File.WriteAllBytes(Path.Combine(_channel, "Data.p4k"), TestArchive.Write(new TestArchive.File(@"Data\other.xml", "x"u8.ToArray())));

        Assert.Throws<InvalidDataException>(() => Extraction.Run(_channel, _table));
        Assert.False(File.Exists(_table));
    }

    [Fact]
    public void Run_ATableFileInTheGamesFolder_ThrowsAndWritesNothing()
    {
        WriteArchive(withLabels: true);
        var inGame = Path.Combine(_channel, "user", "DefaultActions.g.cs");

        Assert.Throws<ArgumentException>(() => Extraction.Run(_channel + Path.DirectorySeparatorChar, inGame));
        Assert.False(File.Exists(inGame));
    }

    [Fact]
    public void ReadBuild_AManifestOfAnotherShape_GivesTheChannelAlone()
    {
        File.WriteAllText(Path.Combine(_channel, "build_manifest.id"), "{ \"Other\": 1 }");

        Assert.Equal("LIVE", Extraction.ReadBuild(_channel));
    }

    private void WriteArchive(bool withLabels)
    {
        var files = new List<TestArchive.File>
        {
            new(@"Data\Objects\ship.dds", new byte[300]),
            new(Extraction.ProfileEntry, TestCryXml.Write(Samples.Profile)),
        };
        if (withLabels)
        {
            files.Add(new(Extraction.LabelsEntry, File.ReadAllBytes(Samples.LabelsPath)));
        }

        File.WriteAllBytes(Path.Combine(_channel, "Data.p4k"), TestArchive.Write([.. files]));
    }
}
