using System.Xml;

namespace Quartermaster.Game.Bindings;

/// <summary>
/// An action, known by its action map and name together, since a name may be in more than one map.
/// </summary>
public readonly record struct ActionId(string ActionMap, string Name);

/// <summary>
/// The player's keyboard binding of one action in <c>actionmaps.xml</c>.
/// </summary>
/// <param name="Input">The binding's text as the file writes it: <c>kb1_lalt+n</c>, or <c>kb1_ </c> for a binding the player cleared.</param>
/// <param name="ActivationMode">The activation mode the player chose for it; empty when the file names none.</param>
public sealed record PlayerRebind(string Input, string ActivationMode);

/// <summary>
/// The player's own bindings, <c>actionmaps.xml</c> in the channel's profile folder (docs/bindings.md "The
/// Player's Bindings").
/// </summary>
internal static class ActionMapsFile
{
    /// <summary>The file, under the channel's folder.</summary>
    public static readonly string RelativePath = Path.Combine("user", "client", "0", "Profiles", "default", "actionmaps.xml");

    /// <summary>The file for one channel.</summary>
    public static string PathIn(GameInstall install) => Path.Combine(install.Folder, RelativePath);

    /// <summary>
    /// Each action's keyboard binding: the first <c>rebind</c> of the action whose input is the keyboard's.
    /// An action the player bound only on another device, or not at all, is not in it.
    /// </summary>
    /// <exception cref="XmlException">The file is not XML, such as one the game is writing.</exception>
    public static Dictionary<ActionId, PlayerRebind> Read(Stream stream)
    {
        var rebinds = new Dictionary<ActionId, PlayerRebind>();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true });
        string? map = null;
        string? action = null;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.Name)
            {
                case "actionmap":
                    map = reader.GetAttribute("name");
                    action = null;
                    break;
                case "action":
                    action = reader.GetAttribute("name");
                    break;
                case "rebind" when map is not null && action is not null:
                    var input = reader.GetAttribute("input") ?? "";
                    if (KeyBinding.IsKeyboard(input))
                    {
                        rebinds.TryAdd(new ActionId(map, action), new PlayerRebind(input, reader.GetAttribute("activationMode") ?? ""));
                    }

                    break;
                default:
                    break;
            }
        }

        return rebinds;
    }
}
