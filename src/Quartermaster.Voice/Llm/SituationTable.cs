namespace Quartermaster.Voice.Llm;

/// <summary>The situation's fixed words, the only text of it that is sent.</summary>
public static class SituationTable
{
    /// <summary>How the situation's sentence starts.</summary>
    public const string Start = "Now: ";

    /// <summary>Each situation's words.</summary>
    public static IReadOnlyDictionary<Situation, string> Words { get; } = new Dictionary<Situation, string>
    {
        [Situation.UnderFire] = "under fire",
        [Situation.JustDied] = "just died",
        [Situation.FuelLow] = "fuel low",
        [Situation.JustPaid] = "just paid",
        [Situation.InPort] = "in port",
        [Situation.InFlight] = "in flight",
        [Situation.OnFoot] = "on foot",
    };
}
