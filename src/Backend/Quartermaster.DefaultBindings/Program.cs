using System.Diagnostics;
using System.Text;
using Quartermaster.DefaultBindings;

// Extracts the default bindings from a channel's Data.p4k and writes the app's actions table
// (ADR 0006, docs/bindings.md "The Tool"). Usage: <channel folder> <table file>.
if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Quartermaster.DefaultBindings <channel folder> <table file>");
    return 2;
}

var watch = Stopwatch.StartNew();
try
{
    var result = Extraction.Run(args[0], args[1]);
    Console.WriteLine($"Wrote {result.ActionCount} actions from {result.Build} to {Path.GetFullPath(args[1])} ({watch.Elapsed.TotalSeconds:F1} s)");
    if (!result.HasLabels)
    {
        Console.Error.WriteLine($"The archive holds no {Extraction.LabelsEntry}, so no action has a display name");
    }

    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
