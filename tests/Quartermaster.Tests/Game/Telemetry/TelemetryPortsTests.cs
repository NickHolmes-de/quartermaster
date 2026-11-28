using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Setup;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryPortsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("telemetry-ports-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("grpc.client.server.port = 50051", 50051)]
    [InlineData("  GRPC.Client.Server.Port=50052  ", 50052)]
    [InlineData("grpc.client.server.port = 50053 ; a comment", 50053)]
    [InlineData("; grpc.client.server.port = 50051", null)]
    [InlineData("-- grpc.client.server.port = 50051", null)]
    [InlineData("grpc.client.server.port = 0", null)]
    [InlineData("grpc.client.server.port = 70000", null)]
    [InlineData("grpc.client.server.port = x", null)]
    [InlineData("grpc.client.server.enabled = 1", null)]
    public void FromLines_OneLine_GivesItsPort(string line, int? port)
    {
        Assert.Equal(port, TelemetryPorts.FromLines([line]));
    }

    [Fact]
    public void FromLines_TwoPorts_GivesTheLast()
    {
        Assert.Equal(50052, TelemetryPorts.FromLines(["grpc.client.server.port = 50051", "r_displayInfo = 0", "grpc.client.server.port = 50052"]));
    }

    [Fact]
    public void For_NoUserConfig_IsTheDefaultPort()
    {
        Assert.Equal([TelemetryPorts.Default], TelemetryPorts.For(new GameInstall(_folder, "LIVE")));
    }

    [Fact]
    public void For_APortInUserConfig_IsThatPortThenTheDefault()
    {
        var install = new GameInstall(_folder, "LIVE");
        File.WriteAllLines(UserConfig.PathOf(install), ["grpc.client.server.enabled = 1", "grpc.client.server.port = 50051"]);

        Assert.Equal([50051, TelemetryPorts.Default], TelemetryPorts.For(install));
    }

    [Fact]
    public void For_TheDefaultPortInUserConfig_IsTriedOnce()
    {
        var install = new GameInstall(_folder, "LIVE");
        File.WriteAllLines(UserConfig.PathOf(install), ["grpc.client.server.port = 2942"]);

        Assert.Equal([TelemetryPorts.Default], TelemetryPorts.For(install));
    }
}
