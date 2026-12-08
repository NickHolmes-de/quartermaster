using System.ComponentModel;
using System.Windows.Input;
using Mags.Keys;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Anthropic Key: the key the LLM's requests are sent with (ADR 0047 "The Anthropic key", DATA-25). The masked field's
/// key is kept, or the key is removed, straight in Credential Manager through the store both executables share, never
/// over the pipe, and the field is cleared once the key is kept or refused, or the page is left. The app is told only
/// that the key changed, by its name, and says whether one is set in the setup's state, so that the window never reads
/// a key back. Keeping one tells the player to set a monthly spending limit (CLOUD-8), as <c>mags key set</c> does.
/// </summary>
internal sealed class AnthropicKeyModel : PageModel, INotifyPropertyChanged
{
    private readonly IKeyStore _keys;
    private string _key = "";
    private string _note = "";
    private bool? _keySet;

    /// <param name="keys">Where the keys are kept; only written to and deleted from, never read.</param>
    public AnthropicKeyModel(IKeyStore keys)
        : base(SettingsPage.AnthropicKey)
    {
        _keys = keys;
        Keep = new RelayCommand(KeepKey);
        Remove = new RelayCommand(RemoveKey);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the service's name once its key was kept or removed, for the app to be told.</summary>
    public event Action<string>? KeyChanged;

    /// <summary>The masked field's text: the key being typed or pasted, cleared once used.</summary>
    public string Key
    {
        get => _key;
        set
        {
            value ??= "";
            if (_key == value)
            {
                return;
            }

            _key = value;
            Raise(nameof(Key));
            Raise(nameof(CanKeep));
        }
    }

    /// <summary>Whether the field holds something to keep.</summary>
    public bool CanKeep => !string.IsNullOrWhiteSpace(_key);

    /// <summary>
    /// Whether "Remove" is offered: unless no key is known to be set, so that a key can be removed while the app is not
    /// connected, since removing reads nothing.
    /// </summary>
    public bool CanRemove => _keySet != false;

    /// <summary>Whether a key is set, as the app said it; empty before it has.</summary>
    public string StateText => _keySet switch
    {
        true => "A key is set: questions and debriefs are answered.",
        false => "No key is set: fixed phrases and callouts work, but questions and debriefs aren't answered.",
        null => "",
    };

    /// <summary>What the last keep or remove came to; empty when there is nothing to say.</summary>
    public string Note
    {
        get => _note;
        private set
        {
            if (_note == value)
            {
                return;
            }

            _note = value;
            Raise(nameof(Note));
        }
    }

    /// <summary>Keeps the field's key, replacing one set before, and clears the field.</summary>
    public ICommand Keep { get; }

    /// <summary>Removes the key kept.</summary>
    public ICommand Remove { get; }

    /// <summary>Shows whether a key is set, from the setup's state the app sent; null when none has come.</summary>
    public void ShowSetup(AppMessage.SetupState? state) => ShowKeySet(state?.AnthropicKey);

    /// <summary>The page was left or the window closed: the field and the note are cleared.</summary>
    public void Left()
    {
        Key = "";
        Note = "";
    }

    /// <summary>
    /// Checks the key's shape, as <c>mags key set</c> does, and keeps it; spaces at either end are dropped, as a paste
    /// may add them. Sends nothing, so that the first question is the key's test. The field is cleared either way.
    /// </summary>
    private void KeepKey()
    {
        var key = _key.AsSpan().Trim();
        try
        {
            if (key.IsEmpty)
            {
                Note = "";
                return;
            }

            if (!ApiKeys.HasShape(ApiKeys.Anthropic, key))
            {
                Note = "That is not the shape of an Anthropic API key (it starts sk-ant-), so it was not kept.";
                return;
            }

            _keys.Write(ApiKeys.Anthropic, key);
        }
        catch (KeyStoreException e)
        {
            // The message names the call and Windows' error code alone.
            Note = $"The key can't be kept: {e.Message}.";
            return;
        }
        finally
        {
            Key = "";
        }

        Note = "The key is kept by Windows' Credential Manager, on this PC only. Set a monthly spending limit for it in "
            + "the Anthropic Console's limits, since only Anthropic can cap what the key spends. Nothing was sent: the "
            + "first question by voice is the key's test.";

        // Known here, so that the page says it before the app's state comes, or while it can't.
        ShowKeySet(true);
        KeyChanged?.Invoke(ApiKeys.Anthropic);
    }

    /// <summary>Removes the key; a key that was not set is said, and the app is told either way.</summary>
    private void RemoveKey()
    {
        Key = "";
        try
        {
            Note = _keys.Remove(ApiKeys.Anthropic) ? "The key was removed." : "No key was set.";
        }
        catch (KeyStoreException e)
        {
            Note = $"The key can't be removed: {e.Message}.";
            return;
        }

        ShowKeySet(false);
        KeyChanged?.Invoke(ApiKeys.Anthropic);
    }

    private void ShowKeySet(bool? set)
    {
        _keySet = set;
        Raise(nameof(CanRemove));
        Raise(nameof(StateText));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
