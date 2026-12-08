using System.ComponentModel;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Phrases (ADR 0047, docs/voice-commands.md "The First List"): the fixed phrases whose action has no keyboard binding,
/// which do nothing until the player binds it in the game, as the app works them out with the player's bindings while
/// the game runs and the defaults while it does not. It informs and is not a step. The page asks for the list each
/// time it is opened, so that a binding changed in the game shows.
/// </summary>
internal sealed class PhrasesModel() : PageModel(SettingsPage.Phrases), INotifyPropertyChanged
{
    private AppMessage.Phrases? _phrases;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the page wants the list from the app.</summary>
    public event Action? ListWanted;

    /// <summary>Whose bindings the list was worked out from; empty before the app has sent it.</summary>
    public string BindingsText => _phrases switch
    {
        null => "",
        { PlayersBindings: true } => "With your bindings, read while the game runs.",
        _ => "With the game's default bindings, since the game is not running. Start it to check your own.",
    };

    /// <summary>How many phrases do nothing yet, or that every one has a key; empty before the app has sent the list.</summary>
    public string SummaryText => _phrases switch
    {
        null => "",
        { Unbound.Count: 0 } => "Every fixed phrase's action has a key.",
        { Unbound.Count: var count, Total: var total } =>
            $"{count} of {total} fixed phrases do nothing until their action has a key. Bind each in the game's Options, Keybindings, under the category and name shown.",
    };

    /// <summary>The phrases whose action has no key, one row each.</summary>
    public IReadOnlyList<PhraseRow> Rows => _phrases is null ? [] : [.. _phrases.Unbound.Select(PhraseRow.Of)];

    /// <summary>The page was opened: it asks the app for the list.</summary>
    public void Opened() => ListWanted?.Invoke();

    /// <summary>Shows the list the app sent; null while the window waits for it, as after it connected again.</summary>
    public void Show(AppMessage.Phrases? phrases)
    {
        _phrases = phrases;
        Raise(nameof(BindingsText));
        Raise(nameof(SummaryText));
        Raise(nameof(Rows));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One phrase whose action has no key: what is said, and where the game's key-bindings screen shows its action.</summary>
/// <param name="Said">The phrase, with its variants in brackets.</param>
/// <param name="Where">The category and name on the key-bindings screen, with the action's map and name.</param>
internal sealed record PhraseRow(string Said, string Where)
{
    /// <summary>The row for <paramref name="phrase"/>.</summary>
    public static PhraseRow Of(UnboundPhrase phrase) => new(
        phrase.Variants.Count == 0 ? phrase.Phrase : $"{phrase.Phrase} ({string.Join(", ", phrase.Variants)})",
        (phrase.Category is null ? "Not in the game's actions table" : $"{phrase.Category} > {phrase.ActionName}")
            + $" [{phrase.ActionMap} / {phrase.Action}]");
}
