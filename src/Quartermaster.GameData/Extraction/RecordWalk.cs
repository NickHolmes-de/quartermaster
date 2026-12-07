using Quartermaster.GameData.DataForge;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Reads the records of a struct one by one, and counts what an extraction leaves out (docs/universe-store.md "The
/// Rules for Every Table"): a record it can't read, since a patch removed a field it reads or changed its type, and a
/// reference to a record the database lacks. Each record is counted once: one it can't read is not counted again for
/// the references to no record it held, or for a part of it it couldn't read.
/// </summary>
internal sealed class RecordWalk(DataForgeDatabase records)
{
    /// <summary>The references to a record the database lacks, and the empty ones where a record is needed.</summary>
    public int Missing { get; private set; }

    /// <summary>
    /// The records left out since a field the extraction reads is gone or of another type, and those kept with a part
    /// it can't read left out (<see cref="CountUnreadable"/>).
    /// </summary>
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
            TryRead(() => read(record));
        }
    }

    /// <summary>
    /// Reads one part of a record with <paramref name="read"/>, such as a legacy contract's broker entry, which is left
    /// out alone and counted as a record <see cref="Each"/> can't read is. What it counted before it failed is not
    /// counted, so <paramref name="read"/> keeps what it finds to itself until it is done.
    /// </summary>
    public void TryRead(Action read)
    {
        var missing = Missing;
        var unreadable = Unreadable;
        try
        {
            read();
        }
        catch (InvalidDataException)
        {
            Missing = missing;
            Unreadable = unreadable + 1;
        }
    }

    /// <summary>Counts a record kept with what it can't read left out, as a legacy contract's requirement it can't read is.</summary>
    public void CountUnreadable() => Unreadable++;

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
