using System.Text;

namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// Decodes protobuf's own descriptors, <c>FileDescriptorProto</c> and <c>FileDescriptorSet</c> from
/// <c>google/protobuf/descriptor.proto</c>, with <see cref="ProtoReader"/>, into a <see cref="ProtoFile"/>
/// (ADR 0004). Only what the app uses is kept: names, packages, imports, message fields, enum values
/// and service methods. Malformed input throws <see cref="InvalidDataException"/>.
/// </summary>
internal static class DescriptorDecoder
{
    // FileDescriptorProto's fields.
    private const int FileName = 1;
    private const int FilePackage = 2;
    private const int FileDependency = 3;
    private const int FileMessageType = 4;
    private const int FileEnumType = 5;
    private const int FileService = 6;
    private const int FileExtension = 7;
    private const int FileOptions = 8;
    private const int FileSourceCodeInfo = 9;
    private const int FilePublicDependency = 10;
    private const int FileWeakDependency = 11;
    private const int FileSyntax = 12;
    private const int FileEdition = 14;

    // DescriptorProto's fields.
    private const int MessageName = 1;
    private const int MessageField = 2;
    private const int MessageNestedType = 3;
    private const int MessageEnumType = 4;

    // FieldDescriptorProto's fields.
    private const int FieldName = 1;
    private const int FieldNumber = 3;
    private const int FieldLabel = 4;
    private const int FieldType = 5;
    private const int FieldTypeName = 6;
    private const int LabelRepeated = 3;

    // EnumDescriptorProto's and EnumValueDescriptorProto's fields.
    private const int EnumName = 1;
    private const int EnumValue = 2;
    private const int EnumValueName = 1;
    private const int EnumValueNumber = 2;

    // ServiceDescriptorProto's and MethodDescriptorProto's fields.
    private const int ServiceName = 1;
    private const int ServiceMethod = 2;
    private const int MethodName = 1;
    private const int MethodInputType = 2;
    private const int MethodOutputType = 3;
    private const int MethodClientStreaming = 5;
    private const int MethodServerStreaming = 6;

    /// <summary>FileDescriptorSet's one field, the files.</summary>
    public const int SetFile = 1;

    /// <summary>Decodes one <c>FileDescriptorProto</c>. A file with no name throws.</summary>
    public static ProtoFile DecodeFile(ReadOnlySpan<byte> data)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        var package = "";
        var dependencies = new List<string>();

        // Where each nested part is in the data, decoded once the file's package is known, with no copy of its bytes.
        var messageData = new List<Range>();
        var enumData = new List<Range>();
        var serviceData = new List<Range>();
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (FileName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (FilePackage, WireType.LengthDelimited):
                    package = reader.ReadString();
                    break;
                case (FileDependency, WireType.LengthDelimited):
                    dependencies.Add(reader.ReadString());
                    break;
                case (FileMessageType, WireType.LengthDelimited):
                    messageData.Add(RangeOf(ref reader));
                    break;
                case (FileEnumType, WireType.LengthDelimited):
                    enumData.Add(RangeOf(ref reader));
                    break;
                case (FileService, WireType.LengthDelimited):
                    serviceData.Add(RangeOf(ref reader));
                    break;
                case (FileSyntax, WireType.LengthDelimited):
                    var syntax = reader.ReadBytes();
                    if (!syntax.SequenceEqual("proto2"u8) && !syntax.SequenceEqual("proto3"u8) && !syntax.SequenceEqual("editions"u8))
                    {
                        throw new InvalidDataException($"A file names the syntax \"{Encoding.UTF8.GetString(syntax)}\".");
                    }

                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        if (string.IsNullOrEmpty(name))
        {
            throw new InvalidDataException("A file descriptor has no name.");
        }

        var scope = package.Length == 0 ? "" : package + ".";
        var messages = new List<ProtoMessage>();
        var enums = new List<ProtoEnumType>();
        foreach (var range in messageData)
        {
            DecodeMessage(data[range], scope, messages, enums);
        }

        foreach (var range in enumData)
        {
            enums.Add(DecodeEnum(data[range], scope));
        }

        var services = new List<ProtoService>(serviceData.Count);
        foreach (var range in serviceData)
        {
            services.Add(DecodeService(data[range], scope));
        }

        return new ProtoFile(name, package, dependencies, messages, enums, services);
    }

