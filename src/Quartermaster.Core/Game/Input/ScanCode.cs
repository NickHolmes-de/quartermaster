namespace Quartermaster.Game.Input;

/// <summary>
/// A key's scan code, as <c>SendInput</c> takes it with the scan-code flag.
/// </summary>
/// <param name="Name">The game's name for the key: <c>n</c>, <c>lalt</c>, <c>np_5</c>.</param>
/// <param name="Code">The scan code of set 1, without the <c>E0</c> prefix.</param>
/// <param name="IsExtended">Whether the key sends the <c>E0</c> prefix, given to <c>SendInput</c> as the extended-key flag.</param>
public readonly record struct ScanCode(string Name, ushort Code, bool IsExtended);
