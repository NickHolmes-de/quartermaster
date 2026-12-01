namespace Quartermaster.GameData.DataForge;

/// <summary>
/// One record of the DataForge database: a named instance of a struct (docs/locations.md "The DataForge Database").
/// </summary>
internal sealed class DataForgeRecord
{
    internal DataForgeRecord(string name, string fileName, Guid id, DataForgeInstance instance)
    {
        Name = name;
        FileName = fileName;
        Id = id;
        Instance = instance;
    }

    /// <summary>
    /// Its name, such as <c>StarMapObject.RR_MIC_LEO</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The path of the file the game built it from.
    /// </summary>
    public string FileName { get; }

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
