namespace Quartermaster.Ledger;

/// <summary>What spoils a leg, in words, kept here once for the report and the LLM's tools alike.</summary>
public static class LegSpoilers
{
    extension(LegSpoiler reason)
    {
        /// <summary>The reason as the report and the tools' results say it: <c>refilled on the way</c>.</summary>
        public string Words => reason switch
        {
            LegSpoiler.RefilledOnTheWay => "refilled on the way",
            LegSpoiler.CutShort => "cut short",
            LegSpoiler.NotWatched => "not watched",
            LegSpoiler.ShipChanged => "ship changed",
            LegSpoiler.AsCrew => "flown as crew",
            LegSpoiler.Unnamed => "a stop with no name",

            // Only a value cast from a number no member has reaches here (CS8524); it throws rather than borrow a reason's words.
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Not a reason a leg is spoiled"),
        };
    }
}
