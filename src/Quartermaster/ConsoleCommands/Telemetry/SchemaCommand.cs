using System.CommandLine;
using System.Diagnostics;
using System.Globalization;
using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;

namespace Quartermaster.ConsoleCommands.Telemetry;

/// <summary>
/// <c>Quartermaster.exe telemetry-schema [--fields] [&lt;channel folder | exe&gt;]</c>: reads the telemetry
/// definitions out of the game's exe, or from the cache, and prints the service, its methods and how long
/// it took (docs/telemetry.md "The Definitions"). It is for the developer, and logs to the console, never
/// to the app's log.
/// </summary>
internal static class SchemaCommand
{
    public const string Name = "telemetry-schema";

    /// <summary>The command, with its option and argument, for the root command (ADR 0007).</summary>
    public static Command Create()
    {
        var fields = new Option<bool>("--fields") { Description = "Also print every message and enum." };
        var folder = FolderArgument();
        var command = new Command(Name, "Read the telemetry definitions out of the game's exe, or from the cache, and print the service and its methods.")
        {
            fields,
            folder,
        };
        command.SetAction((parse, _) => RunAsync(parse.GetValue(fields), parse.GetValue(folder)));
        return command;
    }

    /// <summary>
    /// The game folder both commands take, as the override does; with none, the running game's. A token
    /// that starts with a dash is an option the command does not have, which the library would otherwise
    /// take as the folder.
    /// </summary>
    internal static Argument<string?> FolderArgument()
    {
        var folder = new Argument<string?>("folder")
        {
            Arity = ArgumentArity.ZeroOrOne,
            Description = "The game's channel folder, its Bin64 folder or its StarCitizen.exe. The running game when left out.",
        };
        folder.Validators.Add(result =>
        {
            if (result.Tokens is [{ Value: var text }] && text.StartsWith('-'))
            {
                result.AddError($"Unrecognized option '{text}'.");
            }
        });
        return folder;
    }

    /// <summary>The error for a game that is not found, in the folder named or running.</summary>
    internal static string NoGame(string? folder) =>
        folder is not null ? $"No game folder: {folder}" : "The game is not running, so name its folder. --help shows how.";

    /// <summary>
    /// Exits 0 when the service was found, 1 when it was not, and 2 when no game is found. With
    /// <paramref name="withFields"/> it also prints every message and enum.
    /// </summary>
    private static async Task<int> RunAsync(bool withFields, string? folder)
    {
        var install = FindInstall(folder);
        if (install is null)
        {
            await Console.Error.WriteLineAsync(NoGame(folder));
            return AppCommands.WrongArguments;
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
