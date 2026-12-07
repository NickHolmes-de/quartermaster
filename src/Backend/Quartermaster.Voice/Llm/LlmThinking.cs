namespace Quartermaster.Voice.Llm;

/// <summary>How a request asks the model to think (docs/voice-llm-models.md "The Models").</summary>
public enum LlmThinking
{
    /// <summary>Thinking off, as the app sends every request: <see cref="LlmModels.ThinkingOff"/>.</summary>
    Off,

    /// <summary>Adaptive thinking at <c>low</c> effort, which only <c>measure-llm</c> sends, to compare it with off.</summary>
    AdaptiveLow,
}
