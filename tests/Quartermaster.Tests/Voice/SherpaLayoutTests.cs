using System.Runtime.InteropServices;
using Quartermaster.Voice.Native;

namespace Quartermaster.Tests.Voice;

/// <summary>The structs of sherpa-onnx 2.0.3's <c>c-api.h</c>, whose sizes and offsets must be the header's on x64.</summary>
public sealed class SherpaLayoutTests
{
    [Fact]
    public void TheConfiguration_HasTheHeadersLayout()
    {
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.VitsConfig>());
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.MatchaConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.KokoroConfig>());
        Assert.Equal(48, Marshal.SizeOf<SherpaMethods.KittenConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.ZipvoiceConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.PocketConfig>());
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.SupertonicConfig>());
        Assert.Equal(424, Marshal.SizeOf<SherpaMethods.ModelConfig>());
        Assert.Equal(456, Marshal.SizeOf<SherpaMethods.TtsConfig>());
        Assert.Equal(104, Marshal.SizeOf<SherpaMethods.GenerationConfig>());
    }

    [Fact]
    public void TheFieldsSet_AreAtTheHeadersOffsets()
    {
        Assert.Equal(56, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.NumThreads)));
        Assert.Equal(60, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Debug)));
        Assert.Equal(64, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Provider)));
        Assert.Equal(128, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Kokoro)));
        Assert.Equal(32, Offset<SherpaMethods.KokoroConfig>(nameof(SherpaMethods.KokoroConfig.LengthScale)));
        Assert.Equal(48, Offset<SherpaMethods.KokoroConfig>(nameof(SherpaMethods.KokoroConfig.Lexicon)));
        Assert.Equal(432, Offset<SherpaMethods.TtsConfig>(nameof(SherpaMethods.TtsConfig.MaxNumSentences)));
        Assert.Equal(448, Offset<SherpaMethods.TtsConfig>(nameof(SherpaMethods.TtsConfig.SilenceScale)));
        Assert.Equal(8, Offset<SherpaMethods.GenerationConfig>(nameof(SherpaMethods.GenerationConfig.Sid)));
    }

    private static int Offset<T>(string field) => (int)Marshal.OffsetOf<T>(field);
}
