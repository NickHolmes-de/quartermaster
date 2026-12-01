using System.Text;
using System.Xml.Linq;
using Quartermaster.GameData.Archive;
using Quartermaster.Tests.DefaultBindings;

namespace Quartermaster.Tests.GameData.Archive;

public class CryXmlTests
{
    [Fact]
    public void Read_TheBinaryForm_GivesTheSameElements()
    {
        var profile = Samples.Profile;

        var read = CryXml.Read(TestCryXml.Write(profile));

        Assert.True(XNode.DeepEquals(WithoutComments(profile), read), read.ToString());
    }

    [Fact]
    public void Read_TheTextForm_GivesTheElements()
    {
        var read = CryXml.Read(Encoding.UTF8.GetBytes("<profile><actionmap name=\"prone\" /></profile>"));

        Assert.Equal("prone", (string?)read.Element("actionmap")?.Attribute("name"));
    }

    [Fact]
    public void Read_ABinaryFormCutShort_Throws()
    {
        var data = TestCryXml.Write(Samples.Profile);

        Assert.Throws<InvalidDataException>(() => CryXml.Read(data.AsMemory(0, 200)));
    }

    [Fact]
    public void Read_ATextFormThatIsNotXml_ThrowsInvalidData()
    {
        var error = Assert.Throws<InvalidDataException>(() => CryXml.Read(Encoding.UTF8.GetBytes("<profile><actionmap name=\"prone\" ></profile>")));

        Assert.IsType<System.Xml.XmlException>(error.InnerException);
    }

    [Theory]
    [InlineData("quokka", "")]
    [InlineData("quokka", "9okka")]
    [InlineData("zebrafish", "")]
    [InlineData("zebrafish", "zebra fi")]
    public void Read_ABinaryFormWithANameXmlCantHold_ThrowsInvalidData(string name, string replacement)
    {
        // An element and an attribute whose names are unique in the string table, so that each can be broken alone.
        var data = TestCryXml.Write(new XElement("quokka", new XAttribute("zebrafish", "value")));
        Replace(data, name, replacement);

        var error = Assert.Throws<InvalidDataException>(() => CryXml.Read(data));

        Assert.DoesNotContain(replacement.Length > 0 ? replacement : "\0", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Overwrites the string table's <paramref name="name"/> in place, padding with nulls, so that no offset moves.</summary>
    private static void Replace(byte[] data, string name, string replacement)
    {
        var from = Encoding.UTF8.GetBytes(name + "\0");
        var at = data.AsSpan().IndexOf(from);
        Assert.True(at >= 0);
        var to = new byte[from.Length];
        Encoding.UTF8.GetBytes(replacement).CopyTo(to, 0);
        to.CopyTo(data, at);
    }

    private static XElement WithoutComments(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantNodes().OfType<XComment>().ToList().ForEach(comment => comment.Remove());
        return copy;
    }
}
