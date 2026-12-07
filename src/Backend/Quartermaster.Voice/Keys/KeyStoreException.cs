namespace Quartermaster.Voice.Keys;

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
