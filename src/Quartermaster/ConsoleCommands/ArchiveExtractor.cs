using System.Diagnostics;

namespace Quartermaster.ConsoleCommands;

/// <summary>Unpacks named members of an archive into a folder, so that the tests need no <c>tar.exe</c>.</summary>
internal interface IArchiveExtractor
{
    /// <summary>Whether the extractor can run on this PC.</summary>
    bool Available { get; }

    /// <summary>Unpacks <paramref name="members"/> of <paramref name="archive"/> into <paramref name="folder"/>, under their paths in it.</summary>
    /// <exception cref="IOException">The archive could not be unpacked.</exception>
    void Extract(string archive, string folder, IReadOnlyList<string> members);
}

/// <summary>
/// Windows' own <c>tar.exe</c>, from the system folder by its full path so that no other copy on the search path runs,
/// which reads bzip2, so that the app needs no package for it (#160). Only the members named are written.
/// </summary>
internal sealed class TarExtractor : IArchiveExtractor
{
    private static readonly string Tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");

    public bool Available => File.Exists(Tar);

    public void Extract(string archive, string folder, IReadOnlyList<string> members)
    {
        var start = new ProcessStartInfo(Tar)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in (string[])["-xjf", archive, "-C", folder, .. members])
        {
            start.ArgumentList.Add(argument);
        }

        using var tar = Process.Start(start) ?? throw new IOException("tar.exe did not start");
        // Read both streams, so that a full pipe never stalls it; what it says is not shown or kept.
        var output = tar.StandardOutput.ReadToEndAsync();
        var error = tar.StandardError.ReadToEndAsync();
        tar.WaitForExit();
        Task.WaitAll(output, error);
        if (tar.ExitCode != 0)
        {
            throw new IOException($"tar.exe exited with {tar.ExitCode}");
        }
    }
}
