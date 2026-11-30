namespace Quartermaster.Voice.Keys;

/// <summary>
/// Where the cloud services' API keys are kept (docs/voice.md "The Keys", DATA-15): Windows' Credential Manager, so
/// that a test stands in for it. A key is read only when a call needs it, and is never kept in a field.
/// </summary>
public interface IKeyStore
{
    /// <summary>Whether a key is kept for the service.</summary>
    /// <exception cref="KeyStoreException">Windows refused the call.</exception>
    bool Has(string service);

    /// <summary>The service's key, for the one request that needs it; null when none is kept.</summary>
    /// <exception cref="KeyStoreException">Windows refused the call.</exception>
    string? Read(string service);

    /// <summary>Keeps the key for the service, replacing one kept before.</summary>
    /// <exception cref="KeyStoreException">Windows refused the call.</exception>
    void Write(string service, ReadOnlySpan<char> key);

    /// <summary>Forgets the service's key; false when none was kept.</summary>
    /// <exception cref="KeyStoreException">Windows refused the call.</exception>
    bool Remove(string service);
}

/// <summary>The cloud services whose keys the app keeps, and the shape of each one's key.</summary>
public static class ApiKeys
{
    /// <summary>Anthropic's Messages API (ADR 0012).</summary>
    public const string Anthropic = "anthropic";

    /// <summary>Every service, in the order the console lists them.</summary>
    public static IReadOnlyList<string> Services { get; } = [Anthropic];

    /// <summary>The credential's name in Windows' Credential Manager: <c>Quartermaster/anthropic</c>.</summary>
    public static string Target(string service) => $"Quartermaster/{service}";

    /// <summary>
    /// Whether <paramref name="key"/> has the service's shape: Anthropic's starts <c>sk-ant-</c>, with no space in
    /// it. Nothing is sent to check it, so that setting a key costs nothing.
    /// </summary>
    public static bool HasShape(string service, ReadOnlySpan<char> key) => service switch
    {
        Anthropic => key.StartsWith("sk-ant-", StringComparison.Ordinal)
            && key.Length >= 20
            && !key.ContainsAny(" \t\r\n"),
        _ => false,
    };
}

/// <summary>Windows refused a call of the Credential Manager; the message holds its error code, never a key.</summary>
public sealed class KeyStoreException : Exception
{
    public KeyStoreException()
    {
    }

    public KeyStoreException(string message)
        : base(message)
    {
    }

    public KeyStoreException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public KeyStoreException(string call, int errorCode)
        : base($"{call} failed with Windows error {errorCode}")
    {
        HResult = errorCode;
    }
}
