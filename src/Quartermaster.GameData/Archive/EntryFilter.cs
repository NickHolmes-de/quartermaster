namespace Quartermaster.GameData.Archive;

/// <summary>Whether an entry of the archive's directory is wanted, by its name as decoded onto the stack.</summary>
public delegate bool EntryFilter(ReadOnlySpan<char> name);
