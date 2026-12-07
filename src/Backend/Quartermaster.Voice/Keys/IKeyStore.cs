namespace Quartermaster.Voice.Keys;

/// <summary>
/// Where the cloud services' API keys are kept (docs/voice-llm-allow-list.md "The Keys", DATA-15): Windows' Credential
/// Manager, so that a test stands in for it. A key is read only when a call needs it, and is never kept in a field.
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
