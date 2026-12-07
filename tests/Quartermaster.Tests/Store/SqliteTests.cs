using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.Tests.Store;

/// <summary>
/// SQLite's pinned DLL through the app's bindings (ADR 0031), loaded from the test's output folder, where
/// Quartermaster.Store's build copies it from what scripts/get-sqlite.ps1 fetched.
/// </summary>
public sealed class SqliteTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-sqlite-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Load_IsThePinnedVersion()
    {
        SqliteLibrary.Load();

        Assert.Equal(SqliteLibrary.Version, Marshal.PtrToStringUTF8(SqliteMethods.LibVersion()));
    }

    [Fact]
    public void EveryBinding_IsExportedByTheDll()
    {
        SqliteLibrary.Load();
        var entryPoints = typeof(SqliteMethods).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(method => method.GetCustomAttribute<LibraryImportAttribute>()?.EntryPoint)
            .OfType<string>()
            .ToList();

        Assert.NotEmpty(entryPoints);
        Assert.All(entryPoints, name => Assert.True(NativeLibrary.TryGetExport(SqliteLibrary.Handle, name, out _), name));
    }

    [Fact]
    public void Check_RefusesAFileThatIsNotThePinnedOne()
    {
        var path = Path.Combine(_folder, SqliteLibrary.FileName);
        File.WriteAllBytes(path, [1, 2, 3]);

        var failure = Assert.Throws<SqliteLoadException>(() => SqliteLibrary.OpenChecked(path).Dispose());
        Assert.Contains("not the file pinned", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_RefusesAMissingFile()
    {
        var failure = Assert.Throws<SqliteLoadException>(() => SqliteLibrary.OpenChecked(Path.Combine(_folder, SqliteLibrary.FileName)).Dispose());
        Assert.Contains("missing", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_HoldsThePinnedFile_SoThatItCantBeReplacedBeforeItsLoad()
    {
        var path = Path.Combine(_folder, SqliteLibrary.FileName);
        File.Copy(Path.Combine(AppContext.BaseDirectory, SqliteLibrary.FileName), path);

        using (SqliteLibrary.OpenChecked(path))
        {
            Assert.ThrowsAny<IOException>(() => File.WriteAllBytes(path, [1, 2, 3]));
        }
    }

    [Fact]
    public void ThePin_IsTheSameVersionInTheCodeTheProjectAndTheScript()
    {
        var root = RepoFiles.Root();
        var parts = SqliteLibrary.Version.Split('.').Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToList();
        var number = string.Create(CultureInfo.InvariantCulture, $"{parts[0]}{parts[1]:00}{parts[2]:00}00");

        Assert.Contains($"<SqliteVersion>{number}</SqliteVersion>", File.ReadAllText(Path.Combine(root, "src", "Backend", "Quartermaster.Store", "Quartermaster.Store.csproj")), StringComparison.Ordinal);
        var script = File.ReadAllText(Path.Combine(root, "scripts", "get-sqlite.ps1"));
        Assert.Contains($"$version = '{number}'", script, StringComparison.Ordinal);
        Assert.Contains($"$dllSha256 = '{SqliteLibrary.Sha256}'", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SqliteOpenOptions.None)]
    [InlineData(SqliteOpenOptions.ReadOnly | SqliteOpenOptions.ReadWrite)]
    [InlineData(SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Create)]
    [InlineData(SqliteOpenOptions.Create | SqliteOpenOptions.Uri)]
    public void Open_RefusesOptionsSqliteDoesNotDefine(SqliteOpenOptions options) =>
        Assert.Throws<ArgumentException>(() => SqliteConnection.Open(":memory:", options));

    [Fact]
    public void Memdb_IsSharedByTwoConnections_AndTheReadOnlyOneIsRefusedAWrite()
    {
        var name = $"file:/{Guid.NewGuid():N}?vfs=memdb";
        using var writer = SqliteConnection.Open(name, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        writer.Execute("CREATE TABLE t (a INTEGER)");
        writer.Execute("INSERT INTO t VALUES (7)");
        writer.Execute("CREATE VIEW v AS SELECT a FROM t");

        using var reader = SqliteConnection.Open(name, SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Uri);
        using (var query = reader.Prepare("SELECT a FROM v"))
        {
            Assert.True(query.Step());
            Assert.Equal(7, query.GetInt64(0));
            Assert.False(query.Step());
        }

        var failure = Assert.Throws<SqliteException>(() => reader.Execute("INSERT INTO t VALUES (8)"));
        Assert.Equal(SqliteMethods.ReadOnly, failure.PrimaryCode);
    }

    [Fact]
    public void Deserialize_ReadsAFileWhole_SoThatTheFileCanBeReplaced()
    {
        var path = Path.Combine(_folder, "universe.db");
        using (var file = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create))
        {
            file.Execute("CREATE TABLE places (name TEXT)");
            file.Execute("INSERT INTO places VALUES ('Lorville')");
        }

        using var copy = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);
        copy.Deserialize(File.ReadAllBytes(path));
        File.Delete(path);
        File.WriteAllText(path, "replaced");

        using var query = copy.Prepare("SELECT name FROM places");
        Assert.True(query.Step());
        Assert.Equal("Lorville", query.GetText(0));
    }

    [Fact]
    public void Deserialize_ReadsAFileInWalMode()
    {
        var path = Path.Combine(_folder, "wal.db");
        using (var file = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create))
        {
            file.Execute("PRAGMA journal_mode=WAL");
            file.Execute("CREATE TABLE t (a INTEGER)");
            file.Execute("INSERT INTO t VALUES (3)");
        }

        using var copy = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);
        copy.Deserialize(File.ReadAllBytes(path));

        using var query = copy.Prepare("SELECT a FROM t");
        Assert.True(query.Step());
        Assert.Equal(3, query.GetInt64(0));
    }

    [Fact]
    public void ColumnOrigin_OfAViewsPlainColumn_NamesItsBaseTable_AndAComputedOneHasNone()
    {
        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);
        connection.Execute("CREATE TABLE t (a INTEGER)");
        connection.Execute("CREATE VIEW v AS SELECT a, a * 2 AS doubled FROM t");

        using var query = connection.Prepare("SELECT a, doubled FROM v");

        Assert.Equal(new SqliteColumnOrigin("main", "t", "a"), query.ColumnOrigin(0));
        Assert.Null(query.ColumnOrigin(1));
        Assert.Equal("doubled", query.ColumnName(1));
    }

    [Fact]
    public void MedianAndPercentileCont_AreSqlitesOwn()
    {
        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);

        using var query = connection.Prepare("WITH t(x) AS (VALUES (1), (2), (3), (10)) SELECT median(x), percentile_cont(x, 0.25) FROM t");

        Assert.True(query.Step());
        Assert.Equal(SqliteValueKind.Real, query.Kind(0));
        Assert.Equal(2.5, query.GetDouble(0));
        Assert.Equal(1.75, query.GetDouble(1));
    }

    [Fact]
    public void Prepare_RefusesASecondStatement_ButNotATrailingComment()
    {
        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);

        Assert.Throws<SqliteException>(() => connection.Prepare("SELECT 1; SELECT 2"));
        using var query = connection.Prepare("SELECT 1; -- the end");
        Assert.True(query.Step());
        Assert.Equal(1, query.GetInt64(0));
    }

    [Fact]
    public void Bind_GivesEachValueItsKind_AnEmptyTextIsNoNull_AndAnotherTypeIsRefused()
    {
        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite);
        using var query = connection.Prepare("SELECT ?, ?, ?, ?, ?, ?");

        query.Bind(1, 12L);
        query.Bind(2, 3);
        query.Bind(3, 0.25);
        query.Bind(4, "Miller's Rest ü");
        query.Bind(5, string.Empty);
        query.Bind(6, null);

        Assert.True(query.Step());
        Assert.Equal(
            [SqliteValueKind.WholeNumber, SqliteValueKind.WholeNumber, SqliteValueKind.Real, SqliteValueKind.Text, SqliteValueKind.Text, SqliteValueKind.Null],
            Enumerable.Range(0, 6).Select(query.Kind));
        Assert.Equal((12L, 3L, 0.25, "Miller's Rest ü", string.Empty), (query.GetInt64(0), query.GetInt64(1), query.GetDouble(2), query.GetText(3), query.GetText(4)));
        Assert.Throws<ArgumentException>(() => query.Bind(1, 1.5m));
        Assert.Throws<SqliteException>(() => query.Bind(7, 1L));
    }
}
