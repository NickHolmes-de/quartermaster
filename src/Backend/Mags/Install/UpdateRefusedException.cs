namespace Mags.Install;

/// <summary>
/// An update, or a request for one, the app refuses (INSTALL-7 to INSTALL-10). <see cref="Exception.Message"/> is one of
/// the app's own sentences, with no path, address or value from the feed, so that it may be logged as it is.
/// </summary>
internal sealed class UpdateRefusedException : Exception
{
    public UpdateRefusedException()
    {
    }

    public UpdateRefusedException(string message)
        : base(message)
    {
    }

    public UpdateRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
