using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Quartermaster.GameData.Archive;

/// <summary>
/// Reads an XML file as the game's archive stores it: either as text, or as CryXmlB, the engine's binary XML,
/// in which <c>defaultProfile.xml</c> ships (docs/bindings.md "The Archive").
/// </summary>
public static class CryXml
{
    private const int HeaderLength = 44;
    private const int NodeLength = 28;
    private const int AttributeLength = 8;

    private static ReadOnlySpan<byte> Magic => "CryXmlB\0"u8;

    /// <summary>
    /// The document in <paramref name="memory"/>, binary or text.
    /// </summary>
    /// <exception cref="InvalidDataException">The text is not XML, or the binary form is cut short, points outside
    /// itself or names an element or attribute with a name XML can't hold.</exception>
    public static XElement Read(ReadOnlyMemory<byte> memory)
    {
        var data = memory.Span;
        if (!data.StartsWith(Magic))
        {
            try
            {
                // Read in place where the memory is an array's, as a caller's buffer is.
                using var text = MemoryMarshal.TryGetArray(memory, out var segment)
                    ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
                    : new MemoryStream(memory.ToArray(), writable: false);
                return XElement.Load(text);
            }
            catch (XmlException e)
            {
                throw new InvalidDataException($"An XML file that can't be read, at line {e.LineNumber}", e);
            }
        }

        if (data.Length < HeaderLength)
        {
            throw new InvalidDataException("A CryXmlB file shorter than its header");
        }

        // The names of the file's elements and attributes, by their offsets, so that a name many nodes share is
        // decoded and checked once.
        var names = new Dictionary<int, XName>();
        var header = data[Magic.Length..];
        var nodeOffset = ReadInt(header[4..]);
        var nodeCount = ReadInt(header[8..]);
        var attributeOffset = ReadInt(header[12..]);

        // The child table, at header[20..], repeats what each node's parent says, so it is not read.
        var stringOffset = ReadInt(header[28..]);
        var stringLength = ReadInt(header[32..]);
        Check(data, nodeOffset, (long)nodeCount * NodeLength);
        Check(data, stringOffset, stringLength);
        var strings = data.Slice(stringOffset, stringLength);

        var elements = new XElement[nodeCount];
        XElement? root = null;
        for (var i = 0; i < nodeCount; i++)
        {
            var node = data.Slice(nodeOffset + (i * NodeLength), NodeLength);
            var element = new XElement(CachedName(names, strings, ReadInt(node), i));
            var content = ReadString(strings, ReadInt(node[4..]));
            if (content.Length > 0)
            {
                element.Value = content;
            }

            var attributeCount = BinaryPrimitives.ReadUInt16LittleEndian(node[8..]);
            var firstAttribute = ReadInt(node[16..]);
            Check(data, attributeOffset + ((long)firstAttribute * AttributeLength), (long)attributeCount * AttributeLength);
            for (var a = 0; a < attributeCount; a++)
            {
                var attribute = data.Slice(attributeOffset + ((firstAttribute + a) * AttributeLength), AttributeLength);
                element.SetAttributeValue(CachedName(names, strings, ReadInt(attribute), i), ReadString(strings, ReadInt(attribute[4..])));
            }

            elements[i] = element;
            var parent = BinaryPrimitives.ReadInt32LittleEndian(node[12..]);
            if (parent < 0)
            {
                root ??= element;
            }
            else if (parent < i)
            {
                elements[parent].Add(element);
            }
            else
            {
                throw new InvalidDataException($"CryXmlB node {i} names parent {parent}, which does not come before it");
            }
        }

        return root ?? throw new InvalidDataException("A CryXmlB file with no root node");
    }

    /// <summary>
    /// An element's or attribute's name from the string table, checked as XML's, so that an empty or invalid one is a
    /// format fault rather than XML's own exception. The name is not in the message, since it comes from the file.
    /// </summary>
    private static XName CachedName(Dictionary<int, XName> names, ReadOnlySpan<byte> strings, int offset, int node)
    {
        if (!names.TryGetValue(offset, out var name))
        {
            name = Name(ReadString(strings, offset), node);
            names[offset] = name;
        }

        return name;
    }

    private static XName Name(string name, int node)
    {
        try
        {
            return XName.Get(XmlConvert.VerifyName(name));
        }
        catch (Exception e) when (e is XmlException or ArgumentException)
        {
            throw new InvalidDataException($"CryXmlB node {node} has a name XML can't hold", e);
        }
    }

    private static int ReadInt(ReadOnlySpan<byte> data)
    {
        var value = BinaryPrimitives.ReadInt32LittleEndian(data);
        return value >= 0 ? value : throw new InvalidDataException($"A negative CryXmlB offset or count: {value}");
    }

    private static void Check(ReadOnlySpan<byte> data, long offset, long length)
    {
        if (offset < 0 || length < 0 || offset + length > data.Length)
        {
            throw new InvalidDataException($"A CryXmlB table at {offset}, {length} bytes long, outside the file's {data.Length}");
        }
    }

    private static string ReadString(ReadOnlySpan<byte> strings, int offset)
    {
        if (offset >= strings.Length)
        {
            throw new InvalidDataException($"A CryXmlB string at {offset}, outside its table of {strings.Length} bytes");
        }

        var text = strings[offset..];
        var end = text.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? text : text[..end]);
    }
}
