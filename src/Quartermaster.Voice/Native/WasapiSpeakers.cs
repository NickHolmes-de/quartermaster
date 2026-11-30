using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Quartermaster.Voice.Speaking;
using static Quartermaster.Voice.Native.WasapiMicrophone;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Playback through WASAPI in shared mode, on Windows' default playback device, with Windows converting from mono
/// 16-bit at the stream's rate (docs/voice.md "The Clips"), with the same source-generated COM interop as the
/// microphone. Each stream has a thread of its own from the client's creation to its release, so that nothing is held
/// open between two things said.
/// </summary>
public sealed partial class WasapiSpeakers : IAudioOutput
{
    private const int Render = 0;
    private const int Console = 0;

    /// <summary>The client's buffer: 200 ms, in units of 100 ns.</summary>
    private const long BufferDuration = 2_000_000;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(5);
    private static readonly Guid RenderClientInterface = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    /// <inheritdoc/>
    public IAudioStream Open(int sampleRate)
    {
        var stream = new RenderThread(sampleRate);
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

    /// <summary>One stream, on a thread of its own: samples written are queued, and the thread feeds them to the client.</summary>
    private sealed class RenderThread(int sampleRate) : IAudioStream
    {
        private readonly Lock _gate = new();
        private readonly ManualResetEventSlim _started = new();
        private readonly ManualResetEventSlim _stop = new();
        private readonly ManualResetEventSlim _drained = new(true);
        private readonly List<float> _pending = [];
        private int _read;
        private bool _ended;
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

        public void Write(ReadOnlySpan<float> samples)
        {
            if (samples.IsEmpty)
            {
                return;
            }

            lock (_gate)
            {
                if (_ended)
                {
                    return;
                }

                foreach (var sample in samples)
                {
                    _pending.Add(sample);
                }

                _drained.Reset();
            }
        }

        public void Drain(CancellationToken cancellation)
        {
            WaitHandle.WaitAny([_drained.WaitHandle, _stop.WaitHandle, cancellation.WaitHandle]);
            cancellation.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            _stop.Set();
            _thread?.Join();
            _started.Dispose();
            _stop.Dispose();
            _drained.Dispose();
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
                Check(enumerator.GetDefaultAudioEndpoint(Render, Console, out var devicePointer));
                device = Wrap<IMMDevice>(devicePointer);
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

                // A stream that ended, as when the device went away, has nothing more to play.
                lock (_gate)
                {
                    _pending.Clear();
                    _read = 0;
                    _ended = true;
                    _drained.Set();
                }
            }
        }

        /// <summary>Feeds the client what is queued, every 10 ms, until the stream is stopped.</summary>
        private void Feed(IAudioClient client, IAudioRenderClient render, uint size)
        {
            var copy = new short[size];
            while (!_stop.Wait(Poll))
            {
                if (client.GetCurrentPadding(out var padding) < 0)
                {
                    return;
                }

                int count;
                lock (_gate)
                {
                    count = (int)Math.Min(size - padding, (uint)(_pending.Count - _read));
                    for (var i = 0; i < count; i++)
                    {
                        copy[i] = (short)Math.Round(Math.Clamp(_pending[_read + i], -1f, 1f) * short.MaxValue);
                    }

                    _read += count;
                    if (_read == _pending.Count)
                    {
                        _pending.Clear();
                        _read = 0;
                        if (padding == 0 && count == 0)
                        {
                            _drained.Set();
                        }
                    }
                }

                if (count == 0)
                {
                    continue;
                }

                if (render.GetBuffer((uint)count, out var data) < 0)
                {
                    return;
                }

                Marshal.Copy(copy, 0, data, count);
                render.ReleaseBuffer((uint)count, 0);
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
