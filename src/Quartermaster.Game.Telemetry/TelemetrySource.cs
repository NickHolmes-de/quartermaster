namespace Quartermaster.Game.Telemetry;

/// <summary>Where a schema came from.</summary>
public enum TelemetrySource
{
    /// <summary>Nowhere: the exe is missing or can't be read.</summary>
    None,

    /// <summary>The cache, since the exe has not changed.</summary>
    Cache,

    /// <summary>The exe, read in full.</summary>
    Executable,
}
