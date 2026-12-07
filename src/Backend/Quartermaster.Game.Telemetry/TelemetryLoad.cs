using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry;

/// <summary>A loaded schema, with where it came from, the cache file that holds it, and how long it took.</summary>
/// <param name="CachePath">The cache file; null when none was read or written.</param>
public sealed record TelemetryLoad(ProtoSchema Schema, TelemetrySource Source, string? CachePath, TimeSpan Elapsed);
