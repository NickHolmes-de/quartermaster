namespace Quartermaster.GameData.DataForge;

/// <summary>
/// A property's data type in the DataForge database (docs/locations.md "The DataForge Database").
/// </summary>
internal enum DataType
{
    Boolean = 0x01,
    SByte = 0x02,
    Int16 = 0x03,
    Int32 = 0x04,
    Int64 = 0x05,
    Byte = 0x06,
    UInt16 = 0x07,
    UInt32 = 0x08,
    UInt64 = 0x09,
    String = 0x0A,
    Single = 0x0B,
    Double = 0x0C,
    Locale = 0x0D,
    Guid = 0x0E,
    EnumChoice = 0x0F,
    Class = 0x10,
    StrongPointer = 0x110,
    WeakPointer = 0x210,
    Reference = 0x310,
}
