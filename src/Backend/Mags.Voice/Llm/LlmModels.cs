namespace Mags.Voice.Llm;

/// <summary>
/// The models, one constant per job, so that measuring changes it in one place (docs/voice-llm-models.md "The Models").
/// </summary>
public static class LlmModels
{
    /// <summary>Claude Haiku 5.5, the fastest.</summary>
    public const string Haiku = "claude-haiku-5-5";

    /// <summary>Claude Sonnet 5.5, the larger, which <c>measure-llm</c> may run an exchange on to compare.</summary>
    public const string Sonnet = "claude-sonnet-5-5";

    /// <summary>An exchange, a command or a question: the fastest, since the player waits on it.</summary>
    public const string Exchange = Haiku;

    /// <summary>A debrief, which no one waits on mid-flight.</summary>
    public const string Debrief = Sonnet;

    /// <summary>
    /// How a request to <paramref name="model"/> switches thinking off, so that an answer comes as fast as the model
    /// gives it: omitted, Claude Haiku 5.5 and Claude Sonnet 5.5 think. Haiku 5.5 takes <c>disabled</c> at its default
    /// effort; Sonnet 5.5 refuses that, and takes <c>between_tools</c>.
    /// </summary>
    public static string ThinkingOff(string model) => model == Sonnet ? "between_tools" : "disabled";
}
