using Quartermaster.Game.Input;

namespace Quartermaster.Tests.Game.Input;

/// <summary>
/// A telemetry service that takes the actions it is given, logs each call into <paramref name="log"/>, and
/// answers OK unless an answer is queued; a queued null makes the call fail.
/// </summary>
internal sealed class FakeActionService(List<string> log) : IActionService
{
    public Dictionary<string, TriggerableAction> Actions { get; } = new(StringComparer.Ordinal);

    public Queue<TriggerAnswer?> Answers { get; } = new();

    public event Action? Changed;

    /// <summary>Takes the action, as the service lists it.</summary>
    public FakeActionService Take(string name, bool holdable = false)
    {
        Actions[name] = new TriggerableAction(name, "Other", holdable);
        return this;
    }

    /// <summary>Tells the listeners that the actions changed, as the service does when its list is read or forgotten.</summary>
    public void RaiseChanged() => Changed?.Invoke();

    public TriggerableAction? Find(string name) => Actions.GetValueOrDefault(name);

    public Task<TriggerAnswer> TriggerAsync(string name, TimeSpan? hold, CancellationToken cancellationToken)
    {
        log.Add(hold is { } time ? $"trigger {name} hold {time.TotalMilliseconds:0} ms" : $"trigger {name}");
        if (!Answers.TryDequeue(out var answer))
        {
            return Task.FromResult(new TriggerAnswer(TriggerStatus.Ok, "OK"));
        }

        return answer is null ? Task.FromException<TriggerAnswer>(new HttpRequestException("No connection could be made.")) : Task.FromResult(answer);
    }
}
