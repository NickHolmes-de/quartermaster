namespace Quartermaster.GameData.DataForge;

/// <summary>
/// One record of the DataForge database: a named instance of a struct (docs/locations.md "The DataForge Database").
/// Its name and file name are kept as their offsets in the string tables and decoded on first read, since few
/// records are ever named.
/// </summary>
internal sealed class DataForgeRecord
{
    private readonly DataForgeDatabase _database;
    private readonly uint _nameOffset;
    private readonly uint _fileNameOffset;

    internal DataForgeRecord(DataForgeDatabase database, uint nameOffset, uint fileNameOffset, Guid id, DataForgeInstance instance)
    {
        _database = database;
        _nameOffset = nameOffset;
        _fileNameOffset = fileNameOffset;
        Id = id;
        Instance = instance;
    }

    /// <summary>
    /// Its name, such as <c>StarMapObject.RR_MIC_LEO</c>.
    /// </summary>
    public string Name => field ??= _database.SecondTableString(_nameOffset);

    /// <summary>
    /// The path of the file the game built it from.
    /// </summary>
    public string FileName => _database.FirstTableString(_fileNameOffset);

    /// <summary>
    /// Its GUID, read in DataForge's order, so that it matches the object containers' <c>starMapRecord</c>.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// The name of its struct.
    /// </summary>
    public string StructName => Instance.StructName;

    /// <summary>
    /// Its fields.
    /// </summary>
    public DataForgeInstance Instance { get; }
}
