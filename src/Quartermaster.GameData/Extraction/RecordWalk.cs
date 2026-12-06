using Quartermaster.GameData.DataForge;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Reads the records of a struct one by one, and counts what an extraction leaves out (docs/universe-store.md "The
/// Rules for Every Table"): a record it can't read, since a patch removed a field it reads or changed its type, and a
/// reference to a record the database lacks. Each record is counted once: one it can't read is not counted again for
/// the references to no record it held.
/// </summary>
internal sealed class RecordWalk(DataForgeDatabase records)
{
    /// <summary>The references to a record the database lacks, and the empty ones where a record is needed.</summary>
    public int Missing { get; private set; }

    /// <summary>The records left out since a field the extraction reads is gone or of another type.</summary>
    public int Unreadable { get; private set; }

    /// <summary>
    /// Reads each record of <paramref name="structName"/> with <paramref name="read"/>. One it can't read is counted, and
    /// the references to no record it counted before it failed are not. So <paramref name="read"/> keeps what it finds
    /// to itself until it has read the whole record.
    /// </summary>
    public void Each(string structName, Action<DataForgeRecord> read)
    {
        foreach (var record in records.RecordsOf(structName))
        {
            var missing = Missing;
            try
            {
                read(record);
            }
            catch (InvalidDataException)
            {
                Missing = missing;
                Unreadable++;
            }
        }
    }

    /// <summary>
    /// The record a reference names; null for none, and for one the database lacks, which is counted, as none is where
    /// the reference is <paramref name="required"/>.
    /// </summary>
    public DataForgeRecord? Referenced(DataForgeInstance instance, string field, bool required = false)
    {
        var id = instance.GetReferenceId(field);
        var record = id == Guid.Empty ? null : records.Find(id);
        if (record is null && (required || id != Guid.Empty))
        {
            Missing++;
        }

        return record;
    }

    /// <summary>The records an array of references names, each one the database lacks left out and counted.</summary>
    public List<DataForgeRecord> AllReferenced(DataForgeInstance instance, string field)
    {
        var found = new List<DataForgeRecord>();
        foreach (var record in instance.GetReferences(field))
        {
            if (record is null)
            {
                Missing++;
            }
            else
            {
                found.Add(record);
            }
        }

        return found;
    }
}
