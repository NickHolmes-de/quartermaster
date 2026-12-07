using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Reads a <c>WM_INPUT</c>'s data and the game controllers present (docs/voice-listening.md "Reading the Button"). A
/// keyboard's input gives its scan code; a controller's report is parsed by the HID parser in <c>hid.dll</c> into the
/// buttons held, and only for a device the caller asks about. The path every report takes allocates nothing. It is used
/// on the window's thread alone.
/// </summary>
internal sealed class RawInputData : IDisposable
{
    /// <summary>The longest device name read on the stack; a longer one, which no device seen has, is read into an array.</summary>
    private const int LongestStackName = 512;

    private readonly Dictionary<nint, Controller> _controllers = [];
    private byte[] _buffer = new byte[256];
    private Controller? _lastParsed;

    /// <summary>The controllers present, by their handle, as the last <see cref="Refresh"/> found them.</summary>
    public IReadOnlyList<ControllerDevice> Controllers => [.. _controllers.Values.Select(c => c.Device)];

    /// <summary>
    /// Finds the joysticks and gamepads connected now, with each one's model, path and preparsed data, and frees
    /// those of the devices gone.
    /// </summary>
    public void Refresh()
    {
        var size = (uint)Unsafe.SizeOf<RawInputMethods.RawInputDeviceListItem>();
        uint count = 0;
        RawInputMethods.GetRawInputDeviceList(null, ref count, size);
        var list = new RawInputMethods.RawInputDeviceListItem[count];
        var found = count == 0 ? 0 : RawInputMethods.GetRawInputDeviceList(list, ref count, size);
        var present = new HashSet<nint>();
        for (var i = 0; found != uint.MaxValue && i < found; i++)
        {
            if (list[i].Type != RawInputMethods.RIM_TYPEHID)
            {
                continue;
            }

            var handle = list[i].Device;
            if (_controllers.ContainsKey(handle) || Open(handle) is { } controller && _controllers.TryAdd(handle, controller))
            {
                present.Add(handle);
            }
        }

        foreach (var gone in _controllers.Keys.Where(h => !present.Contains(h)).ToList())
        {
            if (_lastParsed == _controllers[gone])
            {
                _lastParsed = null;
            }

            _controllers[gone].Dispose();
            _controllers.Remove(gone);
        }
    }

    /// <summary>
    /// The input's kind and device, read with <c>RID_HEADER</c> into the stack, so that the data of an input not asked
    /// about is never copied. <see cref="Read"/> then copies the data of one that is.
    /// </summary>
    public static (uint Type, nint Device)? Header(nint rawInput)
    {
        Span<byte> header = stackalloc byte[RawInputMethods.HeaderSize];
        var size = (uint)header.Length;
        var read = RawInputMethods.GetRawInputData(rawInput, RawInputMethods.RID_HEADER, header, ref size, RawInputMethods.HeaderSize);
        if (read == uint.MaxValue || read < RawInputMethods.HeaderSize)
        {
            return null;
        }

        return (BinaryPrimitives.ReadUInt32LittleEndian(header), (nint)BinaryPrimitives.ReadInt64LittleEndian(header[8..]));
    }

    /// <summary>
    /// Copies the input's whole data, header first, into the buffer <see cref="Key"/> and <see cref="HeldButtons"/>
    /// read, clearing what it held before (DATA-21); false when Windows gives none.
    /// </summary>
    public bool Read(nint rawInput)
    {
        uint size = 0;
        RawInputMethods.GetRawInputData(rawInput, RawInputMethods.RID_INPUT, 0, ref size, RawInputMethods.HeaderSize);
        if (size > _buffer.Length)
        {
            _buffer = new byte[size];
        }

        // The last input's bytes are cleared first, so that nothing of a key read before stays in the buffer (DATA-21).
        Array.Clear(_buffer);
        var read = RawInputMethods.GetRawInputData(rawInput, RawInputMethods.RID_INPUT, _buffer, ref size, RawInputMethods.HeaderSize);
        return read != uint.MaxValue && read >= RawInputMethods.HeaderSize;
    }

    /// <summary>
    /// The key of the input last <see cref="Read"/>, when it is a keyboard's: its scan code, its <c>E0</c> flag and
    /// whether it went down. Null for a key with <c>E1</c>, such as Pause, or no scan code.
    /// </summary>
    public (ushort ScanCode, bool Extended, bool Down)? Key()
    {
        var keyboard = _buffer.AsSpan(RawInputMethods.HeaderSize);
        var scanCode = BinaryPrimitives.ReadUInt16LittleEndian(keyboard);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(keyboard[2..]);
        if (scanCode is 0 or 0xFF || (flags & RawInputMethods.RI_KEY_E1) != 0)
        {
            return null;
        }

        return (scanCode, (flags & RawInputMethods.RI_KEY_E0) != 0, (flags & RawInputMethods.RI_KEY_BREAK) == 0);
    }

    /// <summary>
    /// The buttons held in the last report of the input last <see cref="Read"/>, a controller's, as usages on the
    /// button page; empty for a device not known. The span is over the controller's own buffer, valid until the next
    /// report or <see cref="Forget"/>.
    /// </summary>
    public ReadOnlySpan<ushort> HeldButtons(nint device)
    {
        if (!_controllers.TryGetValue(device, out var controller))
        {
            return [];
        }

        _lastParsed = controller;
        return HeldButtons(_buffer.AsSpan(RawInputMethods.HeaderSize), controller.PreparsedData, controller.Usages);
    }

