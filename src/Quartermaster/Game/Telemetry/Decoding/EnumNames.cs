namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The names of an enum's values without the prefix they share, as the game's definitions write them
/// (<c>VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED</c> for <c>DEPLOYED</c>), so that a value is named by its whole
/// name after the prefix (docs/telemetry.md "Signals").
/// </summary>
internal static class EnumNames
{
    /// <summary>
    /// The prefix the names share, up to and including its last underscore; empty for fewer than two names, which
    /// show no prefix.
    /// </summary>
    public static string CommonPrefix(IReadOnlyList<string> names)
    {
        if (names.Count < 2)
        {
            return "";
        }

        var first = names[0];
        var length = first.Length;
        foreach (var name in names)
        {
            var same = 0;
            while (same < length && same < name.Length && name[same] == first[same])
            {
                same++;
            }

            length = same;
        }

        var cut = first.LastIndexOf('_', Math.Max(length - 1, 0));
        return cut < 0 || length == 0 ? "" : first[..(cut + 1)];
    }
}
