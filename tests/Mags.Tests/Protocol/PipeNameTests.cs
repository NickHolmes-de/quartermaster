using System.Diagnostics;
using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class PipeNameTests
{
    [Fact]
    public void ForThisSession_NamesTheSession()
    {
        using var process = Process.GetCurrentProcess();

        Assert.Equal($"Mags.{process.SessionId}.BackgroundApp", PipeName.ForThisSession());
    }
}
