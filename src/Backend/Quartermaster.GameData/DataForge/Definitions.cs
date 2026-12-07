namespace Quartermaster.GameData.DataForge;

/// <summary>
/// A struct definition: its name, its parent's index or -1, its own fields, and an instance's size in bytes.
/// </summary>
internal sealed record StructDefinition(string Name, int Parent, int FieldCount, int FirstField, int Size);

/// <summary>
/// A property definition: its name, the struct it names for a class, pointer or reference, its data type, and
/// whether it is an array (a non-zero conversion).
/// </summary>
internal sealed record PropertyDefinition(string Name, int Struct, DataType Type, bool IsArray);

/// <summary>
/// A field of a struct as an instance lays it out: its property and its offset from the instance's start.
/// </summary>
internal sealed record FieldLayout(PropertyDefinition Property, int Offset);
