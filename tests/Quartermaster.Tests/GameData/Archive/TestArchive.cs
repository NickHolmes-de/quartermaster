using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Quartermaster.Tests.GameData.Archive;

/// <summary>
/// Writes a small archive shaped as the game's <c>Data.p4k</c> is: ZIP64 sizes and offsets in every directory
/// entry, CIG's extra fields with lengths that count their headers, padded local headers, and a few bytes after the
/// end-of-directory record.
/// </summary>
internal static class TestArchive
{
    /// <summary>
    /// One file to put in the archive.
    /// </summary>
    public sealed record File(string Name, byte[] Data, int Method = 100, bool Encrypted = false);

    public static byte[] Write(params File[] files)
    {
        using var archive = new MemoryStream();
        var directory = new MemoryStream();
        foreach (var file in files)
        {
            var offset = archive.Position;
            var compressed = Compress(file.Data, file.Method);
            var name = Encoding.UTF8.GetBytes(file.Name);

            // The game pads its local headers' extra field; the reader must skip it.
            var padding = new byte[64];
            BinaryPrimitives.WriteUInt16LittleEndian(padding, 0x5000);
            BinaryPrimitives.WriteUInt16LittleEndian(padding.AsSpan(2), (ushort)padding.Length);

            var local = new byte[30];
            BinaryPrimitives.WriteUInt32LittleEndian(local, 0x04034B50);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(4), 45);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(8), (ushort)file.Method);
            BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(18), uint.MaxValue);
            BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(22), uint.MaxValue);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(26), (ushort)name.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(28), (ushort)padding.Length);
            archive.Write(local);
            archive.Write(name);
            archive.Write(padding);
            archive.Write(compressed);

            // The game's extra field: 0x0001 (32 bytes), 0x5000 (132), 0x5002 (6) and 0x5003 (36), each length
            // counting the field's 4-byte header. 0x5000's data is filled with bytes that are no field, so that a
            // parse that takes the lengths without the header loses its place and misses 0x5002.
            var extra = new byte[ExtraLength];
            WriteField(extra, 0, 0x0001, 32);
            BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(4), file.Data.Length);
            BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(12), compressed.Length);
            BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(20), offset);
            WriteField(extra, PaddingFieldOffset, 0x5000, 132);
            extra.AsSpan(PaddingFieldOffset + 4, 128).Fill(0xAB);
            WriteField(extra, 164, 0x5002, 6);
            extra[EncryptionFlagOffset] = file.Encrypted ? (byte)1 : (byte)0;
            WriteField(extra, 170, 0x5003, 36);

            var entry = new byte[46];
            BinaryPrimitives.WriteUInt32LittleEndian(entry, 0x02014B50);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(4), 46);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(6), 45);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(10), (ushort)file.Method);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(20), uint.MaxValue);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(24), uint.MaxValue);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(28), (ushort)name.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(30), (ushort)extra.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(42), uint.MaxValue);
            directory.Write(entry);
            directory.Write(name);
            directory.Write(extra);
        }

        var directoryOffset = archive.Position;
        directory.Position = 0;
        directory.CopyTo(archive);

        var zip64EndOffset = archive.Position;
        var zip64End = new byte[56];
        BinaryPrimitives.WriteUInt32LittleEndian(zip64End, 0x06064B50);
        BinaryPrimitives.WriteInt64LittleEndian(zip64End.AsSpan(4), 44);
        BinaryPrimitives.WriteInt64LittleEndian(zip64End.AsSpan(24), files.Length);
        BinaryPrimitives.WriteInt64LittleEndian(zip64End.AsSpan(32), files.Length);
        BinaryPrimitives.WriteInt64LittleEndian(zip64End.AsSpan(40), directory.Length);
        BinaryPrimitives.WriteInt64LittleEndian(zip64End.AsSpan(48), directoryOffset);
        archive.Write(zip64End);

        var locator = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x07064B50);
        BinaryPrimitives.WriteInt64LittleEndian(locator.AsSpan(8), zip64EndOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(locator.AsSpan(16), 1);
        archive.Write(locator);

        var end = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(end, 0x06054B50);
        end.AsSpan(4, 16).Fill(0xFF);
        archive.Write(end);

        // The game's archive has bytes after the end-of-directory record that no comment length accounts for.
        archive.Write(new byte[100]);
        return archive.ToArray();
    }

    /// <summary>The length of each directory entry's extra field, as in the game's archive.</summary>
    public const int ExtraLength = 206;

    /// <summary>Where in the extra field <c>0x5000</c>, the field before the encryption field, starts.</summary>
    public const int PaddingFieldOffset = 32;

    /// <summary>Where in the extra field the first byte of <c>0x5002</c>'s data, the encryption flag, lies.</summary>
    private const int EncryptionFlagOffset = 168;

    private static void WriteField(byte[] extra, int at, ushort id, ushort length)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(at), id);
        BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(at + 2), length);
    }

    private static byte[] Compress(byte[] data, int method)
    {
        if (method == 0)
        {
            return data;
        }

        using var output = new MemoryStream();
        using (Stream encoder = method == 8
            ? new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true)
            : new ZstandardStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            encoder.Write(data);
        }

        return output.ToArray();
    }
}
