using System.Xml;
using System.Xml.Linq;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;

namespace Mags.Install;

/// <summary>
/// Where Velopack finds the installed app (docs/app-install.md "The Install"), in place of its own Windows locator,
/// which always writes a log file of its own under the local application data: this one logs nowhere, so that
/// Velopack's library logs nothing in the app's process (INSTALL-12). It knows only ADR 0045's layout: the executable
/// in <c>current\</c>, with Velopack's manifest <c>sq.version</c> beside it and <c>Update.exe</c> in the install's
/// root. Anywhere else, as in a copy run from <c>artifacts/publish/</c>, it finds no install, and Velopack does
/// nothing.
/// </summary>
internal sealed class InstalledLocator : VelopackLocator, IVelopackLocator
{
    /// <summary>The manifest Velopack writes into <c>current\</c>.</summary>
    public const string ManifestName = "sq.version";

    /// <summary>Velopack's updater, in the install's root.</summary>
    public const string UpdateExeName = "Update.exe";

    public InstalledLocator(string executablePath, IProcessImpl process)
    {
        Process = process;
        var folder = Path.GetDirectoryName(Path.GetFullPath(executablePath));
        if (folder is null
            || !string.Equals(Path.GetFileName(folder), InstallFolders.CurrentName, StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(folder) is not { } root
            || !File.Exists(Path.Combine(root, UpdateExeName))
            || ReadManifest(Path.Combine(folder, ManifestName)) is not var (id, version, channel))
        {
            return;
        }

        AppId = id;
        CurrentlyInstalledVersion = version;
        Channel = channel;
        RootAppDir = root;
        AppContentDir = folder;
        UpdateExePath = Path.Combine(root, UpdateExeName);
        PackagesDir = Path.Combine(root, "packages");
    }

    public override string? AppId { get; }

    public override string? RootAppDir { get; }

    public override string? PackagesDir { get; }

    public override string? UpdateExePath { get; }

    public override string? AppContentDir { get; }

    public override string? Channel { get; }

    public override IProcessImpl Process { get; }

    public override SemanticVersion? CurrentlyInstalledVersion { get; }

    /// <summary>Nowhere, whatever Velopack's start asks to add (INSTALL-12).</summary>
    public override IVelopackLogger Log => NullVelopackLogger.Instance;

    /// <summary>
    /// Takes no logger, so that <see cref="Log"/> stays nowhere. The base's is not virtual, so the interface, through which
    /// Velopack adds one, is implemented again.
    /// </summary>
    void IVelopackLocator.AddLogger(IVelopackLogger logger)
    {
    }

    /// <summary>
    /// No staged ID: none is kept, so that nothing links one check of the feed to the next (INSTALL-13). The base's is not
    /// virtual, so the interface, through which Velopack asks, is implemented again.
    /// </summary>
    Guid? IVelopackLocator.GetOrCreateStagedUserId() => null;

    /// <summary>The manifest's ID, version and channel, or null when it is missing or can't be read.</summary>
    private static (string Id, SemanticVersion Version, string? Channel)? ReadManifest(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var metadata = XDocument.Load(path).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata");
            var id = Value(metadata, "id");
            return id is not null && SemanticVersion.TryParse(Value(metadata, "version"), out var version) && version is not null
                ? (id, version, Value(metadata, "channel"))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private static string? Value(XElement? metadata, string name) =>
        metadata?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } value ? value : null;
}
