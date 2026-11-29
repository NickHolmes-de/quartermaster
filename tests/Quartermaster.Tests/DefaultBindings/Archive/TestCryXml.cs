using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;

namespace Quartermaster.Tests.DefaultBindings.Archive;

/// <summary>
/// Writes an XML element in CryXmlB, the engine's binary XML, laid out as the game's
/// <c>defaultProfile.xml</c> is: the header, the nodes in document order, the child table, the attributes,
/// then the strings.
/// </summary>
internal static class TestCryXml
{
    public static byte[] Write(XElement root)
    {
        var nodes = new List<XElement>();
        var strings = new MemoryStream();
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        Add(root);

        int Intern(string value)
        {
            if (!offsets.TryGetValue(value, out var offset))
            {
                offset = (int)strings.Length;
                offsets[value] = offset;
                strings.Write(Encoding.UTF8.GetBytes(value));
                strings.WriteByte(0);
            }

            return offset;
        }

        void Add(XElement element)
        {
            nodes.Add(element);
            foreach (var child in element.Elements())
            {
                Add(child);
            }
        }

        var index = nodes.Select((node, i) => (node, i)).ToDictionary(pair => pair.node, pair => pair.i);
        var nodeTable = new MemoryStream();
        var childTable = new MemoryStream();
        var attributeTable = new MemoryStream();
        var attributeCount = 0;
        var childCount = 0;
        foreach (var node in nodes)
        {
            var record = new byte[28];
            var attributes = node.Attributes().ToList();
            var children = node.Elements().ToList();
            BinaryPrimitives.WriteInt32LittleEndian(record, Intern(node.Name.LocalName));
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), Intern(node.HasElements ? "" : node.Value));
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(8), (ushort)attributes.Count);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(10), (ushort)children.Count);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(12), node.Parent is null ? -1 : index[node.Parent]);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(16), attributeCount);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(20), childCount);
            nodeTable.Write(record);

            foreach (var attribute in attributes)
            {
                var pair = new byte[8];
                BinaryPrimitives.WriteInt32LittleEndian(pair, Intern(attribute.Name.LocalName));
                BinaryPrimitives.WriteInt32LittleEndian(pair.AsSpan(4), Intern(attribute.Value));
                attributeTable.Write(pair);
                attributeCount++;
            }

            foreach (var child in children)
            {
                var entry = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(entry, index[child]);
                childTable.Write(entry);
                childCount++;
            }
        }

        const int header = 44;
        var nodeOffset = header;
        var childOffset = nodeOffset + (int)nodeTable.Length;
        var attributeOffset = childOffset + (int)childTable.Length;
        var stringOffset = attributeOffset + (int)attributeTable.Length;
        var length = stringOffset + (int)strings.Length;

        var file = new byte[length];
        "CryXmlB\0"u8.CopyTo(file);
        int[] fields = [length, nodeOffset, nodes.Count, attributeOffset, attributeCount, childOffset, childCount, stringOffset, (int)strings.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8 + (i * 4)), fields[i]);
        }

        nodeTable.ToArray().CopyTo(file, nodeOffset);
        childTable.ToArray().CopyTo(file, childOffset);
        attributeTable.ToArray().CopyTo(file, attributeOffset);
        strings.ToArray().CopyTo(file, stringOffset);
        return file;
    }
}
