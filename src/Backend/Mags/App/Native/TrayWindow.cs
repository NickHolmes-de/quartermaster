using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mags.Logging;

namespace Mags.App.Native;

/// <summary>
/// The tray icon and its menu, on a hidden top-level window of the app's own with its own message loop
/// (docs/app.md "The Tray Icon"). The window is top-level, not message-only, so that it receives
/// <c>TaskbarCreated</c>, which tells it to add the icon again after Explorer restarts, and
/// <c>WM_QUERYENDSESSION</c> and <c>WM_ENDSESSION</c>. <see cref="Run"/> blocks on the thread that calls it, the
/// UI thread. It changes no state of the app: a click is handed to the app's commands, which post it to the
/// dispatcher, and <see cref="SetTooltip"/> and <see cref="Close"/> may be called from any thread.
/// </summary>
internal sealed class TrayWindow(AppLog log) : ITray
{
    private const string ClassName = "Mags.TrayWindow";
    private const uint IconId = 1;
    private const uint CallbackMessage = NativeMethods.WM_APP + 1;
    private const uint TooltipMessage = NativeMethods.WM_APP + 2;
    private const uint StatusItemId = 100;

    /// <summary>The characters of a status line copied onto the stack for the menu, its null character included.</summary>
    private const int StatusLineRoom = 512;

    private readonly AppLog _log = log;

    // Written by SetTooltip on any thread and read on the UI thread, so that the UI thread sees the newest text.
    private volatile string _tooltip = string.Empty;
    private nint _window;
    private int _closing;
    private uint _taskbarCreated;

    // Kept in a field so that the delegate the window class points to is never collected.
    private NativeMethods.WindowProc? _procedure;

    // Set by Run, before the window exists, so that the window procedure never sees it unset.
    private IAppCommands? _commands;

    /// <summary>The menu's items, by the id the menu returns.</summary>
    private enum MenuItem
    {
        /// <summary>Not an item: the menu was closed without a choice.</summary>
        None = 0,

        StartWithWindows = 1,
        OpenDataFolder = 2,
        Quit = 3,
        Report = 4,
        LabelEntries = 5,
        TryVoiceAgain = 6,
        PickButtons = 7,
        Callouts = 8,
        Debriefs = 9,
        SetUpVoice = 10,
        UpdatePlaces = 11,
        Settings = 12,
        Overlay = 13,
        Update = 14,
    }

    /// <summary>
    /// Creates the window and the icon, and runs the message loop until the window is closed. The player's choices
    /// go to <paramref name="commands"/>, on the UI thread.
    /// </summary>
    /// <exception cref="Win32Exception">The window class or the window can't be created.</exception>
    public void Run(string tooltip, IAppCommands commands)
    {
        _tooltip = tooltip;
        _commands = commands;
        _procedure = WindowProcedure;
        var instance = NativeMethods.GetModuleHandle(null);
        var className = Marshal.StringToHGlobalUni(ClassName);
        try
        {
            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)Unsafe.SizeOf<NativeMethods.WindowClass>(),
                Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
                Instance = instance,
                ClassName = className,
            };
            if (NativeMethods.RegisterClass(in windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            _taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
            var window = NativeMethods.CreateWindow(0, className, "Mags", 0, 0, 0, 0, 0, 0, 0, instance, 0);
            if (window == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            // Both the window and the flag are exchanged, each a full fence, so that a Close on another thread
            // either sees the window or is seen here.
            Interlocked.Exchange(ref _window, window);
            if (Volatile.Read(ref _closing) != 0)
            {
                Post(window, NativeMethods.WM_CLOSE);
            }

            Notify(NativeMethods.NIM_ADD);
            while (NativeMethods.GetMessage(out var message, 0, 0, 0) > 0)
            {
                NativeMethods.DispatchMessage(in message);
            }
        }
        finally
        {
            Volatile.Write(ref _window, 0);
            Marshal.FreeHGlobal(className);
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/> as the icon's tooltip, and as the menu's first line.
    /// </summary>
    public void SetTooltip(string text)
    {
        _tooltip = text;
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            Post(window, TooltipMessage);
        }
    }

    /// <summary>
    /// Closes the window, which removes the icon and ends <see cref="Run"/>. Called before the window exists, it is
    /// kept, and <see cref="Run"/> closes the window as soon as it has created it.
    /// </summary>
    public void Close()
    {
        Interlocked.Exchange(ref _closing, 1);
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            Post(window, NativeMethods.WM_CLOSE);
        }
    }

    /// <summary>
    /// Posts a message to the window; a failure is logged with the last error's code, so that a lost tooltip or close
    /// shows in the log.
    /// </summary>
    private void Post(nint window, uint message)
    {
        if (!NativeMethods.PostMessage(window, message, 0, 0))
        {
            _log.Warning($"A message to the tray window could not be posted: error {Marshal.GetLastPInvokeError()}");
        }
    }

    private nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        // An exception must never cross into Windows.
        try
        {
            if (message == _taskbarCreated && _taskbarCreated != 0)
            {
                Notify(NativeMethods.NIM_ADD);
                return 0;
            }

            switch (message)
            {
                case CallbackMessage:
                    if ((uint)(lParam & 0xFFFF) is NativeMethods.WM_RBUTTONUP or NativeMethods.WM_LBUTTONUP)
                    {
                        ShowMenu(window);
                    }

                    return 0;
                case TooltipMessage:
                    Notify(NativeMethods.NIM_MODIFY);
                    return 0;
                case NativeMethods.WM_QUERYENDSESSION:
                    return 1;
                case NativeMethods.WM_ENDSESSION:
                    if (wParam != 0)
                    {
                        _commands?.EndSession();
                    }

                    return 0;
                case NativeMethods.WM_CLOSE:
                    NativeMethods.DestroyWindow(window);
                    return 0;
                case NativeMethods.WM_DESTROY:
                    Notify(NativeMethods.NIM_DELETE);
                    NativeMethods.PostQuitMessage(0);
                    return 0;
                default:
                    return NativeMethods.DefWindowProc(window, message, wParam, lParam);
            }
        }
        catch (Exception e)
        {
            _log.Error("The tray window failed", e);
            return 0;
        }
    }

