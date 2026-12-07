using System.Diagnostics;
using Quartermaster.Protocol;

namespace Quartermaster.Tests.Protocol;

public sealed class PipeNameTests
{
    [Fact]
    public void ForThisSession_NamesTheSession()
    {
        using var process = Process.GetCurrentProcess();

        Assert.Equal($"Quartermaster.{process.SessionId}.BackgroundApp", PipeName.ForThisSession());
    }
}
