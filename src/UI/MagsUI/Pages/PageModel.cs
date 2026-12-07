using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// A page of the settings window (ADR 0047 "The pages and their order"), which the window shows through the data
/// template of its type, with compiled bindings.
/// </summary>
/// <param name="page">Which page it is.</param>
internal abstract class PageModel(SettingsPage page)
{
    /// <summary>Which page it is.</summary>
    public SettingsPage Page { get; } = page;

    /// <summary>The page's title, as the list of pages and the overview name it.</summary>
    public string Title => TitleOf(Page);

    /// <summary>Whether it is one of the setup's steps, which the first start walks in order.</summary>
    public bool IsStep => Page is >= SettingsPage.VoiceFiles and <= SettingsPage.Overlay;

    /// <summary>The title of <paramref name="page"/>.</summary>
    public static string TitleOf(SettingsPage page) => page switch
    {
        SettingsPage.SettingUp => "Setting Up",
        SettingsPage.VoiceFiles => "Voice Files",
        SettingsPage.PushToTalk => "Push-to-Talk",
        SettingsPage.VoiceChat => "Voice Chat",
        SettingsPage.Speaking => "Speaking",
        SettingsPage.AnthropicKey => "Anthropic Key",
        SettingsPage.GameData => "Game Data",
        SettingsPage.Overlay => "Overlay",
        SettingsPage.Phrases => "Phrases",
        SettingsPage.General => "General",
        _ => page.ToString(),
    };
}

/// <summary>A page whose task is not done yet: it shows its name and nothing else.</summary>
internal sealed class PlainPageModel(SettingsPage page) : PageModel(page);

/// <summary>Speaking: so far the Callouts switch, as the app last sent it.</summary>
/// <param name="settings">The settings' state the switch shows and changes.</param>
internal sealed class SpeakingModel(StatusModel settings) : PageModel(SettingsPage.Speaking)
{
    /// <summary>The settings' state the switch shows and changes.</summary>
    public StatusModel Settings { get; } = settings;
}

/// <summary>
/// General: Start with Windows, and the game's folder for when Windows refuses the process's path, picked with the
/// folder dialog, which the view opens, or cleared. Debug logging and the update feed stay in the settings file alone.
/// </summary>
/// <param name="settings">The settings' state the page shows and changes.</param>
internal sealed class GeneralModel(StatusModel settings) : PageModel(SettingsPage.General)
{
    /// <summary>The settings' state the page shows and changes.</summary>
    public StatusModel Settings { get; } = settings;

    /// <summary>Raised with the folder the player picked, or null when they cleared it.</summary>
    public event Action<string?>? GameFolderRequested;

    /// <summary>Clears the folder set.</summary>
    public ICommand ClearGameFolder => field ??= new RelayCommand(() => GameFolderRequested?.Invoke(null));

    /// <summary>The player picked <paramref name="folder"/> in the folder dialog; asks the app to keep it.</summary>
    public void GameFolderPicked(string folder) => GameFolderRequested?.Invoke(folder);

    /// <summary>The folder dialog failed: the page says so, and the folder stays as it was.</summary>
    public void PickFailed() => Settings.ShowGameFolderPickFailed();
}
