using System.Buffers;
using System.Security.Cryptography;
using Velopack;
using Velopack.Locators;

namespace Mags.Install;

/// <summary>
/// The checks the app makes on an update where Velopack 1.2.161 makes none of its own (INSTALL-9, INSTALL-10,
/// docs/security/install-and-update.md "Checking an Update Before It Is Applied").
/// </summary>
internal static class UpdateChecks
{
    /// <summary>
    /// Whether the app takes a feed's entry at all: a full package or a delta, of the install's own pack ID, with a size,
    /// a SHA-256, and a plain file name of a package, so that the download stays in the feed's folder or under its
    /// address and its copy in the install's packages folder.
    /// </summary>
    public static bool IsAcceptable(VelopackAsset entry, string packId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry is { PackageId: { } id, Version: not null, FileName: { } name, SHA256: { } sha256, Size: > 0 }
            && entry.Type is VelopackAssetType.Full or VelopackAssetType.Delta
            && string.Equals(id, packId, StringComparison.OrdinalIgnoreCase)
            && IsSha256(sha256)
            && IsPlainFileName(name);
    }

    /// <summary>Whether <paramref name="name"/> is a package's file name alone, with no folder, drive or address in it.</summary>
    public static bool IsPlainFileName(string name) =>
        name.Length > 0
        && name.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOfAny(['/', '\\', ':']) < 0
        && name.Trim('.').Length > 0;

    /// <summary>
    /// Checks the file at <paramref name="path"/> against its entry's size and SHA-256, and throws
    /// <see cref="UpdateRefusedException"/> when it differs or the entry gives no SHA-256, so that Velopack's own check,
    /// which takes a SHA-1 when there is no SHA-256, never decides alone.
    /// </summary>
    public static async Task VerifyAsync(VelopackAsset entry, string path, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.SHA256 is not { } expected || !IsSha256(expected))
        {
            throw new UpdateRefusedException("A feed entry gives no SHA-256");
        }

        var file = new FileInfo(path);
        if (!file.Exists || file.Length != entry.Size)
        {
            throw new UpdateRefusedException("A package differs from its entry in the feed");
        }

        byte[] hash;
        await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous))
        {
            hash = await SHA256.HashDataAsync(stream, cancellation);
        }

        if (!Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateRefusedException("A package differs from its entry in the feed");
        }
    }

    /// <summary>
    /// Where Velopack keeps <paramref name="entry"/> in the install's packages folder: the folder and the entry's file
    /// name, as Velopack's own, internal, helper gives it for a name <see cref="IsPlainFileName"/> takes.
    /// </summary>
    public static string PackagePath(IVelopackLocator locator, VelopackAsset entry)
    {
        ArgumentNullException.ThrowIfNull(locator);
        ArgumentNullException.ThrowIfNull(entry);
        if (locator.PackagesDir is not { } folder || entry.FileName is not { } name || !IsPlainFileName(name))
        {
            throw new UpdateRefusedException("A feed entry's file name leaves the feed");
        }

        return Path.Combine(folder, name);
    }

    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    private static bool IsSha256(string text) => text.Length == 64 && !text.AsSpan().ContainsAnyExcept(HexDigits);
}
