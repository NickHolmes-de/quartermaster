using System.Reflection;

namespace Quartermaster.Tests;

public class BuildVersionTests
{
    [Fact]
    public void Informational_IsTheAssemblysInformationalVersion()
    {
        var stamped = typeof(BuildVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        Assert.Equal(BuildVersion.Informational, stamped);
        Assert.Matches(@"^\d+\.\d+\.\d+\+[0-9a-f]+(\.dirty)?$", BuildVersion.Informational);
    }
}
