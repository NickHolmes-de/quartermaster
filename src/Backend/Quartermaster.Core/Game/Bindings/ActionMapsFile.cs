using System.Xml;

namespace Quartermaster.Game.Bindings;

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
