using System.Text;
using Quartermaster.Game.GameLog;

namespace Quartermaster.Tests.Game.GameLog;

public sealed class GameLogReaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-log-").FullName;
    private readonly GameLogReader _reader = new();
    private readonly string _path;

    public GameLogReaderTests() => _path = Path.Combine(_folder, "Game.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Read_AFileThatIsNotThereYet_GivesNothing() => Assert.Empty(Read());

    [Fact]
    public void Read_AFile_GivesItsLinesWithoutTheirLineEnds()
    {
        File.WriteAllText(_path, "first\r\nsecond\nthird\r\n");

        Assert.Equal(["first", "second", "third"], Read());
    }

    [Fact]
    public void Read_AgainAfterTheFileGrew_GivesOnlyTheNewLines()
    {
        File.WriteAllText(_path, "first\r\n");
        Read();
        File.AppendAllText(_path, "second\r\nthird\r\n");

        Assert.Equal(["second", "third"], Read());
        Assert.Empty(Read());
    }

    [Fact]
    public void Read_ALineNotYetWrittenWhole_IsGivenWholeAtTheNextRead()
    {
        File.WriteAllText(_path, "first\r\nsec");

        Assert.Equal(["first"], Read());

        File.AppendAllText(_path, "ond\r\n");

        Assert.Equal(["second"], Read());
    }

    [Fact]
    public void Read_ALogStartedAfresh_IsReadFromItsStart()
    {
        File.WriteAllText(_path, "an old line that is long enough\r\nanother old line\r\n");
        Read();
        File.WriteAllText(_path, "new\r\n");

        Assert.Equal(["new"], Read());
    }

    [Fact]
    public void Read_ALogReplacedByALongerOne_IsReadFromItsStart()
    {
        File.WriteAllText(_path, "<old> first line of the old log\r\n");
        Read();
        File.WriteAllText(_path, "<new> first line of the new log, which is longer\r\nsecond\r\n");

        Assert.Equal(["<new> first line of the new log, which is longer", "second"], Read());
    }

    [Fact]
    public void Read_ALogWhoseFirstLineWasStillBeingWritten_IsNotTakenForANewOne()
    {
        File.WriteAllText(_path, "<start> fir");
        Assert.Empty(Read());

        File.AppendAllText(_path, "st\r\nsecond\r\n");

        Assert.Equal(["<start> first", "second"], Read());
    }

    [Fact]
    public void Reset_StartsTheNextReadAtTheFilesStart()
    {
        File.WriteAllText(_path, "first\r\n");
        Read();
        _reader.Reset();

        Assert.Equal(["first"], Read());
    }

    [Fact]
    public void Read_AFileOpenInTheGame_IsReadWhileItIsWritten()
    {
        using var writer = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(Encoding.ASCII.GetBytes("first\r\n"));
        writer.Flush();

        Assert.Equal(["first"], Read());
    }

    [Fact]
    public void Read_ALineLongerThanAChunk_IsGivenWhole()
    {
        var longLine = new string('x', 100_000);
        File.WriteAllText(_path, longLine + "\r\nnext\r\n");

        Assert.Equal([longLine, "next"], Read());
    }

    [Fact]
    public void Read_AfterALongLine_GivesItsBufferBack()
    {
        File.WriteAllText(_path, new string('x', 500_000) + "\r\nnext\r\n");
        var smallest = _reader.BufferLength;

        Assert.Equal(2, Read().Count);
        Assert.Equal(smallest, _reader.BufferLength);
    }

    [Fact]
    public void Read_ALongLineNotYetEnded_IsKeptAcrossReads()
    {
        var longLine = new string('x', 200_000);
        File.WriteAllText(_path, longLine);

        Assert.Empty(Read());

        File.AppendAllText(_path, "y\r\n");

        Assert.Equal([longLine + "y"], Read());
    }

    [Fact]
    public void Read_ALineLongerThanTheBound_IsDropped()
    {
        File.WriteAllText(_path, new string('x', GameLogReader.LongestLine + 1) + "\r\nnext\r\n");

        Assert.Equal(["next"], Read());
    }

    [Fact]
    public void Read_ALineThatIsNotValidUtf8_IsDropped()
    {
        File.WriteAllBytes(_path, [.. "first\r\n"u8, 0x62, 0xFF, 0x61, (byte)'\r', (byte)'\n', .. "last\r\n"u8]);

        Assert.Equal(["first", "last"], Read());
    }

    [Fact]
    public void Dropped_CountsEachDroppedLineOverTheReadersLife()
    {
        File.WriteAllBytes(_path, [.. "first\r\n"u8, 0xFF, (byte)'\n', .. Enumerable.Repeat((byte)'x', GameLogReader.LongestLine + 1), (byte)'\n', .. "last\n"u8]);

        Assert.Equal(["first", "last"], Read());
        Assert.Equal(2, _reader.Dropped);
        _reader.Reset();
        Assert.Equal(2, _reader.Dropped);
    }

    [Fact]
    public void Dropped_ANewLogTheReaderFinds_KeepsTheCount()
    {
        File.WriteAllBytes(_path, [.. "an old line that is long enough\r\n"u8, 0xFF, (byte)'\n']);
        Read();

        File.WriteAllText(_path, "new\r\n");

        Assert.Equal(["new"], Read());
        Assert.Equal(1, _reader.Dropped);
    }

    [Fact]
    public void Flush_AFinalLineWithoutALineEnd_GivesIt()
    {
        File.WriteAllText(_path, "first\r\nlast");
        Assert.Equal(["first"], Read());

        List<string> lines = [];
        _reader.Flush(line => lines.Add(line.ToString()));

        Assert.Equal(["last"], lines);
        Assert.Empty(Read());
    }

    [Fact]
    public void Flush_NothingCarried_GivesNothing()
    {
        File.WriteAllText(_path, "first\r\n");
        Read();

        List<string> lines = [];
        _reader.Flush(line => lines.Add(line.ToString()));

        Assert.Empty(lines);
    }

    private List<string> Read()
    {
        List<string> lines = [];
        _reader.Read(_path, line => lines.Add(line.ToString()));
        return lines;
    }
}
