using System.Globalization;
using Quartermaster.Game;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// The universe's file, one SQLite database per channel: <c>universe\&lt;CHANNEL&gt;.db</c> in the app's folder, which
/// the extraction's command writes from the player's own <c>Data.p4k</c> (docs/universe-store.md "The Universe's File").
/// It holds a <c>header</c> of its own, which names its format and the build it came from, and the tables of the
/// <c>universe</c> schema, created from <see cref="StoreTables"/>, so that the file and the store in memory can't drift
/// apart. It is written through a temporary file that then replaces it, and read on a connection given the schema it is
/// in, with <c>trusted_schema</c> off and every table checked as a table, so that nothing a file holds ever runs.
/// </summary>
internal static class UniverseFile
{
    /// <summary>The folder of the files, in the app's folder.</summary>
    public const string FolderName = "universe";

    /// <summary>The format this code writes and reads, which rises with every change to the file's tables or columns.</summary>
    public const int Format = 1;

    /// <summary>The header's table, the file's own and never the store's.</summary>
    public const string HeaderTable = "header";

    private const string Extension = ".db";

    // The header's columns, in the order they are written.
    private const string HeaderCreate = $"CREATE TABLE {HeaderTable} (format INTEGER, channel TEXT, branch TEXT, version TEXT, build TEXT, built_at TEXT)";

    // When it was built, in UTC, as ISO 8601 with every digit .NET keeps, so that it reads back as it was.
    private const string BuiltAtFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    /// <summary>The file's path for <paramref name="channel"/> in the app's folder <paramref name="appFolder"/>.</summary>
    /// <exception cref="ArgumentException">The channel can't name a file.</exception>
    public static string PathFor(string appFolder, string channel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (channel.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || channel is "." or "..")
        {
            throw new ArgumentException($"A channel that can't name a file: {channel}", nameof(channel));
        }

        return Path.Combine(appFolder, FolderName, channel.ToUpperInvariant() + Extension);
    }

