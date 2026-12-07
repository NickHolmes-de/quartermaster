using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Quartermaster.Voice.Native;

namespace Quartermaster.Tests.Voice;

/// <summary>
/// The path every controller report takes, through the HID parser in <c>hid.dll</c>. No device is needed: preparsed
/// data of zeros is refused by the parser, which still runs the whole path.
/// </summary>
public sealed class RawInputDataTests : IDisposable
{
    private const int PreparsedSize = 4096;

    private readonly nint _preparsed = Zeros();

    public void Dispose() => Marshal.FreeHGlobal(_preparsed);

    private static nint Zeros()
    {
        var memory = Marshal.AllocHGlobal(PreparsedSize);
        Marshal.Copy(new byte[PreparsedSize], 0, memory, PreparsedSize);
        return memory;
    }

    private static byte[] Hid(int reportSize, int reports, int length)
    {
        var hid = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(hid, (uint)reportSize);
        BinaryPrimitives.WriteUInt32LittleEndian(hid.AsSpan(4), (uint)reports);
        return hid;
    }

    /// <summary>
    /// The least of several rounds is taken, so that what the runtime allocates once on this thread, such as tiered
    /// compilation or on-stack replacement of the loop, isn't counted; an allocation in the parse comes in every round.
    /// </summary>
    [Fact]
    public void HeldButtons_AReport_AllocatesNothing()
    {
        var hid = Hid(reportSize: 8, reports: 2, length: 24);
        var usages = new ushort[32];
        RawInputData.HeldButtons(hid, _preparsed, usages);

        var least = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                RawInputData.HeldButtons(hid, _preparsed, usages);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, least);
    }

    [Theory]
    [InlineData(8, 3, 24)]
    [InlineData(0, 1, 24)]
    [InlineData(8, 0, 24)]
    public void HeldButtons_ReportsThatDontFitTheData_HoldNothing(int reportSize, int reports, int length)
    {
        Assert.True(RawInputData.HeldButtons(Hid(reportSize, reports, length), _preparsed, new ushort[32]).IsEmpty);
    }

    [Fact]
    public void HeldButtons_DataShorterThanItsCounts_HoldsNothing()
    {
        Assert.True(RawInputData.HeldButtons(new byte[4], _preparsed, new ushort[32]).IsEmpty);
    }

    [Fact]
    public void HeldButtons_DataTheParserRefuses_HoldsNothing()
    {
        Assert.True(RawInputData.HeldButtons(Hid(reportSize: 8, reports: 1, length: 16), _preparsed, new ushort[32]).IsEmpty);
    }
}
