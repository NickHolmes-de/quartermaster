namespace Mags.Voice.Keys;

/// <summary>The cloud services whose keys the app keeps, and the shape of each one's key.</summary>
public static class ApiKeys
{
    /// <summary>Anthropic's Messages API (ADR 0012).</summary>
    public const string Anthropic = "anthropic";

    /// <summary>Every service, in the order the console lists them.</summary>
    public static IReadOnlyList<string> Services { get; } = [Anthropic];

    /// <summary>The name each credential's name starts with: the app's.</summary>
    public const string Name = "Mags";

    /// <summary>The name a build before the app was renamed kept its credentials under.</summary>
    public const string OldName = "Quartermaster";

    /// <summary>The credential's name in Windows' Credential Manager: <c>Mags/anthropic</c>.</summary>
    public static string Target(string service, string name = Name) => $"{name}/{service}";

    /// <summary>
    /// Whether <paramref name="key"/> has the service's shape: Anthropic's starts <c>sk-ant-</c>, with no space in
    /// it. Nothing is sent to check it, so that setting a key costs nothing.
    /// </summary>
    public static bool HasShape(string service, ReadOnlySpan<char> key) => service switch
    {
        Anthropic => key.StartsWith("sk-ant-", StringComparison.Ordinal)
            && key.Length >= 20
            && !key.ContainsAny(" \t\r\n"),
        _ => false,
    };
}
