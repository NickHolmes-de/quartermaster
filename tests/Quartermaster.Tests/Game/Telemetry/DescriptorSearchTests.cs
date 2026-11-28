using System.Text;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public class DescriptorSearchTests
{
    [Fact]
    public void Find_DescriptorsAmongOtherBytes_FindsEachWhole()
    {
        var (types, api) = TelemetryFiles();
        var exe = MadeUpExe(Filler(5000), types, Filler(300), api, Filler(700));

        var found = DescriptorSearch.Find(exe, CancellationToken.None);

        Assert.Equal([types, api], found);
    }

    [Fact]
    public void Find_TheNameAsAPlainStringOrAnImport_IsNoDescriptor()
    {
        var (types, api) = TelemetryFiles();
        var plainName = Encoding.ASCII.GetBytes("\u0001\u0000sc/game/telemetry/v1/types.proto\u0000");
        var exe = MadeUpExe(plainName, Filler(100), api, Filler(100));

        var found = DescriptorSearch.Find(exe, CancellationToken.None);

        Assert.Equal([api], found);
        Assert.DoesNotContain(found, bytes => bytes.SequenceEqual(types));
    }

    [Fact]
    public void Find_AStrayNameBeforeTheDescriptor_KeepsTheDescriptor()
    {
        var (types, _) = TelemetryFiles();
        var stray = new ProtoWriter().String(1, "sc/game/telemetry/v1/types.proto").ToArray();
        var exe = MadeUpExe(stray, [0, 0, 0], Filler(50), types, Filler(50));

        var found = DescriptorSearch.Find(exe, CancellationToken.None);

        Assert.Equal([types], found);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(97)]
    [InlineData(250)]
    public void Find_ANameAcrossTwoChunks_IsFound(int chunkSize)
    {
        var (types, api) = TelemetryFiles();
        var exe = MadeUpExe(Filler(chunkSize - 10), types, Filler(chunkSize - 3), api);

        var found = DescriptorSearch.Find(exe, chunkSize, CancellationToken.None);

        Assert.Equal([types, api], found);
    }

    [Fact]
    public void Find_BytesAfterThatReadAsOneMoreField_AreNotPartOfIt()
    {
        var (types, _) = TelemetryFiles();

        // A syntax field after the real one, whose value no file has.
        var after = new ProtoWriter().String(12, "\u0001\u0002garbage").ToArray();
        var exe = MadeUpExe(Filler(20), types, after, Filler(20));

        var found = DescriptorSearch.Find(exe, CancellationToken.None);

        Assert.Equal([types], found);
    }

    [Fact]
    public void Find_ADescriptorAtTheEndOfTheFile_IsFound()
    {
        var (types, _) = TelemetryFiles();

        Assert.Equal([types], DescriptorSearch.Find(MadeUpExe(Filler(20), types), CancellationToken.None));
    }

    [Fact]
    public void Find_AFileWithoutDescriptors_FindsNone()
    {
        Assert.Empty(DescriptorSearch.Find(MadeUpExe(Filler(10_000)), CancellationToken.None));
    }

    [Fact]
    public void Find_AnotherFolder_IsNotTheTelemetrys()
    {
        var other = FileDescriptor("google/protobuf/empty.proto", "google.protobuf");

        Assert.Empty(DescriptorSearch.Find(MadeUpExe(Filler(20), other), CancellationToken.None));
    }

    private static MemoryStream MadeUpExe(params byte[][] parts) => new([.. parts.SelectMany(part => part)]);

    /// <summary>Bytes that stand for the rest of an exe: neither zero nor a valid protobuf start throughout.</summary>
    private static byte[] Filler(int length) => [.. Enumerable.Range(0, length).Select(i => (byte)(0xF0 + (i % 7)))];
}
