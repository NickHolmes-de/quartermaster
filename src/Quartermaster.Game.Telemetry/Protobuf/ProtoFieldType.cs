namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// A field's type, named and numbered as <c>FieldDescriptorProto.Type</c> names and numbers them (<c>TYPE_DOUBLE</c> is
/// <see cref="TypeDouble"/>), so that no member is named after a .NET type (CA1720). <see cref="ProtoFieldTypes.Keyword"/>
/// gives the type as a <c>.proto</c> file writes it.
/// </summary>
public enum ProtoFieldType
{
    /// <summary>A number the decoder does not know.</summary>
    Unknown = 0,
    TypeDouble = 1,
    TypeFloat = 2,
    TypeInt64 = 3,
    TypeUInt64 = 4,
    TypeInt32 = 5,
    TypeFixed64 = 6,
    TypeFixed32 = 7,
    TypeBool = 8,
    TypeString = 9,
    TypeGroup = 10,
    TypeMessage = 11,
    TypeBytes = 12,
    TypeUInt32 = 13,
    TypeEnum = 14,
    TypeSFixed32 = 15,
    TypeSFixed64 = 16,
    TypeSInt32 = 17,
    TypeSInt64 = 18,
}
