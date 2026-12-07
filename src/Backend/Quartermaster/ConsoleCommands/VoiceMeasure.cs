using System.Diagnostics;
using System.Globalization;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.ConsoleCommands;

/// <summary>The process's own working set and processor time, so that a test stands in for them.</summary>
internal interface IProcessGauge
{
    /// <summary>The working set in MB, after a full collection, so that garbage not yet collected is not counted.</summary>
    double WorkingSetMegabytes();

    /// <summary>The private bytes committed, in MB, so that memory still held is told apart from a working set not trimmed.</summary>
    double PrivateMegabytes();

    /// <summary>The processor time used so far, over every core.</summary>
    TimeSpan ProcessorTime();
}

/// <summary>The gauge of this process.</summary>
internal sealed class CurrentProcessGauge : IProcessGauge
{
    public double WorkingSetMegabytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var process = Process.GetCurrentProcess();
        return process.WorkingSet64 / (1024.0 * 1024.0);
    }

    public double PrivateMegabytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 / (1024.0 * 1024.0);
    }

    public TimeSpan ProcessorTime()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }
}

/// <summary>
/// <c>quartermaster voice measure</c>: loads voice's two models in this process, as the background app does while voice
/// is on, and measures what they add (docs/app-measuring.md "Measuring"): the working set with each loaded, the CPU idle with
/// both, the time and CPU from a button's release to the text and the command, the time the voice takes to its first
/// samples, and the working set and CPU once both are freed again. It prints figures only, with no detail of the PC
/// and nothing that was recognised but the phrase table's names, so that the output can be pasted into an issue.
/// </summary>
/// <param name="wait">Waits out an idle period; a test passes one that only moves its clock.</param>
internal sealed class VoiceMeasure(
    ISpeechLoader speech,
    ISynthesisLoader voice,
    IProcessGauge gauge,
    TimeProvider time,
    Action<TimeSpan> wait,
    TextWriter output)
{
    /// <summary>The command spoken when no clip is given, synthesised by the voice.</summary>
    public const string ClipText = "Deploy landing gear.";

    /// <summary>The phrase <see cref="ClipText"/> should match, so that a wrong recognition is seen.</summary>
    public const string ClipCommand = "deploy_landing_gear";

    /// <summary>The sentence spoken to time the voice: the first of the made-up answer <c>test-speech</c> speaks.</summary>
    public static readonly string Sentence = SpokenText.Sentences(SpokenText.ForVoice(VoiceCommand.TestAnswer))[0];

    /// <summary>The rate the speech-to-text takes its samples at (ADR 0013).</summary>
    public const int SpeechRate = 16_000;

    /// <summary>
    /// Measures, and prints one line a figure. <paramref name="clip"/> is 16 kHz mono samples of a command; with none,
    /// the voice speaks <see cref="ClipText"/> and that is used. Exits 0 when everything was measured, and 1 when a
    /// model can't be loaded or there is no clip to recognise.
    /// </summary>
    public int Run(float[]? clip, TimeSpan idle, int repeats)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(repeats, 1);
        var before = gauge.WorkingSetMegabytes();
        var privateBefore = gauge.PrivateMegabytes();
        var idleBefore = IdleCpu(idle);

        ISpeechToText? speechToText = null;
        ISpeechSynthesis? synthesis = null;
        try
        {
            var start = time.GetTimestamp();
            try
            {
                speechToText = speech.Load();
            }
            catch (SpeechLoadException e)
            {
                output.WriteLine($"The speech-to-text can't be loaded: {e.Message}.");
                return 1;
            }

            var speechLoad = time.GetElapsedTime(start);
            var withSpeech = gauge.WorkingSetMegabytes();

            TimeSpan? voiceLoad = null;
            double? withVoice = null;
            start = time.GetTimestamp();
            try
            {
                synthesis = voice.Load();
                voiceLoad = time.GetElapsedTime(start);
                withVoice = gauge.WorkingSetMegabytes();
            }
            catch (SpeechLoadException e)
            {
                output.WriteLine($"The voice can't be loaded, so it is not measured: {e.Message}.");
            }

            var idleLoaded = IdleCpu(idle);

            clip ??= synthesis is null ? null : Synthesise(synthesis, ClipText);
            if (clip is null)
            {
                output.WriteLine("There is no clip to recognise: give one with --clip, or place the voice's files.");
                return 1;
            }

            var recognition = Recognise(speechToText, clip, repeats);
            var speaking = synthesis is null ? null : Speak(synthesis, repeats);

            speechToText.Dispose();
            speechToText = null;
            synthesis?.Dispose();
            synthesis = null;
            var after = gauge.WorkingSetMegabytes();
            var privateAfter = gauge.PrivateMegabytes();
            var idleAfter = IdleCpu(idle);

            Print((before, privateBefore), idleBefore, speechLoad, withSpeech, voiceLoad, withVoice, idleLoaded, idle, clip.Length, recognition, speaking, (after, privateAfter), idleAfter);
            return 0;
        }
        finally
        {
            speechToText?.Dispose();
            synthesis?.Dispose();
        }
    }

    /// <summary>The CPU over an idle period, as a share of one core.</summary>
    private double IdleCpu(TimeSpan idle)
    {
        var cpu = gauge.ProcessorTime();
        var start = time.GetTimestamp();
        wait(idle);
        return Share(gauge.ProcessorTime() - cpu, time.GetElapsedTime(start));
    }

    private Recognition Recognise(ISpeechToText speechToText, float[] clip, int repeats)
    {
        var toText = new List<double>();
        var toCommand = new List<double>();
        var matched = 0;
        var cpu = gauge.ProcessorTime();
        var wall = time.GetTimestamp();
        for (var i = 0; i < repeats; i++)
        {
            // The release is when the clip is handed over, as Recogniser times it.
            var released = time.GetTimestamp();
            var text = speechToText.Transcribe(clip);
            toText.Add(time.GetElapsedTime(released).TotalMilliseconds);
            var utterance = PhraseMatcher.Match(text);
            toCommand.Add(time.GetElapsedTime(released).TotalMilliseconds);
            if (utterance is HeardCommands { Phrases: [{ Name: ClipCommand }] })
            {
                matched++;
            }
        }

        return new Recognition(toText, toCommand, matched, Share(gauge.ProcessorTime() - cpu, time.GetElapsedTime(wall)));
    }

    private Speaking Speak(ISpeechSynthesis synthesis, int repeats)
    {
        var sentence = synthesis.Words.Prepare(Sentence, out _);
        var toFirst = new List<double>();
        var cpu = gauge.ProcessorTime();
        var wall = time.GetTimestamp();
        double audio = 0;
        for (var i = 0; i < repeats; i++)
        {
            var start = time.GetTimestamp();
            double? first = null;
            long samples = 0;
            synthesis.Speak(sentence, chunk =>
            {
                first ??= time.GetElapsedTime(start).TotalMilliseconds;
                samples += chunk.Length;
                return true;
            });
            toFirst.Add(first ?? time.GetElapsedTime(start).TotalMilliseconds);
            audio += samples / (double)synthesis.SampleRate;
        }

        var elapsed = time.GetElapsedTime(wall);
        return new Speaking(toFirst, Share(gauge.ProcessorTime() - cpu, elapsed), audio / Math.Max(elapsed.TotalSeconds, 0.001));
    }

    /// <summary>The voice's samples of a text, from its rate to the speech-to-text's.</summary>
    private static float[] Synthesise(ISpeechSynthesis synthesis, string text)
    {
        var samples = new List<float>();
        synthesis.Speak(synthesis.Words.Prepare(SpokenText.ForVoice(text), out _), chunk =>
        {
            samples.AddRange(chunk);
            return true;
        });
        return Resample(samples, synthesis.SampleRate, SpeechRate);
    }

    /// <summary>Linear resampling, enough for a clip measured, not one played.</summary>
    internal static float[] Resample(IReadOnlyList<float> samples, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0 || from == to)
        {
            return [.. samples];
        }

        var length = (int)((long)samples.Count * to / from);
        var result = new float[length];
        for (var i = 0; i < length; i++)
        {
            var position = (double)i * from / to;
            var index = (int)position;
            var next = Math.Min(index + 1, samples.Count - 1);
            var fraction = (float)(position - index);
            result[i] = (samples[index] * (1 - fraction)) + (samples[next] * fraction);
        }

        return result;
    }

    private void Print(
        (double WorkingSet, double Private) start,
        double idleBefore,
        TimeSpan speechLoad,
        double withSpeech,
        TimeSpan? voiceLoad,
        double? withVoice,
        double idleLoaded,
        TimeSpan idle,
        int clipSamples,
        Recognition recognition,
        Speaking? speaking,
        (double WorkingSet, double Private) end,
        double idleAfter)
    {
        var c = CultureInfo.InvariantCulture;
        var before = start.WorkingSet;
        var after = end.WorkingSet;
        output.WriteLine(string.Create(c, $"Before loading: working set {before:F1} MB, private {start.Private:F1} MB, CPU {idleBefore:F2} % of one core over {idle.TotalSeconds:F0} s idle."));
        output.WriteLine(string.Create(c, $"Speech model: loaded in {speechLoad.TotalMilliseconds:F0} ms, working set {withSpeech:F1} MB (+{withSpeech - before:F1})."));
        if (voiceLoad is { } load && withVoice is { } voiced)
        {
            output.WriteLine(string.Create(c, $"Voice: loaded in {load.TotalMilliseconds:F0} ms, working set {voiced:F1} MB (+{voiced - withSpeech:F1})."));
        }

        output.WriteLine(string.Create(c, $"Idle with the models loaded: CPU {idleLoaded:F2} % of one core over {idle.TotalSeconds:F0} s."));
        output.WriteLine(string.Create(c, $"Recognising a {clipSamples / (double)SpeechRate:F1} s clip, {recognition.ToText.Count} times: release to text median {Median(recognition.ToText):F0} ms (max {recognition.ToText.Max():F0}), to the command median {Median(recognition.ToCommand):F0} ms; CPU {recognition.Cpu:F0} % of one core while recognising; {ClipCommand} matched {recognition.Matched} of {recognition.ToText.Count}."));
        if (speaking is not null)
        {
            output.WriteLine(string.Create(c, $"Speaking a sentence, {speaking.ToFirst.Count} times: to its first samples median {Median(speaking.ToFirst):F0} ms (first {speaking.ToFirst[0]:F0}); {speaking.RealTime:F1} s of speech a second; CPU {speaking.Cpu:F0} % of one core while speaking."));
            if (voiceLoad is { } cold)
            {
                output.WriteLine(string.Create(c, $"Release to the first spoken word of a reply in words, with no LLM: {Median(recognition.ToCommand) + Median(speaking.ToFirst):F0} ms with the voice loaded, {Median(recognition.ToCommand) + cold.TotalMilliseconds + Median(speaking.ToFirst):F0} ms with it to load."));
            }
        }

        output.WriteLine(string.Create(c, $"After freeing both: working set {after:F1} MB ({after - before:+0.0;-0.0} over before loading), private {end.Private:F1} MB ({end.Private - start.Private:+0.0;-0.0}), CPU {idleAfter:F2} % of one core over {idle.TotalSeconds:F0} s idle."));
    }

    internal static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static double Share(TimeSpan cpu, TimeSpan wall) => wall <= TimeSpan.Zero ? 0 : 100 * cpu.TotalSeconds / wall.TotalSeconds;

    private sealed record Recognition(IReadOnlyList<double> ToText, IReadOnlyList<double> ToCommand, int Matched, double Cpu);

    private sealed record Speaking(IReadOnlyList<double> ToFirst, double Cpu, double RealTime);
}
