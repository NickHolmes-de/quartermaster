using System.Text;
using Quartermaster.GameData.Archive;

namespace Quartermaster.Tests.GameData.Archive;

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
        var refused = Assert.Throws<NotSupportedException>(() => archive.Read(entry));
        Assert.Contains("is encrypted", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(TestArchive.ExtraLength)]
    public void ReadDirectory_AnExtraFieldShorterThanItsHeaderOrPastTheEnd_ThrowsInvalidData(int length)
    {
        const string name = @"Data\a.txt";
        const int directoryEntryLength = 46;
        var bytes = TestArchive.Write(new TestArchive.File(name, "aaaa"u8.ToArray(), Method: 0, Encrypted: true));

        // The length of 0x5000, the field before the encryption field, damaged, so that the flag is lost behind it.
        var directoryEntry = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x01, 0x02 });
        Assert.True(directoryEntry >= 0);
        var extra = directoryEntry + directoryEntryLength + name.Length;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(extra + TestArchive.PaddingFieldOffset + 2), (ushort)length);
        File.WriteAllBytes(_path, bytes);

        using var archive = P4kArchive.Open(_path);

        Assert.Throws<InvalidDataException>(() => archive.ReadDirectory().ToList());
    }

    [Theory]
    [InlineData(-1L, 0L, 0L)]
    [InlineData(long.MaxValue, 0L, 0L)]
    [InlineData(0L, 1L << 40, 0L)]
    [InlineData(0L, -5L, 0L)]
    [InlineData(0L, 0L, 1L << 40)]
    [InlineData(0L, 0L, -5L)]
    public void Read_AnEntryWithAnOffsetOrSizeOutsideTheArchive_ThrowsInvalidDataBeforeReading(long offset, long compressedSize, long size)
    {
        File.WriteAllBytes(_path, TestArchive.Write(new TestArchive.File(@"Data\a.txt", "aaaa"u8.ToArray(), Method: 0)));
        using var archive = P4kArchive.Open(_path);
        var entry = archive.ReadDirectory().Single();

        // A negative offset, or a size past the file or past what an array holds, as a damaged directory gives.
        var damaged = entry with
        {
            LocalHeaderOffset = offset == 0 ? entry.LocalHeaderOffset : offset,
            CompressedSize = compressedSize == 0 ? entry.CompressedSize : compressedSize,
            Size = size == 0 ? entry.Size : size,
        };

        Assert.Throws<InvalidDataException>(() => archive.Read(damaged));
    }

    [Fact]
    public void Open_ADirectoryOutsideTheArchive_ThrowsInvalidData()
    {
        var bytes = TestArchive.Write(new TestArchive.File(@"Data\a.txt", "a"u8.ToArray()));

        // The ZIP64 end-of-directory record's offset of the directory, 48 bytes into the record, points past the end.
        var record = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x06, 0x06 });
        Assert.True(record >= 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(record + 48), bytes.Length + 1000L);
        File.WriteAllBytes(_path, bytes);

        Assert.Throws<InvalidDataException>(() => P4kArchive.Open(_path).Dispose());
    }

    [Fact]
    public void Open_AFileThatIsNoArchive_Throws()
    {
        File.WriteAllBytes(_path, new byte[1000]);

        Assert.Throws<InvalidDataException>(() => P4kArchive.Open(_path).Dispose());
    }
}
