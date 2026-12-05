namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>What a <see cref="ProtoFieldType"/> is called.</summary>
public static class ProtoFieldTypes
{
    private const string Prefix = "Type";

    /// <summary>The type as a <c>.proto</c> file writes it, such as <c>double</c> or <c>sfixed32</c>; <c>unknown</c> for one the decoder does not know.</summary>
    public static string Keyword(ProtoFieldType type)
    {
        var name = type.ToString();
        return (name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name).ToLowerInvariant();
    }
}
