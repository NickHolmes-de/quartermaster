using System.CommandLine;
using Quartermaster.Voice.Keys;
using Quartermaster.Voice.Native;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// <c>Quartermaster.exe key set|remove &lt;service&gt;</c> and <c>key status</c>: keeps a cloud service's API key in
/// Windows' Credential Manager, or forgets it, or says which are set (docs/voice-llm-allow-list.md "The Keys"). The key
/// is read from the console without echo, never from an argument, an environment variable or a file (DATA-22), and is
/// never printed, in whole or in part.
/// </summary>
internal static class KeyCommand
{
    public const string Name = "key";

    public static Command Create()
    {
        var setService = ServiceArgument();
        var set = new Command("set", "Keep a service's API key: paste it when asked; it is not shown.") { setService };
        set.SetAction(parse => Set(parse.GetValue(setService)!, ReadSecret, new CredentialKeyStore(), Console.Out));

        var removeService = ServiceArgument();
        var remove = new Command("remove", "Forget a service's API key.") { removeService };
        remove.SetAction(parse => Remove(parse.GetValue(removeService)!, new CredentialKeyStore(), Console.Out));

        var status = new Command("status", "Say which services' API keys are set, without showing any part of them.");
        status.SetAction(_ => Status(new CredentialKeyStore(), Console.Out));

        return new Command(Name, "Keep, forget or check the cloud services' API keys.") { set, remove, status };
    }

    /// <summary>
    /// Reads a key into <paramref name="buffer"/> and gives its length; -1 when the input can't be read without echo.
    /// </summary>
    internal delegate int SecretReader(Span<char> buffer);

    /// <summary>The longest key read; a longer one is cut there, and fails its shape.</summary>
    internal const int SecretRoom = 512;

    /// <summary>
    /// Reads the key, checks its shape, and keeps it, replacing one set before. Then tells the player to set a monthly
    /// spending limit at the service (CLOUD-8). Sends nothing. Exits 0 when kept, 1 when not, and 2 for a key of the
    /// wrong shape. The key is read into a buffer on the stack, so that it is never on the heap, where a compaction
    /// can leave copies no clearing reaches, and the buffer is cleared.
    /// </summary>
    /// <param name="readSecret">Reads the key without echo.</param>
    internal static int Set(string service, SecretReader readSecret, IKeyStore store, TextWriter output)
    {
        Span<char> buffer = stackalloc char[SecretRoom];
        return Set(service, readSecret, store, output, buffer);
    }

    /// <summary>The same, reading into <paramref name="buffer"/>, which is cleared, for the tests to see that it is.</summary>
    internal static int Set(string service, SecretReader readSecret, IKeyStore store, TextWriter output, Span<char> buffer)
    {
        output.WriteLine($"Paste the {service} API key and press Enter. It is not shown.");
        try
        {
            var length = readSecret(buffer);
            if (length < 0)
            {
                output.WriteLine("The key must be typed or pasted into the console, not read from a file or a pipe.");
                return 1;
            }

            var key = buffer[..length].Trim();
            if (key.IsEmpty)
            {
                output.WriteLine("No key was given, so nothing changed.");
                return 1;
            }

            if (!ApiKeys.HasShape(service, key))
            {
                output.WriteLine($"That is not the shape of a {service} API key (it starts sk-ant-), so it was not kept.");
                return 2;
            }

            store.Write(service, key);
        }
        catch (KeyStoreException e)
        {
            output.WriteLine($"The key can't be kept: {e.Message}.");
            return 1;
        }
        finally
        {
            buffer.Clear();
        }

        output.WriteLine($"The {service} key is kept by Windows' Credential Manager, on this PC only.");
        output.WriteLine("Set a monthly spending limit for it in the Anthropic Console's limits, since only Anthropic can cap");
        output.WriteLine("what the key spends. Nothing was sent: the first question by voice is the key's test.");
        return 0;
    }

    /// <summary>Forgets the key. Exits 0 when it was removed or none was set, and 1 when Windows refused.</summary>
    internal static int Remove(string service, IKeyStore store, TextWriter output)
    {
        try
        {
            output.WriteLine(store.Remove(service) ? $"The {service} key was removed." : $"No {service} key was set.");
            return 0;
        }
        catch (KeyStoreException e)
        {
            output.WriteLine($"The key can't be removed: {e.Message}.");
            return 1;
        }
    }

    /// <summary>Says for each service whether its key is set, never any part of it.</summary>
    internal static int Status(IKeyStore store, TextWriter output)
    {
        try
        {
            foreach (var service in ApiKeys.Services)
            {
                output.WriteLine($"{service}: {(store.Has(service) ? "set" : "not set: questions and other phrasings won't be answered")}");
            }

            return 0;
        }
        catch (KeyStoreException e)
        {
            output.WriteLine($"The keys can't be read: {e.Message}.");
            return 1;
        }
    }

    /// <summary>
    /// Reads a line from the console into <paramref name="buffer"/> without echoing it, with Backspace working, and
    /// gives its length; -1 when the input is redirected, so that a key is never read from a file or a pipe (DATA-22).
    /// The caller clears the buffer.
    /// </summary>
    private static int ReadSecret(Span<char> buffer)
    {
        if (Console.IsInputRedirected)
        {
            return -1;
        }

        var length = 0;
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                length = Math.Max(0, length - 1);
            }
            else if (!char.IsControl(key.KeyChar) && length < buffer.Length)
            {
                buffer[length++] = key.KeyChar;
            }
        }

        Console.WriteLine();
        return length;
    }

    private static Argument<string> ServiceArgument()
    {
        var service = new Argument<string>("service") { Description = "The service: anthropic." };
        service.AcceptOnlyFromAmong([.. ApiKeys.Services]);
        return service;
    }
}
