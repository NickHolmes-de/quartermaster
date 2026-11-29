namespace Quartermaster.DefaultBindings.Archive;

/// <summary>
/// One file in the game's <c>Data.p4k</c>, as its central directory describes it (docs/bindings.md "The Archive").
/// </summary>
/// <param name="Name">Its path in the archive, with backslashes, as the archive writes it: <c>Data\Libs\Config\defaultProfile.xml</c>.</param>
/// <param name="Method">Its compression method: 0 stored, 8 deflate, 100 ZStandard.</param>
/// <param name="CompressedSize">Its size in the archive, in bytes.</param>
/// <param name="Size">Its size once decompressed, in bytes.</param>
/// <param name="LocalHeaderOffset">Where its local header starts in the archive.</param>
/// <param name="IsEncrypted">Whether CIG's extra field marks it encrypted, which the tool does not read.</param>
internal sealed record P4kEntry(string Name, int Method, long CompressedSize, long Size, long LocalHeaderOffset, bool IsEncrypted);
