using Quartermaster.Game;

namespace Quartermaster.Tests.Game;

public class WindowsGameProcessTests
{
    [Fact]
    public void ReadImageName_APathOverTheFirstBuffer_GrowsTheBufferAndReadsIt()
    {
        var path = @"C:\" + new string('a', 1500) + @"\Bin64\StarCitizen.exe";
        var sizes = new List<int>();

        var read = WindowsGameProcess.ReadImageName(Query(path, sizes), out var error);

        Assert.Equal(path, read);
        Assert.Equal(0, error);
        Assert.Equal([1024, 2048], sizes);
    }

    [Fact]
    public void ReadImageName_AnotherFailure_GivesItsCode()
    {
        var read = WindowsGameProcess.ReadImageName((Span<char> _, ref uint _) => (false, 5), out var error);

        Assert.Null(read);
        Assert.Equal(5, error);
    }

    [Fact]
    public void ReadImageName_APathLongerThanWindowsAllows_StopsGrowing()
    {
        var sizes = new List<int>();

        var read = WindowsGameProcess.ReadImageName(Query(new string('a', 40_000), sizes), out var error);

        Assert.Null(read);
        Assert.Equal(WindowsGameProcess.ErrorInsufficientBuffer, error);
        Assert.Equal(32_768, sizes[^1]);
    }

    /// <summary>
    /// A query that, as <c>QueryFullProcessImageName</c> does, fails with <c>ERROR_INSUFFICIENT_BUFFER</c> while the
    /// buffer can't hold the path and its terminating null.
    /// </summary>
    private static WindowsGameProcess.ImageNameQuery Query(string path, List<int> sizes) =>
        (Span<char> name, ref uint length) =>
        {
            sizes.Add(name.Length);
            if (path.Length + 1 > length)
            {
                return (false, WindowsGameProcess.ErrorInsufficientBuffer);
            }

            path.CopyTo(name);
            length = (uint)path.Length;
            return (true, 0);
        };
}
