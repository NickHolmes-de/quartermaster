using System.Diagnostics;
using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// <c>Quartermaster.exe telemetry-schema [&lt;channel folder | exe&gt;]</c>: reads the telemetry
/// definitions out of the game's exe, or from the cache, and prints the service, its methods and how long
/// it took (docs/telemetry.md "The Definitions"). It is for the developer, and logs to the console, never
/// to the app's log.
/// </summary>
internal static class SchemaCommand
{
    public const string Name = "telemetry-schema";

    private const string FieldsOption = "--fields";

    private const string Usage =
        "Usage: Quartermaster.exe telemetry-schema [--fields] [<channel folder | Bin64 folder | StarCitizen.exe>]";

    /// <summary>
    /// Exits 0 when the service was found, 1 when it was not, and 2 when the arguments are wrong or no
    /// game is found. With <c>--fields</c> it also prints every message and enum.
    /// </summary>
    public static async Task<int> RunAsync(string[] args)
    {
        var withFields = args.Length > 0 && args[0] == FieldsOption;
        var rest = withFields ? args[1..] : args;
        if (rest.Length > 1 || rest.Any(arg => arg.StartsWith("--", StringComparison.Ordinal)))
        {
            await Console.Error.WriteLineAsync(Usage);
            return 2;
        }

        var install = FindInstall(rest.Length == 1 ? rest[0] : null);
        if (install is null)
        {
            await Console.Error.WriteLineAsync(rest.Length == 1 ? $"No game folder: {rest[0]}" : $"The game is not running, so name its folder.\n{Usage}");
            return 2;
        }

        using var log = new AppLog(Console.Out, TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        {
            DebugEnabled = true,
        };
        var exe = TelemetryDefinitions.ExecutablePath(install);
        var build = File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).ProductVersion : null;
        log.Info($"Reading the telemetry definitions of {install.Channel} {build}");

        var load = await new TelemetryDefinitions(TelemetryDefinitions.DefaultCacheFolder, log).LoadAsync(install, CancellationToken.None);
        var milliseconds = load.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
        Console.WriteLine($"From: {load.Source}, in {milliseconds} ms");
        foreach (var file in load.Schema.Files)
        {
            Console.WriteLine($"File: {file.Name}, {file.Messages.Count} messages, {file.Enums.Count} enums");
            if (withFields)
            {
                PrintFields(file);
            }
        }

        if (load.Schema.Service(TelemetryDefinitions.ServiceName) is not { } service)
        {
            Console.WriteLine($"No {TelemetryDefinitions.ServiceName}");
            return 1;
        }

        Console.WriteLine($"Service: {service.FullName}");
        foreach (var method in service.Methods)
        {
            var kind = (method.ClientStreaming, method.ServerStreaming) switch
            {
                (false, false) => "unary",
                (false, true) => "server streaming",
                (true, false) => "client streaming",
                (true, true) => "bidirectional",
            };
            Console.WriteLine($"  {method.Name}({method.InputType}) returns {method.OutputType}, {kind}");
        }

        if (load.CachePath is { } cache)
        {
            Console.WriteLine($"Protoset: {cache}");
        }

        return 0;
    }

    /// <summary>
    /// The install a command names: the folder given, as the override takes it, or else the running
    /// game's; null when neither is found.
    /// </summary>
    internal static GameInstall? FindInstall(string? folder) =>
        folder is not null
            ? GameInstall.FromSetting(folder)
            : new WindowsGameProcess().Find()?.ExecutablePath is { } path ? GameInstall.FromExecutable(path) : null;

    /// <summary>Prints each message with its fields, <c>name = number type</c>, and each enum with its values.</summary>
    private static void PrintFields(ProtoFile file)
    {
        foreach (var message in file.Messages)
        {
            Console.WriteLine($"  message {message.FullName}");
            foreach (var field in message.Fields)
            {
                var type = field.TypeName ?? field.Type.ToString().ToLowerInvariant();
                Console.WriteLine($"    {field.Name} = {field.Number} {(field.Repeated ? "repeated " : "")}{type}");
            }
        }

        foreach (var protoEnum in file.Enums)
        {
            Console.WriteLine($"  enum {protoEnum.FullName}");
            foreach (var (name, number) in protoEnum.Values)
            {
                Console.WriteLine($"    {name} = {number}");
            }
        }
    }
}
