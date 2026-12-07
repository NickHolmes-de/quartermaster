using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Quartermaster.Store.Sqlite;

/// <summary>
/// SQLite's DLL, sqlite.org's prebuilt <c>sqlite3.dll</c> for Windows x64, pinned by version and SHA-256 (ADR 0031,
/// DEV-13), which ships beside the executable. It is checked against its pin before it is first loaded, then loaded by
/// its full path, with <see cref="SqliteMethods"/> bound to that handle, so that no other copy on the search path is
/// ever called. <c>scripts/get-sqlite.ps1</c> pins the same version and fetches it for the build and the publish.
/// </summary>
public static class SqliteLibrary
{
    /// <summary>The version pinned.</summary>
    public const string Version = "3.54.1";

    /// <summary>The DLL, as <c>sqlite-dll-win-x64-3540100.zip</c> holds it.</summary>
    public const string FileName = "sqlite3.dll";

    /// <summary>The DLL's SHA-256, in lower-case hex. The zip's is in <c>scripts/get-sqlite.ps1</c>.</summary>
    public const string Sha256 = "4b59d3cded9dc1608544160f3b4b10ac974c6ac0d6ffc23064e5f4c8dbd05aea";

    private static readonly Lock Gate = new();
    private static nint _handle;

    /// <summary>The loaded DLL's handle, or 0 before it is loaded.</summary>
    internal static nint Handle
    {
        get
        {
            lock (Gate)
            {
                return _handle;
            }
        }
    }

    /// <summary>Loads the DLL from beside the executable, as <see cref="Load(string)"/> does.</summary>
    /// <exception cref="SqliteLoadException">The DLL is missing, can't be read, or is not the one pinned.</exception>
    public static void Load() => Load(AppContext.BaseDirectory);

    /// <summary>
    /// Checks <c>sqlite3.dll</c> in <paramref name="folder"/> against its pin and loads it, once in the process: a later
    /// call does nothing, as the DLL stays loaded for the process's life.
    /// </summary>
    /// <exception cref="SqliteLoadException">The DLL is missing, can't be read, or is not the one pinned.</exception>
    public static void Load(string folder)
    {
        lock (Gate)
        {
            if (_handle != 0)
            {
                return;
            }

            // The file stays open, shared for reading only, until it is loaded, so that the file loaded is the one checked.
            var path = Path.Combine(folder, FileName);
            nint handle;
            using (OpenChecked(path))
            {
                try
                {
                    handle = NativeLibrary.Load(path);
                }
                catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
                {
                    throw new SqliteLoadException($"{FileName} can't be loaded", e);
                }
            }

            // The assembly's only native library; its imports of Windows, if any are added, are left to the default search.
            NativeLibrary.SetDllImportResolver(typeof(SqliteLibrary).Assembly, (name, _, _) =>
                string.Equals(name, SqliteMethods.Library, StringComparison.Ordinal) ? handle : 0);
            _handle = handle;
        }
    }

    /// <summary>
    /// Opens the file at <paramref name="path"/>, shared for reading only, so that it can't be changed or replaced while
    /// it is open, and checks it against the pin. The caller disposes it once the file is loaded.
    /// </summary>
    /// <exception cref="SqliteLoadException">It is missing, can't be read, or is not the one pinned.</exception>
    internal static FileStream OpenChecked(string path)
    {
        if (!File.Exists(path))
        {
            throw new SqliteLoadException($"{FileName} is missing");
        }

        FileStream? stream = null;
        bool matches;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            // Hashed and written as hex on the stack, and compared there, so that no string of the hash is made.
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(stream, hash);
            Span<char> hex = stackalloc char[SHA256.HashSizeInBytes * 2];
            matches = Convert.TryToHexStringLower(hash, hex, out var written) && hex[..written].SequenceEqual(Sha256);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stream?.Dispose();
            throw new SqliteLoadException($"{FileName} can't be read", e);
        }

        if (!matches)
        {
            stream.Dispose();
            throw new SqliteLoadException($"{FileName} is not the file pinned");
        }

        return stream;
    }
}
