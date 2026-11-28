namespace Quartermaster.Tests;

/// <summary>
/// A clock that moves only when a test moves it.
/// </summary>
internal sealed class ManualTime(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public void Advance(TimeSpan by) => _now += by;

    public override DateTimeOffset GetUtcNow() => _now;
}
