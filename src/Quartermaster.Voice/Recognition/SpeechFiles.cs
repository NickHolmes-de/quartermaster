using System.Security.Cryptography;

namespace Quartermaster.Voice.Recognition;

/// <summary>A file the app loads native code or data from, named by its SHA-256 (DEV-13).</summary>
public sealed record PinnedFile(string Name, string Sha256);

/// <summary>
/// Where a pinned file is fetched from on the player's consent, and its size, which bounds what is written (ADR 0016,
/// CLOUD-12). The address is a constant beside the pin, so that moving the pin moves it too.
/// </summary>
public sealed record PinnedDownload(PinnedFile File, Uri Address, long Size);

/// <summary>
/// The files of the speech-to-text, each pinned to its version and SHA-256 and checked before the first is loaded
/// (DEV-13, ADR 0013): <c>whisper.cpp</c>'s DLLs from release <see cref="Release"/>, which ship beside the executable,
/// and the <c>base.en</c> model, which the player places in the app's folder. Every one is checked, since ggml loads
/// its CPU variant itself.
/// </summary>
public static class SpeechFiles
{
    /// <summary>The <c>whisper.cpp</c> release the DLLs come from, its <c>whisper-bin-x64.zip</c>.</summary>
    public const string Release = "b5907";

    /// <summary>The model, as the player places it in the app's folder.</summary>
    public static PinnedFile Model { get; } = new("ggml-base.en.bin", "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002");

    /// <summary>The model's address: the Hugging Face repository <c>ggerganov/whisper.cpp</c> at the commit pinned.</summary>
    public const string ModelAddress = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base.en.bin";

    /// <summary>The model's download, for <c>quartermaster setup</c>.</summary>
    public static PinnedDownload ModelDownload { get; } = new(Model, new Uri(ModelAddress), 147_964_211);

    /// <summary>The DLLs, as <see cref="Release"/>'s <c>Release</c> folder holds them.</summary>
    public static IReadOnlyList<PinnedFile> Libraries { get; } =
    [
        new("whisper.dll", "9b97c86cc0980bf630c673916b2ab7a3f8f591bc8ed59361210d21d111b61e79"),
        new("ggml.dll", "854b3c776bf7b5dfe12dc64206a81fece241582d49adff87346b934e1f006361"),
        new("ggml-base.dll", "8d39c07aa87336605b9f635a620dca54717a05ee469a0a8360a98548c13f79f0"),
        new("ggml-cpu-alderlake.dll", "ad8f82b0844638d32ae3430164253c2959c6ced3df91dfe537bf4a4659a78192"),
        new("ggml-cpu-cannonlake.dll", "ee77279108cabd969f343d59e1b276cd4865e253fd9a95ff2964a3ffc8deb1e1"),
        new("ggml-cpu-cascadelake.dll", "5fc36128c3fd4bdd9695a15a6fb107f0ddae8dfdfff5ebeb2c164cb86fab6c44"),
        new("ggml-cpu-haswell.dll", "4f73242546d21ac9d969d7f0b65b59425b6735f200a282217e4bcdb1241b7412"),
        new("ggml-cpu-icelake.dll", "0c81fb0c1eb667d16704db6769746452204765948e0acccf5a4ac0c24d48de87"),
        new("ggml-cpu-sandybridge.dll", "7359322839c10611644a5f4905ae2bf94727f0d75199f7952c0156bbc07428a4"),
        new("ggml-cpu-skylakex.dll", "1677c24c9dfc47e78af1a23151c39d7275198bc6195c6d3c6b303ab845527d48"),
        new("ggml-cpu-sse42.dll", "12750ca1f363f89aac65897eec07e263f529fd4935d0ee12922663c7904b95e2"),
        new("ggml-cpu-x64.dll", "c693e520294a5c4c664676d32a5adbd4dd4afc737abd7f722299833d46807ad1"),
    ];

    /// <summary>
    /// Checks every DLL in <paramref name="libraryFolder"/> and the model at <paramref name="modelPath"/> against its
    /// pin. Throws for the first that is missing or differs, naming it by its pinned name.
    /// </summary>
    /// <exception cref="SpeechLoadException">A file is missing or is not the one pinned.</exception>
    public static void Check(string libraryFolder, string modelPath)
    {
        foreach (var library in Libraries)
        {
            Check(library, Path.Combine(libraryFolder, library.Name), new SpeechLibraryMissing());
        }

        Check(Model, modelPath, new SpeechModelMissing());
    }

    /// <summary>Whether the file at <paramref name="path"/> has the SHA-256 of <paramref name="pin"/>.</summary>
    public static bool Matches(PinnedFile pin, string path)
    {
        ArgumentNullException.ThrowIfNull(pin);
        using var stream = File.OpenRead(path);

        // Hashed and written as hex on the stack, and compared there, so that no string of the hash is made.
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(stream, hash);
        Span<char> hex = stackalloc char[SHA256.HashSizeInBytes * 2];
        return Convert.TryToHexStringLower(hash, hex, out var written) && hex[..written].SequenceEqual(pin.Sha256);
    }

    /// <summary>Checks one file against its pin, naming it by its pinned name when it is missing or differs.</summary>
    internal static void Check(PinnedFile pin, string path, SpeechProblem missing)
    {
        if (!File.Exists(path))
        {
            throw new SpeechLoadException(missing, $"{pin.Name} is missing");
        }

        bool matches;
        try
        {
            matches = Matches(pin, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SpeechLoadException(missing, $"{pin.Name} can't be read");
        }

        if (!matches)
        {
            throw new SpeechLoadException(new SpeechFileFailedCheck(), $"{pin.Name} is not the file pinned");
        }
    }
}
