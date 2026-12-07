namespace Quartermaster.GameData.DataForge;

/// <summary>
/// An instance of a struct in the DataForge database, whose fields are read by name: its parents' fields first,
/// then its own (docs/locations.md "The DataForge Database"). A field the struct lacks, or one read as a type it
/// is not, throws <see cref="InvalidDataException"/>, so that a patch that renames a field fails with its name.
/// </summary>
internal sealed class DataForgeInstance
{
    private readonly DataForgeDatabase _database;
    private readonly int _struct;
    private readonly int _offset;

    internal DataForgeInstance(DataForgeDatabase database, int structIndex, int offset)
    {
        _database = database;
        _struct = structIndex;
        _offset = offset;
    }

    /// <summary>
    /// The name of its struct.
    /// </summary>
    public string StructName => _database.StructName(_struct);

    /// <summary>
    /// Whether its struct, or a parent of it, has a field named <paramref name="name"/>.
    /// </summary>
    public bool HasField(string name) => _database.FindField(_struct, name) is not null;

    /// <summary>
    /// A boolean field.
    /// </summary>
    public bool GetBoolean(string name) => _database.ReadBoolean(At(name, DataType.Boolean));

    /// <summary>
    /// A signed 32-bit integer field.
    /// </summary>
    public int GetInt32(string name) => _database.ReadInt32(At(name, DataType.Int32));

    /// <summary>
    /// A signed 64-bit integer field.
    /// </summary>
    public long GetInt64(string name) => _database.ReadInt64(At(name, DataType.Int64));

    /// <summary>
    /// An unsigned 32-bit integer field.
    /// </summary>
    public uint GetUInt32(string name) => _database.ReadUInt32(At(name, DataType.UInt32));

    /// <summary>
    /// A single-precision field.
    /// </summary>
    public float GetSingle(string name) => _database.ReadSingle(At(name, DataType.Single));

    /// <summary>
    /// A double-precision field.
    /// </summary>
    public double GetDouble(string name) => _database.ReadDouble(At(name, DataType.Double));

    /// <summary>
    /// A GUID field.
    /// </summary>
    public Guid GetGuid(string name) => _database.ReadGuid(At(name, DataType.Guid));

    /// <summary>
    /// A string, locale or enum field, from the first string table. A locale is its key, such as <c>@Stanton1b</c>.
    /// </summary>
    public string GetString(string name)
    {
        var (field, offset) = Field(name);
        return field.Property.Type is DataType.String or DataType.Locale or DataType.EnumChoice && !field.Property.IsArray
            ? _database.ReadValueString(offset)
            : throw WrongType(field, "a string");
    }

    /// <summary>
    /// Whether a string, locale or enum field is <paramref name="utf8"/>, compared as bytes, so that nothing is decoded.
    /// </summary>
    public bool StringIs(string name, ReadOnlySpan<byte> utf8)
    {
        var (field, offset) = Field(name);
        return field.Property.Type is DataType.String or DataType.Locale or DataType.EnumChoice && !field.Property.IsArray
            ? _database.ValueStringIs(offset, utf8)
            : throw WrongType(field, "a string");
    }

    /// <summary>
    /// The strings of an array of strings, locales or enums.
    /// </summary>
    public IReadOnlyList<string> GetStrings(string name)
    {
        var (field, offset) = Field(name);
        if (field.Property.Type is not (DataType.String or DataType.Locale or DataType.EnumChoice) || !field.Property.IsArray)
        {
            throw WrongType(field, "an array of strings");
        }

        return _database.ReadStringArray(field.Property.Type, offset);
    }

    /// <summary>
    /// The record a reference field names, or null when it names none or a record the database lacks.
    /// </summary>
    public DataForgeRecord? GetReference(string name) => _database.ReadReference(At(name, DataType.Reference));

    /// <summary>
    /// The GUID a reference field names, <see cref="Guid.Empty"/> for none, so that a reference to a record the database
    /// lacks can be told from none.
    /// </summary>
    public Guid GetReferenceId(string name) => _database.ReadGuid(At(name, DataType.Reference) + 4);

    /// <summary>
    /// The records an array of references names, each null when it names none or a record the database lacks.
    /// </summary>
    public IReadOnlyList<DataForgeRecord?> GetReferences(string name) => _database.ReadReferenceArray(AtArray(name, DataType.Reference));

    /// <summary>
    /// A class field held inline.
    /// </summary>
    public DataForgeInstance GetClass(string name)
    {
        var (field, offset) = Field(name);
        return field.Property.Type == DataType.Class && !field.Property.IsArray
            ? new DataForgeInstance(_database, field.Property.Struct, offset)
            : throw WrongType(field, "a class");
    }

    /// <summary>
    /// The instances of an array of classes.
    /// </summary>
    public IReadOnlyList<DataForgeInstance> GetClasses(string name)
    {
        var (field, offset) = Field(name);
        return field.Property.Type == DataType.Class && field.Property.IsArray
            ? _database.ReadClassArray(field.Property.Struct, offset)
            : throw WrongType(field, "an array of classes");
    }

    /// <summary>
    /// The instance a strong or weak pointer field points to, or null when it points to none.
    /// </summary>
    public DataForgeInstance? GetPointer(string name)
    {
        var (field, offset) = Field(name);
        return field.Property.Type is DataType.StrongPointer or DataType.WeakPointer && !field.Property.IsArray
            ? _database.ReadPointer(offset)
            : throw WrongType(field, "a pointer");
    }

    /// <summary>
    /// The instances an array of strong or weak pointers points to, each null when it points to none.
    /// </summary>
    public IReadOnlyList<DataForgeInstance?> GetPointers(string name)
    {
        var (field, offset) = Field(name);
        return field.Property.Type is DataType.StrongPointer or DataType.WeakPointer && field.Property.IsArray
            ? _database.ReadPointerArray(field.Property.Type, offset)
            : throw WrongType(field, "an array of pointers");
    }

    private int At(string name, DataType type)
    {
        var (field, offset) = Field(name);
        return field.Property.Type == type && !field.Property.IsArray ? offset : throw WrongType(field, type.ToString());
    }

    private int AtArray(string name, DataType type)
    {
        var (field, offset) = Field(name);
        return field.Property.Type == type && field.Property.IsArray ? offset : throw WrongType(field, $"an array of {type}");
    }

    private (FieldLayout Field, int Offset) Field(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var field = _database.FindField(_struct, name)
            ?? throw new InvalidDataException($"The DataForge struct {StructName} has no field {name}");
        return (field, _offset + field.Offset);
    }

    private InvalidDataException WrongType(FieldLayout field, string wanted) =>
        new($"The DataForge field {StructName}.{field.Property.Name} is {(field.Property.IsArray ? "an array of " : string.Empty)}{field.Property.Type}, not {wanted}");
}
