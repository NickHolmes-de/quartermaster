using System.Globalization;
using Quartermaster.Game.Telemetry.Setup;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// The ports the telemetry service may listen on: the one in the channel's <c>user.cfg</c> first, then
/// 2942, which 4.10 LIVE takes whatever <c>user.cfg</c> says (docs/telemetry.md "Switching It On").
/// </summary>
internal static class TelemetryPorts
{
    /// <summary>The port 4.10 LIVE listens on.</summary>
    public const int Default = 2942;

    /// <summary>The setting in <c>user.cfg</c> that names the port.</summary>
    public const string PortSetting = "grpc.client.server.port";

    /// <summary>The ports to try, in order; 2942 alone when <c>user.cfg</c> is missing or names none.</summary>
    public static IReadOnlyList<int> For(GameInstall install)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(UserConfig.PathOf(install));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [Default];
        }

        return FromLines(lines) is { } port && port != Default ? [port, Default] : [Default];
    }

    /// <summary>
    /// The port a <c>user.cfg</c>'s lines name: the last <c>grpc.client.server.port = N</c>, as the game
    /// takes a setting's last line; null when none names a port from 1 to 65535.
    /// </summary>
    public static int? FromLines(IEnumerable<string> lines)
    {
        int? port = null;
        foreach (var value in UserConfig.Values(lines, PortSetting))
        {
            if (Parse(value) is { } number)
            {
                port = number;
            }
        }

        return port;
    }

    /// <summary>A port from 1 to 65535; null for any other text.</summary>
    public static int? Parse(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 65535
            ? number
            : null;
}