    /// <summary>
    /// The files in the app's folder <paramref name="appFolder"/>, LIVE's first and then by channel, so that a reader that
    /// takes the first file to know a name takes LIVE's. None when the folder is missing or can't be listed.
    /// </summary>
    public static IReadOnlyList<string> Paths(string appFolder)
    {
        var folder = Path.Combine(appFolder, FolderName);
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.GetFiles(folder, "*" + Extension)
                    .Where(f => Path.GetExtension(f).Equals(Extension, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => Path.GetFileNameWithoutExtension(f).Equals(GameInstall.Live, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether the file <paramref name="header"/> heads is from another build than <paramref name="gameBuild"/>, the one
    /// the game's <c>Game.log</c> named; false while the game's build is not known (docs/locations.md "Knowing When to Update").
    /// </summary>
    public static bool Stale(UniverseHeader header, string? gameBuild)
    {
        ArgumentNullException.ThrowIfNull(header);
        return gameBuild is not null && gameBuild != header.Build;
    }

    /// <summary>
    /// Writes <paramref name="store"/>'s places into a new file at <paramref name="path"/>: first deletes any temporary
    /// file a killed update left, then writes the header and every table of the <c>universe</c> schema in one transaction
    /// into a temporary file beside it, with no journal and synced to disk, and moves it over the old file, so that a
    /// crash leaves the old file or the new, never half of either.
    /// </summary>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded; the file stays as it was.</exception>
    /// <exception cref="SqliteException">SQLite refused the file or a row; the file stays as it was.</exception>
    /// <exception cref="IOException">The file can't be written or moved; the file stays as it was.</exception>
    public static void Write(string path, PlaceStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var rows = PlacesAdapter.Rows(new PlaceIndex(store));
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        DeleteLeftOver(folder, Path.GetFileName(path));
        var temporary = Path.Combine(folder, $"{Path.GetFileName(path)}.{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var connection = SqliteConnection.Open(temporary, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create))
            {
                // A failure deletes the whole file, so no journal is needed; the data is on the disk before the move.
                connection.Execute("PRAGMA journal_mode = OFF");
                connection.Execute("PRAGMA synchronous = FULL");
                connection.Execute("BEGIN");
                connection.Execute(HeaderCreate);
                using (var header = connection.Prepare($"INSERT INTO {HeaderTable} VALUES (?, ?, ?, ?, ?, ?)"))
                {
                    Bind(header, Format, store.Channel, store.Branch, store.Version, store.Build,
                        store.BuiltAt.UtcDateTime.ToString(BuiltAtFormat, CultureInfo.InvariantCulture));
                    header.Step();
                }

                foreach (var table in rows.Tables)
                {
                    connection.Execute(table.Create);
                    using var insert = connection.Prepare(table.Insert);
                    foreach (var row in rows.Of(table))
                    {
                        Bind(insert, row);
                        insert.Step();
                        insert.Reset();
                    }
                }

                connection.Execute("COMMIT");
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// The header of the file at <paramref name="path"/>, the reader's first step alone: the file's bytes read whole,
    /// shared with an update that replaces it, into a database in memory, and no table but the header read.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused, as <see cref="Header(SqliteConnection, string)"/> says.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static UniverseHeader ReadHeader(string path) => OnCopy(path, Header);

    /// <summary>The store of places the file at <paramref name="path"/> holds, read as <see cref="Places(SqliteConnection, string)"/> says.</summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static PlaceStore Read(string path) => OnCopy(path, Places);

    /// <summary>
    /// The header of the file in <paramref name="schema"/> on <paramref name="connection"/>: <c>header</c> checked as a
    /// table, then its format read alone, then its other fields. Nothing else of the file is read.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not SQLite, has no header, a header that is no table or has no
    /// row, or is of another format; the message names SQLite's extended error code alone, never the file's content.</exception>
    public static UniverseHeader Header(SqliteConnection connection, string schema) => Refusing(() =>
    {
        ArgumentNullException.ThrowIfNull(connection);
        connection.Execute("PRAGMA trusted_schema = OFF");
        RequireTable(connection, schema, HeaderTable);
        using (var format = connection.Prepare($"SELECT format FROM {Quoted(schema)}.{HeaderTable}"))
        {
            if (!format.Step())
            {
                throw new InvalidDataException("A universe's file whose header has no row");
            }

            if (format.Kind(0) != SqliteValueKind.WholeNumber || format.GetInt64(0) != Format)
            {
                throw new InvalidDataException(format.Kind(0) == SqliteValueKind.WholeNumber
                    ? $"A universe's file of format {format.GetInt64(0)}; the app reads format {Format}"
                    : $"A universe's file with no format; the app reads format {Format}");
            }

            if (format.Step())
            {
                throw new InvalidDataException("A universe's file whose header has more than one row");
            }
        }

        using var fields = connection.Prepare($"SELECT channel, branch, version, build, built_at FROM {Quoted(schema)}.{HeaderTable}");
        fields.Step();
        return new UniverseHeader(
            Format,
            fields.GetText(0) ?? string.Empty,
            fields.GetText(1) ?? string.Empty,
            fields.GetText(2) ?? string.Empty,
            fields.GetText(3) ?? string.Empty,
            DateTimeOffset.TryParseExact(fields.GetText(4), BuiltAtFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var built)
                ? built
                : throw new InvalidDataException("A universe's file whose header has no time it was built"));
    });

    /// <summary>
    /// The store of places the file in <paramref name="schema"/> on <paramref name="connection"/> holds: its header
    /// first, as <see cref="Header(SqliteConnection, string)"/> reads it, then <c>PRAGMA quick_check</c>, then each of the
    /// places' tables, checked as a table and read by its named columns.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is refused: as the header refuses it, or it fails the check, or a
    /// table is missing, is no table, or lacks a column the app reads.</exception>
    public static PlaceStore Places(SqliteConnection connection, string schema)
    {
        var header = Header(connection, schema);
        return Refusing(() =>
        {
            using (var check = connection.Prepare($"PRAGMA {Quoted(schema)}.quick_check"))
            {
                if (!check.Step() || check.GetText(0) != "ok" || check.Step())
                {
                    throw new InvalidDataException("A universe's file that fails SQLite's check");
                }
            }

            var rows = new StoreRows(StoreTables.Universe);
            foreach (var table in rows.Tables)
            {
                RequireTable(connection, schema, table.Name);
                using var read = connection.Prepare($"SELECT {string.Join(", ", table.Columns.Select(c => c.Name))} FROM {Quoted(schema)}.{table.Name}");
                while (read.Step())
                {
                    var row = new object?[table.Columns.Count];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = read.Kind(i) switch
                        {
                            SqliteValueKind.WholeNumber => read.GetInt64(i),
                            SqliteValueKind.Real => read.GetDouble(i),
                            SqliteValueKind.Text => read.GetText(i),
                            SqliteValueKind.Null => null,
                            _ => throw new InvalidDataException($"A universe's file whose {table.Name} holds a blob"),
                        };
                    }

                    rows.Add(table, row);
                }
            }

            return PlacesAdapter.Store(header, rows);
        });
    }

    /// <summary>
    /// Reads the file at <paramref name="path"/> whole, shared for read, write and delete, into a database in memory on a
    /// connection of its own, and runs <paramref name="read"/> on its <c>main</c>; the file is closed before SQLite reads it.
    /// </summary>
    private static T OnCopy<T>(string path, Func<SqliteConnection, string, T> read)
    {
        byte[] bytes;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bytes = new byte[file.Length];
            file.ReadExactly(bytes);
        }

        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create);
        Refusing(() => connection.Deserialize(bytes));
        return read(connection, "main");
    }

    /// <summary>Refuses unless <paramref name="name"/> is a table in <paramref name="schema"/>, so that a view or trigger a file holds never runs.</summary>
    private static void RequireTable(SqliteConnection connection, string schema, string name)
    {
        using var type = connection.Prepare($"SELECT type FROM {Quoted(schema)}.sqlite_schema WHERE name = ?");
        type.Bind(1, name);
        if (!type.Step())
        {
            throw new InvalidDataException($"A universe's file with no {name}");
        }

        if (type.GetText(0) != "table")
        {
            throw new InvalidDataException($"A universe's file whose {name} is no table");
        }
    }

    /// <summary>Runs <paramref name="read"/>, turning SQLite's failure into a refusal that names its extended error code alone.</summary>
    private static T Refusing<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (SqliteException e)
        {
            throw new InvalidDataException($"A universe's file SQLite can't read (error {e.ResultCode})", e);
        }
    }

    private static void Refusing(Action read) => Refusing(() =>
    {
        read();
        return 0;
    });

    // A schema's name as SQL takes it: only the app's own names, of letters, digits and underscores, are ever given.
    private static string Quoted(string schema) =>
        schema.Length > 0 && schema.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            ? $"\"{schema}\""
            : throw new ArgumentException($"A schema that is no name: {schema}", nameof(schema));

    private static void Bind(SqliteStatement statement, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            statement.Bind(i + 1, values[i]);
        }
    }

    /// <summary>Deletes the temporary files a killed update of <paramref name="file"/> left, so that none piles up; one in use is left.</summary>
    private static void DeleteLeftOver(string folder, string file)
    {
        foreach (var left in Directory.GetFiles(folder, $"{file}.*.tmp"))
        {
            try
            {
                File.Delete(left);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another update's, still being written: it deletes its own.
            }
        }
    }
}

/// <summary>The universe's file's header (docs/universe-store.md "Its Header").</summary>
/// <param name="Format">The file's format, <see cref="UniverseFile.Format"/>.</param>
/// <param name="Channel">The channel it was built for, such as <c>LIVE</c>.</param>
/// <param name="Branch">The game's branch, such as <c>sc-alpha-4.10.0</c>.</param>
/// <param name="Version">The game's version, such as <c>4.10.201.48085</c>.</param>
/// <param name="Build">The build, <c>build_manifest.id</c>'s <c>RequestedP4ChangeNum</c>, which <c>Game.log</c> names.</param>
/// <param name="BuiltAt">When the file was built.</param>
internal sealed record UniverseHeader(int Format, string Channel, string Branch, string Version, string Build, DateTimeOffset BuiltAt);
