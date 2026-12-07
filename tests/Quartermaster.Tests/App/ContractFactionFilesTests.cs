using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.App;

/// <summary>The universe's files are written by their own write from made-up stores (DEV-7).</summary>
public sealed class ContractFactionFilesTests : IDisposable
{
    private const string Bounty = "1850226f-16e3-4160-9172-698e5397ed18";

    private readonly string _folder = Directory.CreateTempSubdirectory("factions-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Current_ReadsEveryFile_AndLeavesOutOneThatCantBeRead()
    {
        UniverseFile.Write(UniverseFile.PathFor(_folder, "LIVE"), TestPlaces.Store(), contracts: UniverseFileTests.Contracts);
        File.WriteAllText(UniverseFile.PathFor(_folder, "PTU"), "not a database");

        var factions = new ContractFactionFiles(_folder).Current();

        Assert.Equal("InterSec Defense Solutions", factions.Of("PTU", Bounty, null));
    }

    [Fact]
    public void Current_AFileThatFailedToRead_IsReadAgainAtTheNextCall()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), contracts: UniverseFileTests.Contracts);
        var files = new ContractFactionFiles(_folder);

        ContractFactions WhileLocked()
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return files.Current();
        }

        Assert.Null(WhileLocked().Of("LIVE", Bounty, null));
        Assert.Equal("InterSec Defense Solutions", files.Current().Of("LIVE", Bounty, null));
    }

    [Fact]
    public void Current_FilesUnchanged_GivesTheSameFactions()
    {
        UniverseFile.Write(UniverseFile.PathFor(_folder, "LIVE"), TestPlaces.Store(), contracts: UniverseFileTests.Contracts);
        var files = new ContractFactionFiles(_folder);

        Assert.Same(files.Current(), files.Current());
    }
}
