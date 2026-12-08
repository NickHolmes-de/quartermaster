namespace Mags.App;

/// <summary>How a registration of the overlay's hotkey ended (<see cref="IHotkeyRegistrar.Register"/>).</summary>
internal enum HotkeyRegistration
{
    /// <summary>Windows holds it for the app.</summary>
    Registered,

    /// <summary>Another program holds it.</summary>
    Taken,

    /// <summary>Windows refused it for another reason, or the window was not there yet.</summary>
    Failed,
}
