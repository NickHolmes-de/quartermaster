namespace Mags.Protocol;

/// <summary>
/// The protocol's version, which each side's hello carries (docs/app-pipe.md "The Handshake"). It is raised by each
/// change to what crosses the pipe. It is not a member of the messages' hierarchies, since each hello's own
/// <c>Version</c> would hide it.
/// </summary>
public static class ProtocolVersion
{
    /// <summary>The version this build speaks.</summary>
    public const int Current = 6;
}
