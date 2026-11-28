namespace Quartermaster.Game.Telemetry.Setup;

/// <summary>
/// Reads the settings of a channel's <c>user.cfg</c>, one <c>name = value</c> per line (docs/telemetry.md
/// "Switching It On"). A line that starts with <c>;</c>, <c>#</c> or <c>--</c> is a comment. A name is matched
/// whatever its case, and a value ends at a space, a tab or a <c>;</c>.
/// </summary>
internal static class UserConfig
{
    /// <summary>The channel's <c>user.cfg</c>.</summary>
    public static string PathOf(GameInstall install) => Path.Combine(install.Folder, "user.cfg");

    /// <summary>The values the lines give <paramref name="setting"/>, in the file's order; the game takes the last.</summary>
    public static IEnumerable<string> Values(IEnumerable<string> lines, string setting)
    {
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith(';') || line.StartsWith('#') || line.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0 || !line[..equals].Trim().Equals(setting, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line[(equals + 1)..].Trim();
            var end = value.IndexOfAny([' ', '\t', ';']);
            yield return end >= 0 ? value[..end] : value;
        }
    }
}
