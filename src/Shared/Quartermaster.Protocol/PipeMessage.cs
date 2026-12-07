using System.Text.Json.Serialization;

namespace Quartermaster.Protocol;

/// <summary>
/// A message on the pipe between the background app and the UI process (ADR 0043, docs/app-pipe.md "The Messages").
/// Each case is a record of its own, named in the JSON by <c>type</c>, so that a case a build does not know is refused
/// rather than misread.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Refused), "refused")]
public abstract record PipeMessage;

/// <summary>Each side's first message: the protocol's version it speaks.</summary>
public sealed record Hello(int Version) : PipeMessage;

/// <summary>
/// The last message before a side closes the connection, with the reason, which holds no value from a message but the
/// protocol's versions.
/// </summary>
public sealed record Refused(string Reason) : PipeMessage;

/// <summary>The messages' JSON, generated at build time so that no reflection is needed under NativeAOT.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PipeMessage))]
internal sealed partial class PipeJsonContext : JsonSerializerContext;
