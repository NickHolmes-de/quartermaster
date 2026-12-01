using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Quartermaster.Game.Input;

/// <summary>
/// Sends keys with <c>SendInput</c> and the scan-code flag, and finds whether the game has the focus from
/// the foreground window's process, which opens no handle to the game (docs/bindings.md "Focus").
/// </summary>
public sealed partial class WindowsGameKeyboard : IGameKeyboard
{
    private const uint InputKeyboard = 1;
    private const uint ExtendedKey = 0x0001;
    private const uint KeyUp = 0x0002;
    private const uint UseScanCode = 0x0008;

    /// <summary>The most steps sent from the stack: 640 bytes of <c>INPUT</c>.</summary>
    private const int LongestStackBatch = 16;

    public bool GameHasFocus()
    {
        var window = GetForegroundWindow();
        if (window == 0)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(window, out var processId);
        if (processId == 0)
        {
            return false;
        }

        // The list of processes is a snapshot of the system's, and opens no handle to any of them.
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameInstall.ExecutableName));
        try
        {
            return processes.Any(process => process.Id == processId);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    public bool Send(ReadOnlySpan<InputStep> steps)
    {
        // A press is a key and its modifiers, a handful of steps; a longer batch, which none is, goes on the heap.
        Span<Input> inputs = steps.Length <= LongestStackBatch ? stackalloc Input[steps.Length] : new Input[steps.Length];
        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            var flags = UseScanCode
                | (step.Key.IsExtended ? ExtendedKey : 0)
                | (step.Kind == InputStepKind.Up ? KeyUp : 0);
            inputs[i] = new Input
            {
                Type = InputKeyboard,
                Keyboard = new KeyboardInput { ScanCode = step.Key.Code, Flags = flags },
            };
        }

        return SendInput((uint)inputs.Length, inputs, Unsafe.SizeOf<Input>()) == inputs.Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    /// <summary>
    /// <c>INPUT</c>: its type, then a union whose largest member, <c>MOUSEINPUT</c>, makes it 40 bytes on x64.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)]
        public uint Type;

        [FieldOffset(8)]
        public KeyboardInput Keyboard;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint SendInput(uint count, ReadOnlySpan<Input> inputs, int size);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}
