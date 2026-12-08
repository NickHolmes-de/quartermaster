using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Mags.Logging;
using Mags.Voice.Audio;

namespace Mags.Voice.Native;

/// <summary>
/// The microphone through WASAPI in shared mode, on the capture device the player picked, opened by its ID, or on
/// Windows' default communications capture device without one or while it is missing, with Windows converting to
/// 16 kHz mono 16-bit (docs/voice-listening.md "The Audio"). The COM calls are source-generated, which is AOT-clean.
/// Each <see cref="Open"/> creates and starts a client on a thread of its own, and disposing it stops and releases the
/// client, so that the microphone is not held open between presses. Nothing is written to a file.
/// </summary>
public sealed partial class WasapiMicrophone : IMicrophone
{
    private readonly PickedMicrophone _picked;

    /// <param name="log">Says when the picked microphone goes missing and comes back, never which device it is (DATA-21).</param>
    public WasapiMicrophone(AppLog log)
    {
        _picked = new PickedMicrophone(log);
        _picked.MissingChanged += () => PickedMissingChanged?.Invoke();
    }

    /// <inheritdoc/>
    public bool PickedMissing => _picked.Missing;

    /// <inheritdoc/>
    public event Action? PickedMissingChanged;

    /// <inheritdoc/>
    public void Use(string? device) => _picked.Use(device);

    private const int EAccessDenied = unchecked((int)0x80070005);
    internal const uint AutoConvertPcm = 0x80000000;
    internal const uint SrcDefaultQuality = 0x08000000;
    private const uint BufferSilent = 0x2;
    private const int Capture = AudioDevices.Capture;
    private const int Communications = AudioDevices.Communications;
    internal const uint ClsctxAll = 0x17;

