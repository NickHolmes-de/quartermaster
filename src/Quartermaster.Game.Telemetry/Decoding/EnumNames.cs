namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The names of an enum's values without the prefix they share, as the game's definitions write them
/// (<c>VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED</c> for <c>DEPLOYED</c>), so that a value is named by its whole
/// name after the prefix (docs/telemetry-signals.md "Signals").
/// </summary>
internal static class EnumNames
{
    /// <summary>
    /// The length of the prefix the values' names share, up to and including its last underscore; 0 for fewer than
    /// two values, which show no prefix.
    /// </summary>
    public static int CommonPrefixLength(IReadOnlyList<(string Name, int Number)> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < 2)
        {
            return 0;
        }

        var first = values[0].Name.AsSpan();
        var length = first.Length;
        foreach (var (name, _) in values)
        {
            length = first[..length].CommonPrefixLength(name);
        }

        var cut = first[..Math.Max(length, 0)].LastIndexOf('_');
        return cut < 0 || length == 0 ? 0 : cut + 1;
    }
}
