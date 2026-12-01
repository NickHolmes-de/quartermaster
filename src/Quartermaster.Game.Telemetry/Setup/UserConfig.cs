namespace Quartermaster.Game.Telemetry.Setup;

/// <summary>
/// Reads the settings of a channel's <c>user.cfg</c>, one <c>name = value</c> per line (docs/telemetry.md
/// "Switching It On"). A line that starts with <c>;</c>, <c>#</c> or <c>--</c> is a comment. A name is matched
/// whatever its case, and a value ends at a space, a tab or a <c>;</c>. Lines are read as spans, so that only a value
/// a caller keeps is made a string.
/// </summary>
internal static class UserConfig
{
    /// <summary>The channel's <c>user.cfg</c>.</summary>
    public static string PathOf(GameInstall install) => Path.Combine(install.Folder, "user.cfg");

    /// <summary>
    /// Where the last value the file's <paramref name="text"/> gives <paramref name="setting"/> is in it, its lines split
    /// at <c>\n</c>, since the game takes a setting's last line; false when no line sets it.
    /// </summary>
    public static bool TryLast(ReadOnlySpan<char> text, string setting, out Range value)
    {
        value = default;
        var found = false;
        foreach (var line in text.Split('\n'))
        {
            if (TryValue(text[line], setting, out var within))
            {
                var start = line.Start.GetOffset(text.Length);
                value = (start + within.Start.GetOffset(0))..(start + within.End.GetOffset(0));
                found = true;
            }
        }

        return found;
    }

    /// <summary>Where the value <paramref name="line"/> gives <paramref name="setting"/> is in it; false when it sets another or is a comment.</summary>
    public static bool TryValue(ReadOnlySpan<char> line, string setting, out Range value)
    {
        value = default;
        var leading = line.Length - line.TrimStart().Length;
        var trimmed = line.Trim();
        if (trimmed.StartsWith(';') || trimmed.StartsWith('#') || trimmed.StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        var equals = trimmed.IndexOf('=');
        if (equals < 0 || !trimmed[..equals].Trim().Equals(setting, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var after = trimmed[(equals + 1)..];
        var start = leading + equals + 1 + (after.Length - after.TrimStart().Length);
        var text = after.Trim();
        var end = text.IndexOfAny(' ', '\t', ';');
        value = start..(start + (end >= 0 ? end : text.Length));
        return true;
    }
}
