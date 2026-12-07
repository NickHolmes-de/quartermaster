using Quartermaster.Game.Bindings;

namespace Quartermaster.Game.Input;

/// <summary>The mute key's name names no key the app can send.</summary>
public sealed record KeyNotSendable;

/// <summary>The mute key is bound in the game to <paramref name="Action"/>, so it is never sent, since holding it would act in the game.</summary>
public sealed record KeyBoundInGame(BoundAction Action);

/// <summary>Why a key can't be the chat's mute key (docs/voice-listening.md "Muting the Chat").</summary>
public union MuteKeyProblem(KeyNotSendable, KeyBoundInGame);