    private void Notify(uint action)
    {
        var data = new NativeMethods.NotifyIconData
        {
            Size = (uint)Unsafe.SizeOf<NativeMethods.NotifyIconData>(),
            Window = Volatile.Read(ref _window),
            Id = IconId,
            Flags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            CallbackMessage = CallbackMessage,
            Icon = NativeMethods.LoadIcon(0, NativeMethods.IDI_APPLICATION),
        };
        NativeMethods.SetTip(ref data, _tooltip);
        if (!NativeMethods.ShellNotifyIcon(action, ref data) && action == NativeMethods.NIM_ADD)
        {
            // Explorer may not have its tray yet, as at the start of a Windows session. It then sends
            // TaskbarCreated, which adds the icon again.
            _log.Debug("The tray icon could not be added");
        }
    }

    private void ShowMenu(nint window)
    {
        if (_commands is not { } commands)
        {
            return;
        }

        var menu = NativeMethods.CreatePopupMenu();
        if (menu == 0)
        {
            return;
        }

        try
        {
            // The tooltip's lines, the app's state and voice's, each a status line of its own, copied with its null
            // character onto the stack; a line too long for it, which the app never writes, is passed as a string.
            const uint status = NativeMethods.MF_STRING | NativeMethods.MF_GRAYED | NativeMethods.MF_DISABLED;
            var tooltip = _tooltip;
            Span<char> text = stackalloc char[StatusLineRoom];
            foreach (var range in tooltip.AsSpan().Split('\n'))
            {
                var line = tooltip.AsSpan(range);
                if (line.Length >= StatusLineRoom)
                {
                    NativeMethods.AppendMenu(menu, status, StatusItemId, line.ToString());
                    continue;
                }

                line.CopyTo(text);
                text[line.Length] = '\0';
                NativeMethods.AppendMenuText(menu, status, StatusItemId, text[..(line.Length + 1)]);
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Report, "Report");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.LabelEntries, "Label entries");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            if (commands.OffersVoiceAgain)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.TryVoiceAgain, "Try voice again");
            }

            var callouts = commands.CalloutsOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | callouts, (nuint)MenuItem.Callouts, "Callouts");
            var debriefs = commands.DebriefsOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | debriefs, (nuint)MenuItem.Debriefs, "Debriefs");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.PickButtons, "Pick push-to-talk buttons");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.SetUpVoice, "Set up voice");
            if (commands.PlacesNeedUpdate)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.UpdatePlaces, "Update game data");
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            var overlay = commands.OverlayShown ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | overlay, (nuint)MenuItem.Overlay, "Overlay");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Settings, "Settings…");
            var check = commands.StartsWithWindows ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | check, (nuint)MenuItem.StartWithWindows, "Start with Windows");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.OpenDataFolder, "Open the data folder");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            if (commands.UpdateOffered is { } version)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Update, $"Update to {version}");
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Quit, "Quit");

            NativeMethods.GetCursorPos(out var point);
            // The menu closes when the player clicks elsewhere only if its window is in the foreground.
            NativeMethods.SetForegroundWindow(window);
            var chosen = NativeMethods.TrackPopupMenu(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD,
                point.X,
                point.Y,
                0,
                window,
                0);
            Post(window, NativeMethods.WM_NULL);
            switch ((MenuItem)chosen)
            {
                case MenuItem.StartWithWindows:
                    commands.ToggleStartWithWindows();
                    break;
                case MenuItem.OpenDataFolder:
                    commands.OpenDataFolder();
                    break;
                case MenuItem.Report:
                    commands.OpenReport();
                    break;
                case MenuItem.LabelEntries:
                    commands.OpenLabelling();
                    break;
                case MenuItem.TryVoiceAgain:
                    commands.TryVoiceAgain();
                    break;
                case MenuItem.Callouts:
                    commands.ToggleCallouts();
                    break;
                case MenuItem.Debriefs:
                    commands.ToggleDebriefs();
                    break;
                case MenuItem.PickButtons:
                    commands.OpenButtonPicking();
                    break;
                case MenuItem.SetUpVoice:
                    commands.OpenSetup();
                    break;
                case MenuItem.UpdatePlaces:
                    commands.OpenPlacesUpdate();
                    break;
                case MenuItem.Settings:
                    commands.OpenSettings();
                    break;
                case MenuItem.Overlay:
                    commands.ToggleOverlay();
                    break;
                case MenuItem.Quit:
                    commands.Quit();
                    break;
                case MenuItem.Update:
                    commands.ApplyUpdate();
                    break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }
}
