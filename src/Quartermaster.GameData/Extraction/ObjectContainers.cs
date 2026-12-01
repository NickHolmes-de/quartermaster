using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Quartermaster.GameData.Archive;
using Quartermaster.Places;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Walks a system's object containers (<c>.socpak</c>, ZIP archives inside the archive), one level of external
/// containers deep, and gives each starmap record a <c>Child</c> names its position and entity names
/// (docs/locations.md "What Is Read"). A <c>Child</c>'s position is its parent's plus its own <c>pos</c> turned by
/// the parent's rotation (<c>rot</c> is w, x, y, z).
/// </summary>
internal sealed class ObjectContainers(P4kArchive archive, IReadOnlyDictionary<string, P4kEntry> containers)
{
    /// <summary>
    /// How many levels of external containers below a system's are opened.
    /// </summary>
    public const int Depth = 1;

    /// <summary>
    /// The most of a container's main file that is read, so that a malformed entry's size can't make the copy
    /// unbounded; a file over it ends the extraction as a format fault.
    /// </summary>
    public const int LargestMainFile = 512 * 1024 * 1024;
    private readonly Dictionary<Guid, Position> _positions = [];
    private readonly Dictionary<Guid, List<string>> _entities = [];

    /// <summary>
    /// The number of containers opened.
    /// </summary>
    public int Opened { get; private set; }

    /// <summary>
    /// The first position found for each record.
    /// </summary>
    public IReadOnlyDictionary<Guid, Position> Positions => _positions;

    /// <summary>
    /// The entity names that stand for each record, in the order found.
    /// </summary>
    public IReadOnlyDictionary<Guid, List<string>> Entities => _entities;

    /// <summary>
    /// The archive's name for a container's path as a <c>Child</c> or the folder pattern gives it, in lower case,
    /// with backslashes and the <c>Data\</c> prefix: <c>data\objectcontainers\pu\system\pyro\pyrosystem.socpak</c>.
    /// </summary>
    public static string Key(string path)
    {
        var name = path.Replace('/', '\\').TrimStart('\\');
        if (!name.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase))
        {
            name = @"Data\" + name;
        }

        return name.ToLowerInvariant();
    }

    /// <summary>
    /// Walks the container at <paramref name="key"/>, a system's, from the system's origin.
    /// </summary>
    public void WalkSystem(string key) => Walk(key, new Position(0, 0, 0), Rotation.Identity, 0);

    private static Position ParsePosition(string? text)
    {
        var parts = Numbers(text, 3);
        return parts is null ? new Position(0, 0, 0) : new Position(parts[0], parts[1], parts[2]);
    }

    private static Rotation ParseRotation(string? text)
    {
        var parts = Numbers(text, 4);
        return parts is null ? Rotation.Identity : new Rotation(parts[0], parts[1], parts[2], parts[3]);
    }

    private static double[]? Numbers(string? text, int count)
    {
        if (text is null)
        {
            return null;
        }

        var parts = text.Split(',');
        if (parts.Length != count)
        {
            throw new InvalidDataException($"An object container's vector of {parts.Length} numbers, not {count}");
        }

        return [.. parts.Select(part => double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new InvalidDataException("An object container's vector that is not numbers"))];
    }

    private void Walk(string key, Position origin, Rotation rotation, int depth)
    {
        if (!containers.TryGetValue(key, out var entry))
        {
            return;
        }

        Opened++;
        using var zip = new ZipArchive(new MemoryStream(archive.Read(entry)), ZipArchiveMode.Read);
        var stem = Path.GetFileNameWithoutExtension(entry.Name.Replace('\\', '/').Split('/')[^1]);
        var main = zip.Entries.FirstOrDefault(e => e.FullName.Equals(stem + ".xml", StringComparison.OrdinalIgnoreCase));
        if (main is null)
        {
            return;
        }

        if (CryXml.Read(ReadBounded(main)).Element("ChildObjectContainers") is { } children)
        {
            WalkChildren(children, origin, rotation, depth);
        }
    }

    /// <summary>
    /// The bytes of a container's main file, read up to <see cref="LargestMainFile"/> whatever its entry says, so that a
    /// malformed container is a format fault, not an unbounded copy.
    /// </summary>
    internal static byte[] ReadBounded(ZipArchiveEntry entry)
    {
        if (entry.Length > LargestMainFile)
        {
            throw new InvalidDataException($"An object container's main file of {entry.Length} bytes, over the {LargestMainFile} read");
        }

        using var stream = entry.Open();
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            if (copy.Length + read > LargestMainFile)
            {
                throw new InvalidDataException($"An object container's main file longer than the {LargestMainFile} bytes read");
            }

            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }


    private void WalkChildren(XElement children, Position origin, Rotation rotation, int depth)
    {
        foreach (var child in children.Elements("Child"))
        {
            var offset = rotation.Turn(ParsePosition((string?)child.Attribute("pos")));
            var position = new Position(origin.X + offset.X, origin.Y + offset.Y, origin.Z + offset.Z);
            var turned = rotation * ParseRotation((string?)child.Attribute("rot"));

            if (Guid.TryParse((string?)child.Attribute("starMapRecord"), out var record) && record != Guid.Empty)
            {
                _positions.TryAdd(record, position);
                if ((string?)child.Attribute("entityName") is { Length: > 0 } entity)
                {
                    if (!_entities.TryGetValue(record, out var names))
                    {
                        _entities[record] = names = [];
                    }

                    if (!names.Contains(entity, StringComparer.OrdinalIgnoreCase))
                    {
                        names.Add(entity);
                    }
                }
            }

            if (child.Element("ChildObjectContainers") is { } nested)
            {
                WalkChildren(nested, position, turned, depth);
            }

            if ((string?)child.Attribute("external") == "1" && depth < Depth && (string?)child.Attribute("name") is { Length: > 0 } name)
            {
                Walk(Key(name), position, turned, depth + 1);
            }
        }
    }

    /// <summary>
    /// A rotation as a unit quaternion, in doubles, so that a position millions of kilometres out keeps its metres.
    /// </summary>
    private readonly record struct Rotation(double W, double X, double Y, double Z)
    {
        public static Rotation Identity => new(1, 0, 0, 0);

        public static Rotation operator *(Rotation a, Rotation b) => new(
            (a.W * b.W) - (a.X * b.X) - (a.Y * b.Y) - (a.Z * b.Z),
            (a.W * b.X) + (a.X * b.W) + (a.Y * b.Z) - (a.Z * b.Y),
            (a.W * b.Y) - (a.X * b.Z) + (a.Y * b.W) + (a.Z * b.X),
            (a.W * b.Z) + (a.X * b.Y) - (a.Y * b.X) + (a.Z * b.W));

        /// <summary>
        /// <paramref name="v"/> turned by the rotation: v + 2w(u × v) + 2(u × (u × v)), for u its vector part.
        /// </summary>
        public Position Turn(Position v)
        {
            var tx = 2 * ((Y * v.Z) - (Z * v.Y));
            var ty = 2 * ((Z * v.X) - (X * v.Z));
            var tz = 2 * ((X * v.Y) - (Y * v.X));
            return new Position(
                v.X + (W * tx) + ((Y * tz) - (Z * ty)),
                v.Y + (W * ty) + ((Z * tx) - (X * tz)),
                v.Z + (W * tz) + ((X * ty) - (Y * tx)));
        }
    }
}
