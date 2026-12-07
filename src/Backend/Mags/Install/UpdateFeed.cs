namespace Mags.Install;

/// <summary>No feed is set, so the app never looks for an update (INSTALL-6).</summary>
internal sealed record NoFeed;

/// <summary>A feed in a folder, named by its full path.</summary>
internal sealed record FolderFeed(string Folder);

/// <summary>A feed at an HTTPS address, with no user name or password in it.</summary>
internal sealed record WebFeed(Uri Address);

/// <summary>
/// A feed the app refuses, with no request made (INSTALL-7): an address that is not HTTPS or that carries a user name
/// or password, or a folder that is not a full path. <paramref name="Note"/> is the tray's line that says so.
/// </summary>
internal sealed record RefusedFeed(string Note);

/// <summary>
/// The update feed the setting <c>updateFeed</c> names (ADR 0045, docs/app-install.md "Updates"): a folder or an HTTPS
/// address, or none, which is the default.
/// </summary>
internal union UpdateFeed(NoFeed, FolderFeed, WebFeed, RefusedFeed)
{
    /// <summary>The tray's line for an address that is not HTTPS.</summary>
    public const string NotHttpsNote = "Update feed: not HTTPS";

    /// <summary>The tray's line for an address with a user name or password in it.</summary>
    public const string PasswordNote = "Update feed: holds a password";

    /// <summary>The tray's line for a folder that is not a full path.</summary>
    public const string NotFullPathNote = "Update feed: not a full path";

    /// <summary>
    /// The feed <paramref name="setting"/> names. Anything with <c>://</c> is an address, and only HTTPS is taken, so that
    /// <c>http://</c>, <c>file://</c> and the rest are refused before any request; anything else is a folder.
    /// </summary>
    public static UpdateFeed Parse(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return new NoFeed();
        }

        var text = setting.Trim();
        if (text.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
            {
                return new RefusedFeed(NotHttpsNote);
            }

            return address.UserInfo.Length == 0 ? new WebFeed(address) : new RefusedFeed(PasswordNote);
        }

        return Path.IsPathFullyQualified(text) ? new FolderFeed(text) : new RefusedFeed(NotFullPathNote);
    }
}
