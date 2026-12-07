using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Quartermaster.Logging;
using Quartermaster.Voice.Speaking;
using static Quartermaster.Voice.Native.WasapiMicrophone;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Playback through WASAPI in shared mode, on the device the player picked by its ID, or on Windows' default playback
/// device without one or while it is missing (docs/voice-speaking.md "Where the App Speaks"), with Windows converting
/// from mono 16-bit at the stream's rate (docs/voice-speaking.md "The Clips"), with the same source-generated COM
/// interop as the microphone. Each stream has a thread of its own from the client's creation to its release, so that
/// nothing is held open between two things said. The device is opened by its ID rather than left to Windows' per-app
/// setting, which does not hold for an app whose streams come and go.
/// </summary>
/// <param name="log">Says when the picked device goes missing and comes back, never which device it is (DATA-21).</param>
public sealed partial class WasapiSpeakers(AppLog log) : IAudioOutput
{
    private const int Render = PlaybackDevices.Render;
    private const int Console = PlaybackDevices.Console;

    private volatile string? _device;
    private volatile bool _missing;

    /// <inheritdoc/>
    public void Use(string? device)
    {
        _device = device;
        _missing = false;
    }

    /// <summary>
    /// The picked device while it is connected, else Windows' default, logging when the picked one goes missing or
    /// comes back.
    /// </summary>
    private IMMDevice Endpoint(IMMDeviceEnumerator enumerator)
    {
        if (_device is { } id)
        {
            if (enumerator.GetDevice(id, out var pointer) >= 0)
            {
                var picked = Wrap<IMMDevice>(pointer);
                if (picked.GetState(out var state) >= 0 && state == PlaybackDevices.Active)
                {
                    if (_missing)
                    {
                        _missing = false;
                        log.Info("The picked playback device is back");
                    }

                    return picked;
                }

                Release(picked);
            }

            if (!_missing)
            {
                _missing = true;
                log.Info("The picked playback device is missing, so Windows' default plays");
            }
        }

        Check(enumerator.GetDefaultAudioEndpoint(Render, Console, out var devicePointer));
        return Wrap<IMMDevice>(devicePointer);
    }

    /// <summary>The client's buffer: 200 ms, in units of 100 ns.</summary>
    private const long BufferDuration = 2_000_000;

    /// <summary>The samples a stream holds waiting for the client, in milliseconds: twice the client's buffer.</summary>
    private const int RingMilliseconds = 400;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(5);
    private static readonly Guid RenderClientInterface = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    /// <inheritdoc/>
    public IAudioStream Open(int sampleRate)
    {
        var stream = new RenderThread(this, sampleRate);
        stream.Start();
        return stream;
    }

    private static void Check(int result)
    {
        if (result < 0)
        {
            throw new AudioOutputException(result);
        }
    }

    /// <summary>
    /// One stream, on a thread of its own: samples written wait in a ring of fixed size, and the thread feeds them to the
    /// client.
    /// </summary>
    private sealed class RenderThread(WasapiSpeakers speakers, int sampleRate) : IAudioStream
    {
        private readonly ManualResetEventSlim _started = new();
        private readonly ManualResetEventSlim _stop = new();
        private readonly SampleRing _ring = new(sampleRate * RingMilliseconds / 1000);
        private Thread? _thread;
        private AudioOutputException? _failure;

        public void Start()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "Playback" };
            _thread.Start();
            if (!_started.Wait(OpenWait))
            {
                _stop.Set();
                throw new AudioOutputException(unchecked((int)0x800705B4));
            }

            if (_failure is { } failure)
            {
                _thread.Join();
                throw failure;
            }
        }

        public void Write(ReadOnlySpan<float> samples, CancellationToken cancellation) => _ring.Write(samples, cancellation);

        public void Drain(CancellationToken cancellation)
        {
            WaitHandle.WaitAny([_ring.Drained, _stop.WaitHandle, cancellation.WaitHandle]);
            cancellation.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            _stop.Set();
            _thread?.Join();

            // A thread that never started has not ended the ring, which a writer may still wait on.
            _ring.End();
            _started.Dispose();
            _stop.Dispose();
            _ring.Dispose();
        }

        private void Run()
        {
            var initialised = CoInitializeEx(0, 0) >= 0;
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioClient? client = null;
            IAudioRenderClient? render = null;
            var running = false;
            uint size = 0;
            try
            {
                Check(CoCreateInstance(EnumeratorClass, 0, ClsctxAll, EnumeratorInterface, out var enumeratorPointer));
                enumerator = Wrap<IMMDeviceEnumerator>(enumeratorPointer);
                device = speakers.Endpoint(enumerator);
                Check(device.Activate(AudioClientInterface, ClsctxAll, 0, out var clientPointer));
                client = Wrap<IAudioClient>(clientPointer);

                var format = new WaveFormat
                {
                    FormatTag = 1,
                    Channels = 1,
                    SamplesPerSecond = (uint)sampleRate,
                    AverageBytesPerSecond = (uint)sampleRate * 2,
                    BlockAlign = 2,
                    BitsPerSample = 16,
                    Size = 0,
                };
                Check(client.Initialize(0, AutoConvertPcm | SrcDefaultQuality, BufferDuration, 0, in format, 0));
                Check(client.GetBufferSize(out size));
                Check(client.GetService(RenderClientInterface, out var renderPointer));
                render = Wrap<IAudioRenderClient>(renderPointer);
                Check(client.Start());
                running = true;
            }
            catch (AudioOutputException e)
            {
                _failure = e;
            }
            catch (COMException e)
            {
                _failure = new AudioOutputException(e.HResult);
            }

            _started.Set();
            try
            {
                if (running && client is not null && render is not null)
                {
                    Feed(client, render, size);
                }
            }
            finally
            {
                if (running)
                {
                    client?.Stop();
                }

                Release(render);
                Release(client);
                Release(device);
                Release(enumerator);
                if (initialised)
                {
                    CoUninitialize();
                }

                // A stream that ended, as when the device went away, has nothing more to play, and its ring is zeroed.
                _ring.End();
            }
        }

        /// <summary>Feeds the client what waits in the ring, every 10 ms, until the stream is stopped.</summary>
        private unsafe void Feed(IAudioClient client, IAudioRenderClient render, uint size)
        {
            while (!_stop.Wait(Poll))
            {
                if (client.GetCurrentPadding(out var padding) < 0)
                {
                    return;
                }

                var count = (int)Math.Min(size - padding, (uint)_ring.Count);
                if (count == 0)
                {
                    _ring.Settle(devicePlaying: padding > 0);
                    continue;
                }

                if (render.GetBuffer((uint)count, out var data) < 0)
                {
                    return;
                }

                // Straight into the client's memory, which holds mono 16-bit samples.
                var written = _ring.Read(new Span<short>((void*)data, count));
                render.ReleaseBuffer((uint)written, 0);
            }
        }
    }

    [GeneratedComInterface]
    [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    internal partial interface IAudioRenderClient
    {
        [PreserveSig]
        int GetBuffer(uint frames, out nint data);

        [PreserveSig]
        int ReleaseBuffer(uint frames, uint flags);
    }
}
