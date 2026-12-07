namespace Quartermaster.Game.Telemetry;

/// <summary>One change in a capture: when, the path, and its new value, or null when it went missing.</summary>
public readonly record struct CaptureRecord(TimeSpan Elapsed, string Path, string? Value);
