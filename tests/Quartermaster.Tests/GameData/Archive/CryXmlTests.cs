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

        Assert.Throws<InvalidDataException>(() => CryXml.Read(data[..200]));
    }

    private static XElement WithoutComments(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantNodes().OfType<XComment>().ToList().ForEach(comment => comment.Remove());
        return copy;
    }
}