    /// <summary>Decodes a <c>FileDescriptorSet</c>, the form <c>protoc</c> and <c>grpcurl -protoset</c> use.</summary>
    public static IReadOnlyList<ProtoFile> DecodeSet(ReadOnlySpan<byte> data)
    {
        var files = new List<ProtoFile>();
        foreach (var range in FileRanges(data))
        {
            files.Add(DecodeFile(data[range]));
        }

        return files;
    }

    /// <summary>The <c>FileDescriptorProto</c>s of a <c>FileDescriptorSet</c>, each still encoded, as arrays a cache keeps.</summary>
    public static IReadOnlyList<byte[]> SplitSet(ReadOnlySpan<byte> data)
    {
        var files = new List<byte[]>();
        foreach (var range in FileRanges(data))
        {
            files.Add(data[range].ToArray());
        }

        return files;
    }

    /// <summary>Where each <c>FileDescriptorProto</c> of a <c>FileDescriptorSet</c> is in its data.</summary>
    private static List<Range> FileRanges(ReadOnlySpan<byte> data)
    {
        var files = new List<Range>();
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            if (number == SetFile && wireType == WireType.LengthDelimited)
            {
                files.Add(RangeOf(ref reader));
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return files;
    }

    /// <summary>Reads a length-delimited value and gives where it is in the reader's data.</summary>
    private static Range RangeOf(ref ProtoReader reader)
    {
        var bytes = reader.ReadBytes();
        return (reader.Position - bytes.Length)..reader.Position;
    }

    /// <summary>A type's name as a descriptor writes it, with its leading <c>.</c> left out before it is decoded.</summary>
    private static string TypeName(ref ProtoReader reader)
    {
        var bytes = reader.ReadBytes();
        return Encoding.UTF8.GetString(bytes.StartsWith((byte)'.') ? bytes[1..] : bytes);
    }

    /// <summary>A <c>FileDescriptorSet</c> of encoded <c>FileDescriptorProto</c>s.</summary>
    public static byte[] EncodeSet(IEnumerable<byte[]> files)
    {
        var writer = new ProtoWriter();
        foreach (var file in files)
        {
            writer.Bytes(SetFile, file);
        }

        return writer.ToArray();
    }

    /// <summary>
    /// The field boundaries of what may be a <c>FileDescriptorProto</c> at the start of the data, which
    /// carries no length of its own: the offset after each field, for as long as the fields are fields
    /// a file has, with the wire type it gives them, in ascending order as <c>protoc</c> writes them. It
    /// ends at the first byte that breaks this, or at the end of the data. Empty when the data does not
    /// start with a file's name.
    /// </summary>
    public static IReadOnlyList<int> FileFieldEnds(ReadOnlySpan<byte> data)
    {
        var ends = new List<int>();
        var reader = new ProtoReader(data);
        var previous = 0;
        try
        {
            while (reader.TryReadTag(out var number, out var wireType))
            {
                if (number < previous || !IsFileField(number, wireType) || (ends.Count == 0 && number != FileName))
                {
                    break;
                }

                reader.Skip(wireType);
                previous = number;
                ends.Add(reader.Position);
            }
        }
        catch (InvalidDataException)
        {
            // The field that broke the format is not part of the file.
        }

        return ends;
    }

    private static bool IsFileField(int number, WireType wireType) => number switch
    {
        FileName or FilePackage or FileDependency or FileMessageType or FileEnumType or FileService
            or FileExtension or FileOptions or FileSourceCodeInfo or FileSyntax => wireType == WireType.LengthDelimited,
        FilePublicDependency or FileWeakDependency => wireType is WireType.Varint or WireType.LengthDelimited,
        FileEdition => wireType == WireType.Varint,
        _ => false,
    };

    /// <summary>Decodes a message, and its nested messages and enums, into the lists, by full name.</summary>
    private static void DecodeMessage(ReadOnlySpan<byte> data, string scope, List<ProtoMessage> messages, List<ProtoEnumType> enums)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        var fields = new List<ProtoField>();
        var nestedData = new List<Range>();
        var enumData = new List<Range>();
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (MessageName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (MessageField, WireType.LengthDelimited):
                    fields.Add(DecodeField(reader.ReadBytes()));
                    break;
                case (MessageNestedType, WireType.LengthDelimited):
                    nestedData.Add(RangeOf(ref reader));
                    break;
                case (MessageEnumType, WireType.LengthDelimited):
                    enumData.Add(RangeOf(ref reader));
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        var fullName = scope + Required(name, "A message");
        messages.Add(new ProtoMessage(fullName, fields));
        foreach (var range in nestedData)
        {
            DecodeMessage(data[range], fullName + ".", messages, enums);
        }

        foreach (var range in enumData)
        {
            enums.Add(DecodeEnum(data[range], fullName + "."));
        }
    }

    private static ProtoField DecodeField(ReadOnlySpan<byte> data)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        int? fieldNumber = null;
        var repeated = false;
        var type = ProtoFieldType.Unknown;
        string? typeName = null;
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (FieldName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (FieldNumber, WireType.Varint):
                    fieldNumber = reader.ReadInt32();
                    break;
                case (FieldLabel, WireType.Varint):
                    repeated = reader.ReadInt32() == LabelRepeated;
                    break;
                case (FieldType, WireType.Varint):
                    var value = reader.ReadInt32();
                    type = Enum.IsDefined((ProtoFieldType)value) ? (ProtoFieldType)value : ProtoFieldType.Unknown;
                    break;
                case (FieldTypeName, WireType.LengthDelimited):
                    typeName = TypeName(ref reader);
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        if (fieldNumber is not (>= 1 and <= ProtoReader.MaxFieldNumber))
        {
            throw new InvalidDataException($"The field \"{name}\" has no valid number.");
        }

        return new ProtoField(Required(name, "A field"), fieldNumber.Value, type, repeated, typeName);
    }

    private static ProtoEnumType DecodeEnum(ReadOnlySpan<byte> data, string scope)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        var values = new List<(string, int)>();
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (EnumName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (EnumValue, WireType.LengthDelimited):
                    values.Add(DecodeEnumValue(reader.ReadBytes()));
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return new ProtoEnumType(scope + Required(name, "An enum"), values);
    }

    private static (string Name, int Number) DecodeEnumValue(ReadOnlySpan<byte> data)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        var value = 0;
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (EnumValueName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (EnumValueNumber, WireType.Varint):
                    value = reader.ReadInt32();
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return (Required(name, "An enum value"), value);
    }

    private static ProtoService DecodeService(ReadOnlySpan<byte> data, string scope)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        var methods = new List<ProtoMethod>();
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (ServiceName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (ServiceMethod, WireType.LengthDelimited):
                    methods.Add(DecodeMethod(reader.ReadBytes()));
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return new ProtoService(scope + Required(name, "A service"), methods);
    }

    private static ProtoMethod DecodeMethod(ReadOnlySpan<byte> data)
    {
        var reader = new ProtoReader(data);
        string? name = null;
        string? input = null;
        string? output = null;
        var clientStreaming = false;
        var serverStreaming = false;
        while (reader.TryReadTag(out var number, out var wireType))
        {
            switch (number, wireType)
            {
                case (MethodName, WireType.LengthDelimited):
                    name = reader.ReadString();
                    break;
                case (MethodInputType, WireType.LengthDelimited):
                    input = TypeName(ref reader);
                    break;
                case (MethodOutputType, WireType.LengthDelimited):
                    output = TypeName(ref reader);
                    break;
                case (MethodClientStreaming, WireType.Varint):
                    clientStreaming = reader.ReadBool();
                    break;
                case (MethodServerStreaming, WireType.Varint):
                    serverStreaming = reader.ReadBool();
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return new ProtoMethod(
            Required(name, "A method"),
            Required(input, "A method's request"),
            Required(output, "A method's response"),
            clientStreaming,
            serverStreaming);
    }

    private static string Required(string? value, string what) =>
        string.IsNullOrEmpty(value) ? throw new InvalidDataException($"{what} has no name.") : value;
}
