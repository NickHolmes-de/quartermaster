using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// Why a connection was refused (docs/app-pipe.md "The Handshake"): a fixed set, written as a camelCase string, which
/// the UI puts into words, so that no text crosses the pipe in a refusal.
/// </summary>
[JsonConverter(typeof(RefusalReasonConverter))]
public enum RefusalReason
{
    /// <summary>The other side speaks another version of the protocol.</summary>
    VersionDiffers,

    /// <summary>The client sent no hello in time.</summary>
    NoHelloInTime,

    /// <summary>The first message was no hello.</summary>
    FirstMessageNotHello,

    /// <summary>A message's length was outside the bound.</summary>
    LengthOutsideBound,

    /// <summary>A message's JSON was no message of this direction that this build knows.</summary>
    NotAMessage,

    /// <summary>The pipe belongs to another account. The client finds this itself, and it is never sent.</summary>
    AnotherAccountsPipe,
}

/// <summary>The log's sentence for each <see cref="RefusalReason"/>, written once.</summary>
public static class RefusalReasonSentences
{
    extension(RefusalReason reason)
    {
        /// <summary>The reason as the app's log says it, with no value from a message.</summary>
        public string Sentence => reason switch
        {
            RefusalReason.VersionDiffers => "The protocol's versions differ",
            RefusalReason.NoHelloInTime => "No hello came in time",
            RefusalReason.FirstMessageNotHello => "The first message must be a hello",
            RefusalReason.LengthOutsideBound => "The message's length is outside the bound",
            RefusalReason.NotAMessage => "The message was not understood",
            RefusalReason.AnotherAccountsPipe => "The pipe belongs to another account",
            _ => $"A reason this build does not know ({reason})",
        };
    }
}

/// <summary>Writes a <see cref="RefusalReason"/> as its camelCase name, and reads no number, so that only a named reason is taken.</summary>
internal sealed class RefusalReasonConverter() : JsonStringEnumConverter<RefusalReason>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
