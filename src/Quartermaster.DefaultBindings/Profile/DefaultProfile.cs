using System.Xml.Linq;

namespace Quartermaster.DefaultBindings.Profile;

/// <summary>
/// Reads the actions out of the game's <c>defaultProfile.xml</c> (docs/bindings.md "The Default Profile").
/// </summary>
internal static class DefaultProfile
{
    /// <summary>
    /// The device prefix the game writes before a keyboard binding in <c>actionmaps.xml</c>, which the
    /// default profile leaves out, so that one parser reads both.
    /// </summary>
    public const string KeyboardPrefix = "kb1_";

    /// <summary>
    /// Every action of every action map in <paramref name="profile"/>, in the profile's order, with its
    /// names resolved through <paramref name="labels"/>.
    /// </summary>
    public static IReadOnlyList<ProfileAction> Read(XElement profile, Labels labels)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(labels);
        var actions = new List<ProfileAction>();
        foreach (var map in profile.Elements("actionmap"))
        {
            var mapName = (string?)map.Attribute("name") ?? "";
            var category = labels.Resolve((string?)map.Attribute("UILabel"));
            foreach (var action in map.Elements("action"))
            {
                var keyboard = action.Element("keyboard");
                var input = keyboard is null
                    ? (string?)action.Attribute("keyboard")
                    : (string?)keyboard.Attribute("input") ?? (string?)keyboard.Element("inputdata")?.Attribute("input");
                var activationMode = (string?)keyboard?.Attribute("activationMode") ?? (string?)action.Attribute("activationMode");
                actions.Add(new ProfileAction(
                    mapName,
                    (string?)action.Attribute("name") ?? "",
                    string.IsNullOrWhiteSpace(input) ? "" : KeyboardPrefix + input.Trim(),
                    activationMode?.Trim() ?? "",
                    category.Length > 0 ? category : mapName,
                    labels.Resolve((string?)action.Attribute("UILabel"))));
            }
        }

        return actions;
    }
}