    /// <summary>
    /// The buttons held in the last report of <paramref name="hid"/>, a <c>RAWHID</c>, parsed with the device's
    /// <paramref name="preparsedData"/> into <paramref name="usages"/>, and the part of it filled; empty when the
    /// reports don't fit the data or the parser refuses them.
    /// </summary>
    internal static ReadOnlySpan<ushort> HeldButtons(ReadOnlySpan<byte> hid, nint preparsedData, Span<ushort> usages)
    {
        if (hid.Length < 8)
        {
            return [];
        }

        var reportSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(hid);
        var reports = (int)BinaryPrimitives.ReadUInt32LittleEndian(hid[4..]);
        if (reportSize <= 0 || reports <= 0 || 8 + ((long)reportSize * reports) > hid.Length)
        {
            return [];
        }

        // The last report is the newest state.
        var report = hid.Slice(8 + (reportSize * (reports - 1)), reportSize);
        var length = (uint)usages.Length;
        var status = RawInputMethods.HidP_GetUsages(
            RawInputMethods.HidPInput, ControllerButton.UsagePage, 0, usages, ref length, preparsedData, report, (uint)report.Length);
        return status == RawInputMethods.HidPSuccess ? usages[..(int)Math.Min(length, (uint)usages.Length)] : [];
    }

    /// <summary>The device's product name, from a handle opened with no access rights; null when Windows gives none.</summary>
    public static string? ProductName(string path)
    {
        using var handle = RawInputMethods.CreateFile(path, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        Span<char> name = stackalloc char[127];
        name.Clear();
        return RawInputMethods.HidD_GetProductString(handle, name, (uint)(name.Length * 2))
            && name.TrimEnd('\0') is { Length: > 0 } text
                ? new string(text)
                : null;
    }

    /// <summary>
    /// Clears the last input's bytes, and the buttons its report held, once it is handled, so that nothing of a key or
    /// a button not picked stays in memory (DATA-21).
    /// </summary>
    public void Forget()
    {
        Array.Clear(_buffer);
        if (_lastParsed is { } controller)
        {
            Array.Clear(controller.Usages);
            _lastParsed = null;
        }
    }

    public void Dispose()
    {
        foreach (var controller in _controllers.Values)
        {
            controller.Dispose();
        }

        _controllers.Clear();
        _lastParsed = null;
    }

    private static Controller? Open(nint handle)
    {
        Span<byte> info = stackalloc byte[RawInputMethods.DeviceInfoSize];
        info.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(info, RawInputMethods.DeviceInfoSize);
        var size = (uint)info.Length;
        if (RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICEINFO, info, ref size) == uint.MaxValue
            || BinaryPrimitives.ReadUInt32LittleEndian(info[4..]) != RawInputMethods.RIM_TYPEHID)
        {
            return null;
        }

        var vendor = BinaryPrimitives.ReadUInt32LittleEndian(info[8..]);
        var product = BinaryPrimitives.ReadUInt32LittleEndian(info[12..]);
        var usagePage = BinaryPrimitives.ReadUInt16LittleEndian(info[20..]);
        var usage = BinaryPrimitives.ReadUInt16LittleEndian(info[22..]);
        if (usagePage != RawInputMethods.UsagePageGeneric || usage is not (RawInputMethods.UsageJoystick or RawInputMethods.UsageGamepad))
        {
            return null;
        }

        uint nameLength = 0;
        RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICENAME, 0, ref nameLength);
        if (nameLength == 0)
        {
            return null;
        }

        Span<char> name = nameLength <= LongestStackName ? stackalloc char[(int)nameLength] : new char[nameLength];
        name.Clear();
        if (RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICENAME, name, ref nameLength) == uint.MaxValue)
        {
            return null;
        }

        uint dataSize = 0;
        RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_PREPARSEDDATA, 0, ref dataSize);
        if (dataSize == 0)
        {
            return null;
        }

        var data = Marshal.AllocHGlobal((int)dataSize);
        if (RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_PREPARSEDDATA, data, ref dataSize) == uint.MaxValue)
        {
            Marshal.FreeHGlobal(data);
            return null;
        }

        var maxUsages = RawInputMethods.HidP_MaxUsageListLength(RawInputMethods.HidPInput, ControllerButton.UsagePage, data);
        var device = new ControllerDevice(handle, (ushort)vendor, (ushort)product, new string(name.TrimEnd('\0')));
        return new Controller(device, data, new ushort[Math.Max(maxUsages, 1)]);
    }

    /// <summary>A controller present: its device, its preparsed data, and the buffer its reports' buttons are parsed into.</summary>
    private sealed class Controller(ControllerDevice device, nint preparsedData, ushort[] usages) : IDisposable
    {
        public ControllerDevice Device { get; } = device;

        public nint PreparsedData { get; } = preparsedData;

        public ushort[] Usages { get; } = usages;

        public void Dispose() => Marshal.FreeHGlobal(PreparsedData);
    }
}
