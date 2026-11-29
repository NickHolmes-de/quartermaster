using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Reads a <c>WM_INPUT</c>'s data and the game controllers present (docs/voice.md "Reading the Button"). A keyboard's
/// input gives its scan code; a controller's report is parsed by the HID parser in <c>hid.dll</c> into the buttons
/// held, and only for a device the caller asks about. It is used on the window's thread alone.
/// </summary>
internal sealed class RawInputData : IDisposable
{
    private readonly Dictionary<nint, Controller> _controllers = [];
    private byte[] _buffer = new byte[256];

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
            _controllers[gone].Dispose();
            _controllers.Remove(gone);
        }
    }

    /// <summary>
    /// The input's kind and device, read from its header alone, so that a report of a device not asked about is
    /// never read further.
    /// </summary>
    public (uint Type, nint Device)? Header(nint rawInput)
    {
        if (!Read(rawInput, out var length) || length < RawInputMethods.HeaderSize)
        {
            return null;
        }

        return (BinaryPrimitives.ReadUInt32LittleEndian(_buffer), (nint)BinaryPrimitives.ReadInt64LittleEndian(_buffer.AsSpan(8)));
    }

    /// <summary>
    /// The key of the input <see cref="Header"/> last read, when it is a keyboard's: its scan code, its <c>E0</c> flag
    /// and whether it went down. Null for a key with <c>E1</c>, such as Pause, or no scan code.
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
    /// The buttons held in the last report of the input <see cref="Header"/> last read, a controller's, as usages on
    /// the button page; empty for a device not known.
    /// </summary>
    public ushort[] HeldButtons(nint device)
    {
        if (!_controllers.TryGetValue(device, out var controller))
        {
            return [];
        }

        var hid = _buffer.AsSpan(RawInputMethods.HeaderSize);
        var reportSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(hid);
        var reports = (int)BinaryPrimitives.ReadUInt32LittleEndian(hid[4..]);
        if (reportSize <= 0 || reports <= 0 || 8 + ((long)reportSize * reports) > hid.Length)
        {
            return [];
        }

        // The last report is the newest state.
        var report = hid.Slice(8 + (reportSize * (reports - 1)), reportSize).ToArray();
        var usages = new ushort[controller.MaxUsages];
        var length = (uint)usages.Length;
        var status = RawInputMethods.HidP_GetUsages(
            RawInputMethods.HidPInput, PushToTalkButton.ButtonUsagePage, 0, usages, ref length, controller.PreparsedData, report, (uint)report.Length);
        return status == RawInputMethods.HidPSuccess ? usages[..(int)length] : [];
    }

    /// <summary>The device's product name, from a handle opened with no access rights; null when Windows gives none.</summary>
    public static string? ProductName(string path)
    {
        using var handle = RawInputMethods.CreateFile(path, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        var name = new char[127];
        return RawInputMethods.HidD_GetProductString(handle, name, (uint)(name.Length * 2))
            ? new string(name).TrimEnd('\0') is { Length: > 0 } text ? text : null
            : null;
    }

    /// <summary>Clears the last input's bytes once it is handled, so that nothing of a key stays in memory (DATA-21).</summary>
    public void Forget() => Array.Clear(_buffer);

    public void Dispose()
    {
        foreach (var controller in _controllers.Values)
        {
            controller.Dispose();
        }

        _controllers.Clear();
    }

    private static Controller? Open(nint handle)
    {
        var info = new byte[RawInputMethods.DeviceInfoSize];
        BinaryPrimitives.WriteUInt32LittleEndian(info, RawInputMethods.DeviceInfoSize);
        var size = (uint)info.Length;
        if (RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICEINFO, info, ref size) == uint.MaxValue
            || BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(4)) != RawInputMethods.RIM_TYPEHID)
        {
            return null;
        }

        var vendor = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(8));
        var product = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(12));
        var usagePage = BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(20));
        var usage = BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(22));
        if (usagePage != RawInputMethods.UsagePageGeneric || usage is not (RawInputMethods.UsageJoystick or RawInputMethods.UsageGamepad))
        {
            return null;
        }

        uint nameLength = 0;
        RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICENAME, (char[]?)null, ref nameLength);
        var name = new char[nameLength];
        if (nameLength == 0 || RawInputMethods.GetRawInputDeviceInfo(handle, RawInputMethods.RIDI_DEVICENAME, name, ref nameLength) == uint.MaxValue)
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

        var maxUsages = RawInputMethods.HidP_MaxUsageListLength(RawInputMethods.HidPInput, PushToTalkButton.ButtonUsagePage, data);
        var device = new ControllerDevice(handle, (ushort)vendor, (ushort)product, new string(name).TrimEnd('\0'));
        return new Controller(device, data, (int)Math.Max(maxUsages, 1));
    }

    private bool Read(nint rawInput, out int length)
    {
        uint size = 0;
        RawInputMethods.GetRawInputData(rawInput, RawInputMethods.RID_INPUT, null, ref size, RawInputMethods.HeaderSize);
        if (size > _buffer.Length)
        {
            _buffer = new byte[size];
        }

        // The last input's bytes are cleared first, so that nothing of a key read before stays in the buffer (DATA-21).
        Array.Clear(_buffer);
        var read = RawInputMethods.GetRawInputData(rawInput, RawInputMethods.RID_INPUT, _buffer, ref size, RawInputMethods.HeaderSize);
        length = (int)read;
        return read != uint.MaxValue && read > 0;
    }

    private sealed record Controller(ControllerDevice Device, nint PreparsedData, int MaxUsages) : IDisposable
    {
        public void Dispose() => Marshal.FreeHGlobal(PreparsedData);
    }
}
