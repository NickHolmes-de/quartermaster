using System.Xml.Linq;
using Quartermaster.DefaultBindings.Profile;

namespace Quartermaster.Tests.DefaultBindings;

/// <summary>
/// The sample default profile and English text in <c>Samples/</c>.
/// </summary>
internal static class Samples
{
    public static string ProfilePath => Path.Combine(AppContext.BaseDirectory, "DefaultBindings", "Samples", "defaultProfile.xml");

    public static string LabelsPath => Path.Combine(AppContext.BaseDirectory, "DefaultBindings", "Samples", "global.ini");

    public static XElement Profile => XElement.Load(ProfilePath);

    public static Labels Labels => Labels.Parse(File.ReadAllBytes(LabelsPath));
}