    /// <summary>The client's buffer: 200 ms, in units of 100 ns.</summary>
    private const long BufferDuration = 2_000_000;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);

    /// <summary>Zeros handed on for a packet the client marks silent: a tenth of a second, in as many calls as it takes.</summary>
    private static readonly short[] Silence = new short[ClipBuffer.SampleRate / 10];
    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(5);

    internal static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    internal static readonly Guid EnumeratorInterface = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    internal static readonly Guid AudioClientInterface = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
    private static readonly Guid CaptureClientInterface = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");

    private static readonly StrategyBasedComWrappers Wrappers = new();

    /// <inheritdoc/>
    public IDisposable Open(SamplesHandler samples)
    {
        // The pick as it is now, so that the capture's thread and the note below speak of one device.
        var picked = _picked.Id;
        var capture = new CaptureThread(picked, samples);
        capture.Start();

        // Told on the caller's thread once the capture runs, so that an open that failed says nothing of the device.
        _picked.Opened(picked, connected: !capture.PickedMissing);
        return capture;
    }

    /// <summary>
    /// The device <paramref name="picked"/> names while it is connected, else Windows' default communications device,
    /// with whether the picked one was missing.
    /// </summary>
    private static (IMMDevice Device, bool PickedMissing) Endpoint(IMMDeviceEnumerator enumerator, string? picked)
    {
        if (picked is null)
        {
            return (Default(enumerator), false);
        }

        if (enumerator.GetDevice(picked, out var pointer) >= 0)
        {
            var device = Wrap<IMMDevice>(pointer);
            if (device.GetState(out var state) >= 0 && state == AudioDevices.Active)
            {
                return (device, false);
            }

            Release(device);
        }

        return (Default(enumerator), true);
    }

    private static IMMDevice Default(IMMDeviceEnumerator enumerator)
    {
        Check(enumerator.GetDefaultAudioEndpoint(Capture, Communications, out var pointer));
        return Wrap<IMMDevice>(pointer);
    }

    internal static T Wrap<T>(nint pointer)
    {
        try
        {
            return (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    internal static void Release(object? com)
    {
        if (com is ComObject comObject)
        {
            comObject.FinalRelease();
        }
    }

    private static void Check(int result)
    {
        if (result < 0)
        {
            throw new MicrophoneException(result, denied: result == EAccessDenied);
        }
    }

    [LibraryImport("ole32.dll")]
    internal static partial int CoInitializeEx(nint reserved, uint model);

    [LibraryImport("ole32.dll")]
    internal static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    internal static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    /// <summary>The capture of one press, on a thread of its own from the client's creation to its release.</summary>
    private sealed class CaptureThread(string? picked, SamplesHandler samples) : IDisposable
    {
        private readonly ManualResetEventSlim _started = new();
        private readonly ManualResetEventSlim _stop = new();
        private Thread? _thread;
        private MicrophoneException? _failure;

        /// <summary>Whether the picked device was missing, so that the default was opened; set before the start is told.</summary>
        public bool PickedMissing { get; private set; }

        public void Start()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "Microphone" };
            _thread.Start();
            if (!_started.Wait(OpenWait))
            {
                _stop.Set();
                throw new MicrophoneException(unchecked((int)0x800705B4), denied: false);
            }

            if (_failure is { } failure)
            {
                _thread.Join();
                throw failure;
            }
        }

        public void Dispose()
        {
            _stop.Set();
            _thread?.Join();
            _started.Dispose();
            _stop.Dispose();
        }

        private void Run()
        {
            // The thread joins the multithreaded apartment, so that the client may be called from it alone.
            var initialised = CoInitializeEx(0, 0) >= 0;
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioClient? client = null;
            IAudioCaptureClient? capture = null;
            var running = false;
            try
            {
                Check(CoCreateInstance(EnumeratorClass, 0, ClsctxAll, EnumeratorInterface, out var enumeratorPointer));
                enumerator = Wrap<IMMDeviceEnumerator>(enumeratorPointer);
                (device, var missing) = Endpoint(enumerator, picked);
                PickedMissing = missing;
                Check(device.Activate(AudioClientInterface, ClsctxAll, 0, out var clientPointer));
                client = Wrap<IAudioClient>(clientPointer);

                var format = new WaveFormat
                {
                    FormatTag = 1,
                    Channels = 1,
                    SamplesPerSecond = ClipBuffer.SampleRate,
                    AverageBytesPerSecond = ClipBuffer.SampleRate * 2,
                    BlockAlign = 2,
                    BitsPerSample = 16,
                    Size = 0,
                };
                Check(client.Initialize(0, AutoConvertPcm | SrcDefaultQuality, BufferDuration, 0, in format, 0));
                Check(client.GetService(CaptureClientInterface, out var capturePointer));
                capture = Wrap<IAudioCaptureClient>(capturePointer);
                Check(client.Start());
                running = true;
            }
            catch (MicrophoneException e)
            {
                _failure = e;
            }
            catch (COMException e)
            {
                _failure = new MicrophoneException(e.HResult, denied: e.HResult == EAccessDenied);
            }

            _started.Set();
            try
            {
                if (running && capture is not null)
                {
                    Read(capture);
                }
            }
            finally
            {
                if (running)
                {
                    client?.Stop();
                }

                Release(capture);
                Release(client);
                Release(device);
                Release(enumerator);
                if (initialised)
                {
                    CoUninitialize();
                }
            }
        }

        /// <summary>
        /// Reads the client's packets until the capture is stopped, each one's samples handed on as a span over the
        /// client's own memory before it is released, so that nothing of what was said is copied here; a packet marked
        /// silent is handed on as zeros.
        /// </summary>
        private unsafe void Read(IAudioCaptureClient capture)
        {
            while (!_stop.Wait(Poll))
            {
                while (capture.GetNextPacketSize(out var packet) >= 0 && packet > 0)
                {
                    if (capture.GetBuffer(out var data, out var frames, out var flags, out _, out _) < 0)
                    {
                        return;
                    }

                    try
                    {
                        if ((flags & BufferSilent) != 0 || data == 0)
                        {
                            for (var left = (int)frames; left > 0; left -= Silence.Length)
                            {
                                samples(Silence.AsSpan(0, Math.Min(left, Silence.Length)));
                            }
                        }
                        else
                        {
                            samples(new ReadOnlySpan<short>((void*)data, (int)frames));
                        }
                    }
                    finally
                    {
                        capture.ReleaseBuffer(frames);
                    }
                }
            }
        }
    }

    /// <summary><c>WAVEFORMATEX</c>.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormat
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSecond;
        public uint AverageBytesPerSecond;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort Size;
    }

    [GeneratedComInterface]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, uint stateMask, out nint devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out nint device);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out nint device);
    }

    [GeneratedComInterface]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        [PreserveSig]
        int Activate(in Guid interfaceId, uint context, nint parameters, out nint instance);

        [PreserveSig]
        int OpenPropertyStore(uint access, out nint store);

        /// <summary>The device's ID, in memory the caller frees with <c>CoTaskMemFree</c>.</summary>
        [PreserveSig]
        int GetId(out nint id);

        [PreserveSig]
        int GetState(out uint state);
    }

    [GeneratedComInterface]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    internal partial interface IAudioClient
    {
        [PreserveSig]
        int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, in WaveFormat format, nint sessionGuid);

        [PreserveSig]
        int GetBufferSize(out uint frames);

        [PreserveSig]
        int GetStreamLatency(out long latency);

        [PreserveSig]
        int GetCurrentPadding(out uint frames);

        [PreserveSig]
        int IsFormatSupported(int shareMode, nint format, out nint closest);

        [PreserveSig]
        int GetMixFormat(out nint format);

        [PreserveSig]
        int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

        [PreserveSig]
        int Start();

        [PreserveSig]
        int Stop();

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int SetEventHandle(nint handle);

        [PreserveSig]
        int GetService(in Guid interfaceId, out nint service);
    }

    [GeneratedComInterface]
    [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    internal partial interface IAudioCaptureClient
    {
        [PreserveSig]
        int GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePosition, out ulong counterPosition);

        [PreserveSig]
        int ReleaseBuffer(uint frames);

        [PreserveSig]
        int GetNextPacketSize(out uint frames);
    }
}
