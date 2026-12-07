using Mags.App;
using Mags.Logging;
using Mags.Tests.Voice;
using Mags.Voice.Keys;

namespace Mags.Tests.App;

public sealed class OldNameTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mags-old-name-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Old => Path.Combine(_root, OldName.Name);

    private string New => Path.Combine(_root, AppFolder.Name);

    [Fact]
    public void Folder_TheOldOnly_MovesItWholeAndRenamesTheLogs()
    {
        Directory.CreateDirectory(Path.Combine(Old, "universe"));
        File.WriteAllText(Path.Combine(Old, "ledger.jsonl"), "ledger");
        File.WriteAllText(Path.Combine(Old, OldName.LogFileName), "last run");
        File.WriteAllText(Path.Combine(Old, OldName.PreviousLogFileName), "run before");

        var note = OldName.Folder(Old, New);

        Assert.Equal(new MoveNote(false, "The app's folder was moved from its old name"), note);
        Assert.False(Directory.Exists(Old));
        Assert.Equal("ledger", File.ReadAllText(Path.Combine(New, "ledger.jsonl")));
        Assert.True(Directory.Exists(Path.Combine(New, "universe")));
        Assert.Equal("last run", File.ReadAllText(Path.Combine(New, AppLog.FileName)));
        Assert.Equal("run before", File.ReadAllText(Path.Combine(New, AppLog.PreviousFileName)));
        Assert.False(File.Exists(Path.Combine(New, OldName.LogFileName)));
    }

    [Fact]
    public void Folder_BothFolders_MovesNothingAndWarns()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "ledger.jsonl"), "old");
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(New, "ledger.jsonl"), "new");

        var note = OldName.Folder(Old, New);

        Assert.True(note?.IsWarning);
        Assert.Contains("left as it is", note?.Text, StringComparison.Ordinal);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Old, "ledger.jsonl")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "ledger.jsonl")));
    }

    [Fact]
    public void Folder_NeitherFolder_DoesNothingAndSaysNothing()
    {
        Assert.Null(OldName.Folder(Old, New));
        Assert.False(Directory.Exists(New));
    }

    [Fact]
    public void Folder_AFailedMove_LeavesTheOldFolderWholeAndWarnsByType()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "ledger.jsonl"), "ledger");

        var note = OldName.Folder(Old, New, (_, _) => throw new IOException("in use"));

        Assert.True(note?.IsWarning);
        Assert.Contains("IOException", note?.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(_root, note?.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ledger", File.ReadAllText(Path.Combine(Old, "ledger.jsonl")));
        Assert.False(Directory.Exists(New));
    }

    [Fact]
    public void Folder_AFileHeldOpenInTheOldFolder_LeavesItWhole()
    {
        Directory.CreateDirectory(Old);
        var path = Path.Combine(Old, OldName.LogFileName);

        // As a build before the rename, still running, holds its log.
        MoveNote? note;
        using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            note = OldName.Folder(Old, New);
        }

        Assert.True(note?.IsWarning);
        Assert.True(File.Exists(path));
        Assert.False(Directory.Exists(New));
    }

    [Fact]
    public void Keys_TheOldOnly_MovesTheKeyAndDeletesTheOld()
    {
        var old = new FakeKeyStore();
        old.Keys[ApiKeys.Anthropic] = "sk-ant-old";
        var current = new FakeKeyStore();

        var notes = OldName.Keys(old, current).ToList();

        Assert.Equal([new MoveNote(false, "The anthropic key was moved from the app's old name")], notes);
        Assert.Equal("sk-ant-old", current.Keys[ApiKeys.Anthropic]);
        Assert.Empty(old.Keys);
    }

    [Fact]
    public void Keys_BothKept_LeavesBothAndWarns()
    {
        var old = new FakeKeyStore();
        old.Keys[ApiKeys.Anthropic] = "sk-ant-old";
        var current = new FakeKeyStore();
        current.Keys[ApiKeys.Anthropic] = "sk-ant-new";

        var note = Assert.Single(OldName.Keys(old, current));

        Assert.True(note.IsWarning);
        Assert.Equal("sk-ant-old", old.Keys[ApiKeys.Anthropic]);
        Assert.Equal("sk-ant-new", current.Keys[ApiKeys.Anthropic]);
    }

    [Fact]
    public void Keys_TheSameKeyUnderBoth_DeletesTheOld()
    {
        var old = new FakeKeyStore();
        old.Keys[ApiKeys.Anthropic] = "sk-ant-same";
        var current = new FakeKeyStore();
        current.Keys[ApiKeys.Anthropic] = "sk-ant-same";

        var note = Assert.Single(OldName.Keys(old, current));

        Assert.False(note.IsWarning);
        Assert.Empty(old.Keys);
        Assert.Equal("sk-ant-same", current.Keys[ApiKeys.Anthropic]);
    }

    [Fact]
    public void Keys_TheOldCantBeDeleted_KeepsTheMovedKeyAndWarns()
    {
        var old = new UndeletableKeyStore();
        old.Keys.Keys[ApiKeys.Anthropic] = "sk-ant-old";
        var current = new FakeKeyStore();

        var note = Assert.Single(OldName.Keys(old, current));

        Assert.True(note.IsWarning);
        Assert.Contains("can't be deleted", note.Text, StringComparison.Ordinal);
        Assert.Equal("sk-ant-old", current.Keys[ApiKeys.Anthropic]);
    }

    [Fact]
    public void BuildRunning_TheOldGuardHeldOrNot_SaysWhether()
    {
        var name = @"Local\Mags.Tests." + Guid.NewGuid();

        Assert.False(OldName.BuildRunning(name));
        using (SingleInstance.TryAcquire(name))
        {
            Assert.True(OldName.BuildRunning(name));
        }

        Assert.False(OldName.BuildRunning(name));
    }

    [Fact]
    public void Keys_NoneUnderTheOldName_SaysNothing() =>
        Assert.Empty(OldName.Keys(new FakeKeyStore(), new FakeKeyStore()));

    [Fact]
    public void Keys_WindowsRefuses_WarnsByTypeAndKeepsTheOld()
    {
        var old = new FakeKeyStore();
        old.Keys[ApiKeys.Anthropic] = "sk-ant-old";
        var current = new FakeKeyStore { Failure = 5 };

        var note = Assert.Single(OldName.Keys(old, current));

        Assert.True(note.IsWarning);
        Assert.Contains(nameof(KeyStoreException), note.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-ant", note.Text, StringComparison.Ordinal);
        Assert.Equal("sk-ant-old", old.Keys[ApiKeys.Anthropic]);
    }

    /// <summary>A key store whose deletes Windows refuses.</summary>
    private sealed class UndeletableKeyStore : IKeyStore
    {
        public FakeKeyStore Keys { get; } = new();

        public bool Has(string service) => Keys.Has(service);

        public string? Read(string service) => Keys.Read(service);

        public void Write(string service, ReadOnlySpan<char> key) => Keys.Write(service, key);

        public bool Remove(string service) => throw new KeyStoreException("CredDeleteW", 5);
    }
}
