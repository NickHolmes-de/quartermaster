using System.Text;
using Quartermaster.DefaultBindings.Archive;

namespace Quartermaster.Tests.DefaultBindings.Archive;

public sealed class P4kArchiveTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"p4k-{Guid.NewGuid():N}.p4k");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void ReadDirectory_AnArchive_GivesEachEntryWithItsSizes()
    {
        var profile = Encoding.UTF8.GetBytes(new string('x', 5000));
        File.WriteAllBytes(_path, TestArchive.Write(
            new TestArchive.File(@"Data\Libs\Config\defaultProfile.xml", profile),
            new TestArchive.File(@"Data\readme.txt", "stored"u8.ToArray(), Method: 0)));

        using var archive = P4kArchive.Open(_path);
        var entries = archive.ReadDirectory().ToList();

        Assert.Equal(2, archive.EntryCount);
        Assert.Equal([@"Data\Libs\Config\defaultProfile.xml", @"Data\readme.txt"], entries.Select(e => e.Name));
        Assert.Equal(100, entries[0].Method);
        Assert.Equal(5000, entries[0].Size);
        Assert.True(entries[0].CompressedSize < 5000);
        Assert.Equal(6, entries[1].Size);
        Assert.False(entries[0].IsEncrypted);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(8)]
    [InlineData(0)]
    public void Read_AnEntry_GivesItsDecompressedBytes(int method)
    {
        var text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<action name=\"v_eject\" />\n", 200)));
        File.WriteAllBytes(_path, TestArchive.Write(
            new TestArchive.File(@"Data\first.bin", [1, 2, 3]),
            new TestArchive.File(@"Data\Libs\Config\defaultProfile.xml", text, method)));

        using var archive = P4kArchive.Open(_path);
        var entry = archive.Find([@"data\libs\config\DEFAULTPROFILE.xml"]).Values.Single();

        Assert.Equal(text, archive.Read(entry));
    }

    [Fact]
    public void Find_ANameTheArchiveLacks_LeavesItOut()
    {
        File.WriteAllBytes(_path, TestArchive.Write(new TestArchive.File(@"Data\a.txt", "a"u8.ToArray())));

        using var archive = P4kArchive.Open(_path);

        Assert.Empty(archive.Find([@"Data\b.txt"]));
    }

    [Fact]
    public void Read_AnEncryptedEntry_Throws()
    {
        File.WriteAllBytes(_path, TestArchive.Write(new TestArchive.File(@"Data\secret.xml", "x"u8.ToArray(), Encrypted: true)));

        using var archive = P4kArchive.Open(_path);
        var entry = archive.ReadDirectory().Single();

        Assert.True(entry.IsEncrypted);
        Assert.Throws<NotSupportedException>(() => archive.Read(entry));
    }

    [Fact]
    public void Open_AFileThatIsNoArchive_Throws()
    {
        File.WriteAllBytes(_path, new byte[1000]);

        Assert.Throws<InvalidDataException>(() => P4kArchive.Open(_path).Dispose());
    }
}
