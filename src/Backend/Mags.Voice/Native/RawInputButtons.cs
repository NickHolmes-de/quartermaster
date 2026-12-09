using System.Globalization;
using Mags.Logging;
using Mags.Voice.Buttons;

namespace Mags.Voice.Native;

/// <summary>
/// Reads the push-to-talk buttons with Raw Input while push-to-talk runs, and waits for the press that picks one
/// (docs/voice-listening.md "Reading the Button", "Picking a Button"). What Raw Input reports goes through a
/// <see cref="ButtonMatcher"/>, so that any key or button but a picked one is dropped at once (DATA-21). Both listen
/// through the process's one <see cref="RawInputReader"/>. <see cref="Start"/> and <see cref="StopReading"/> are called
/// one at a time, as <see cref="PushToTalk"/> calls them under its lock.
/// </summary>
public sealed class RawInputButtons(RawInputReader reader, AppLog log) : IButtonReader, IButtonPicker
{
    private readonly Lock _gate = new();
    private RawInputListener? _listener;
    private RawInputData? _data;

    /// <inheritdoc/>
    /// <exception cref="System.ComponentModel.Win32Exception">The window can't be created or registered.</exception>
    public void Start(PushToTalkButtons buttons, Action<ButtonEvent> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        var matcher = new ButtonMatcher(buttons);
        var data = new RawInputData();

        void Raise(IReadOnlyList<ButtonEvent> events)
        {
            foreach (var change in events)
            {
                changed(change);
            }
        }

        void Input(nint rawInput)
        {
            try
            {
                // Only the header is read first, so that a report of a device not watched is never copied.
                switch (RawInputData.Header(rawInput))
                {
                    case (RawInputMethods.RIM_TYPEKEYBOARD, _) when data.Read(rawInput) && data.Key() is var (scanCode, extended, down):
                        Raise(matcher.Key(scanCode, extended, down));
                        break;
                    case (RawInputMethods.RIM_TYPEHID, var device) when matcher.Watches(device) && data.Read(rawInput):
                        Raise(matcher.Report(device, data.HeldButtons(device)));
                        break;
                }
            }
            finally
            {
                data.Forget();
            }
        }

        void DevicesChanged()
        {
            data.Refresh();
            Raise(matcher.Devices(data.Controllers));
        }

        lock (_gate)
        {
            _data = data;
        }

        // The controllers present at the start are known before the first report, so that a button whose device is
        // missing says so at once.
        try
        {
            if (matcher.WatchesControllers)
            {
                data.Refresh();
                Raise(matcher.Devices(data.Controllers));
            }

            var devices = (matcher.WatchesKeys ? RawInputDevices.Keyboard : RawInputDevices.None)
                | (matcher.WatchesControllers ? RawInputDevices.Controllers : RawInputDevices.None);
            var listener = reader.Listen(devices, Input, DevicesChanged);
            lock (_gate)
            {
                _listener = listener;
            }
        }
        catch
        {
            // A start that failed leaves nothing behind: nothing listens, and the controllers' data, with its unmanaged
            // memory, is freed, so that the next start doesn't overwrite it unfreed.
            StopReading();
            throw;
        }
    }

    /// <inheritdoc/>
    public void StopReading()
    {
        RawInputListener? listener;
        RawInputData? data;
        lock (_gate)
        {
            (listener, data, _listener, _data) = (_listener, _data, null, null);
        }

        // The controllers' data is freed only once nothing calls the listener that reads it; one whose call did not end
        // in time keeps it until the process ends, so that nothing reads freed memory.
        if (listener is null || listener.Leave())
        {
            data?.Dispose();
        }
        else
        {
            log.Warning("The push-to-talk buttons' reader did not end in time, and is left to end on its own");
        }
    }

    /// <inheritdoc/>
    public async Task<PickedButton?> PickAsync(TimeSpan wait, Func<bool> taking, CancellationToken cancellation)
    {
        var picked = new TaskCompletionSource<PickedButton?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = new RawInputData();
        var heldBefore = new Dictionary<nint, ushort[]>();

        void Input(nint rawInput)
        {
            try
            {
                switch (RawInputData.Header(rawInput))
                {
                    case (RawInputMethods.RIM_TYPEKEYBOARD, _) when data.Read(rawInput) && data.Key() is (var scanCode, var extended, true) && taking():
                        picked.TrySetResult(new PickedButton(PushToTalkButton.Key(scanCode, extended), KeyName(scanCode, extended)));
                        break;
                    case (RawInputMethods.RIM_TYPEHID, var device) when data.Read(rawInput):
                        // Kept until the next report, so copied: the picking runs for seconds only.
                        var held = data.HeldButtons(device).ToArray();
                        var before = heldBefore.GetValueOrDefault(device, []);
                        heldBefore[device] = held;
                        // What is held is followed while presses are not taken, so that a button held then is no press
                        // once they are.
                        if (held.FirstOrDefault(usage => !before.Contains(usage)) is var usage and > 0
                            && taking()
                            && data.Controllers.FirstOrDefault(c => c.Handle == device) is { Handle: not 0 } controller)
                        {
                            picked.TrySetResult(new PickedButton(
                                PushToTalkButton.Controller(controller.VendorId, controller.ProductId, controller.Path, usage),
                                ControllerName(controller.VendorId, controller.ProductId, controller.Path, usage)));
                        }

                        break;
                }
            }
            finally
            {
                data.Forget();
            }
        }

        RawInputListener? listener = null;
        try
        {
            data.Refresh();
            listener = reader.Listen(RawInputDevices.Keyboard | RawInputDevices.Controllers, Input, data.Refresh);
            return await picked.Task.WaitAsync(wait, cancellation);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            // As for the reading, the controllers' data is freed only once nothing calls the listener that reads it.
            if (listener is null || listener.Leave())
            {
                data.Dispose();
            }
            else
            {
                log.Warning("The pick's reader did not end in time, and is left to end on its own");
            }
        }
    }

    /// <summary>The key's name as Windows gives it, such as "Right Ctrl".</summary>
    private static string KeyName(ushort scanCode, bool extended)
    {
        Span<char> text = stackalloc char[64];
        var length = RawInputMethods.GetKeyNameText((scanCode << 16) | (extended ? 1 << 24 : 0), text, text.Length);
        return length > 0
            ? new string(text[..Math.Min(length, text.Length)])
            : string.Create(CultureInfo.InvariantCulture, $"the key with scan code {(extended ? "E0 " : string.Empty)}{scanCode:X2}");
    }

    /// <inheritdoc/>
    public string Name(PushToTalkButton button) => button switch
    {
        KeyButton key => KeyName(key.ScanCode, key.Extended),
        ControllerButton controller => ControllerName(controller.VendorId, controller.ProductId, controller.DevicePath, controller.Usage),
    };

    /// <summary>
    /// "button 5 on a controller 1234:ABCD", with the product's name where Windows gives one for the device's path,
    /// which a device unplugged or a path not read gives none.
    /// </summary>
    private static string ControllerName(ushort vendorId, ushort productId, string? path, ushort usage)
    {
        var model = string.Create(CultureInfo.InvariantCulture, $"{vendorId:X4}:{productId:X4}");
        return path is not null && RawInputData.ProductName(path) is { } product
            ? string.Create(CultureInfo.InvariantCulture, $"button {usage} on {product} ({model})")
            : string.Create(CultureInfo.InvariantCulture, $"button {usage} on a controller {model}");
    }
}
