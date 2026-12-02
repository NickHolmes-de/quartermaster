using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Llm;
using Quartermaster.Text;

namespace Quartermaster.App;

/// <summary>
/// The store of places as the LLM's tools (docs/voice.md "The Places as Tools"): each query reads the store loaded now,
/// and returns only the allow-list's records (DATA-13), every name a <see cref="GameName"/>, every distance rounded as
/// it is to be spoken, and every place found, which the allow-list caps (<see cref="LlmAllowList.Bounded{T}"/>). Where
/// the player is comes from what the game shows, the route's start or the stop that <c>CurrentTrip</c> keeps, as
/// <see cref="PlaceIndex.PlayerAt"/> resolves them (docs/locations.md "Where the Player Is"), never from the LLM. The
/// name the player said is used for the match alone, and is never in a result.
/// </summary>
/// <param name="index">The store's queries now, or null while there is no store.</param>
/// <param name="stale">Whether the store is from another build of the game than the one running.</param>
/// <param name="trip">What the game shows now: the route's start, the stop, the target and the jurisdiction last entered.</param>
internal sealed class PlaceQueries(Func<PlaceIndex?> index, Func<bool> stale, Func<TripNow> trip) : IPlaceQueries
{
    public const string NoSuchPlaceNote = "no such place";
    public const string NotKnownNote = "where you are is not known";
    public const string NoneInSystemNote = "none in this system";
    public const string OlderPatchNote = "from an older patch";
    public const string NoPlaceDataNote = "no place data";
    public const string OfferedHereNote = "offered where you are";
    public const string OfferedThereNote = "offered there";
    public const string DifferentSystemsNote = "in different systems";

    public WhereIsResult WhereIs(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (index() is not { } places)
        {
            return new WhereIsResult(null, [], [NoPlaceDataNote]);
        }

        var here = Here(places);
        var found = places.Find(place);
        var results = found.Select(p => Result(places, here, p)).ToList();

        // The first place, the best match, gives its own description, so that the answer has one clause of colour at most.
        if (results.Count > 0 && Description(found[0]) is { } description)
        {
            results[0] = results[0] with { Description = description };
        }

        return new WhereIsResult(here is null ? null : GameName.Of(here.Name), results, Notes(found.Count == 0 ? NoSuchPlaceNote : null));
    }

    public NearestResult Nearest(IReadOnlyList<string> services, string? kind, string? near = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var empty = new NearestResult(services, kind, null, [], null);
        if (index() is not { } places)
        {
            return empty with { Notes = [NoPlaceDataNote] };
        }

        if (near is not null)
        {
            // A place named to search around: the best match, whatever the player's place.
            if (places.Find(near) is not [var named, ..])
            {
                return empty with { Notes = Notes(NoSuchPlaceNote) };
            }

            var around = Result(places.Describe(named), null, null);
            return Nearest(places, named, services, kind, OfferedThereNote) with { NearPlace = around };
        }

        if (Here(places) is not { Position: not null } here)
        {
            return empty with { Notes = Notes(NotKnownNote) };
        }

        return Nearest(places, here, services, kind, OfferedHereNote) with { PlayerAt = GameName.Of(here.Name) };
    }

    public WhereAmIResult WhereAmI()
    {
        // The jurisdiction is given whatever the store holds, cleaned and cut as every name from the game.
        var entered = trip().Jurisdiction is { } name && GameName.Of(name) is { Text.Length: > 0 } clean ? clean : null;
        if (index() is not { } places)
        {
            return new WhereAmIResult(null, entered, [NoPlaceDataNote]);
        }

        if (Here(places) is not { } here)
        {
            return new WhereAmIResult(null, entered, Notes(NotKnownNote));
        }

        var result = Result(places.Describe(here), null, null) with { Description = Description(here) };
        return new WhereAmIResult(result, entered, Notes());
    }

    public PlacesAtResult PlacesAt(string body, string? kind, string? service)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (index() is not { } places)
        {
            return new PlacesAtResult(null, kind, service, [], null, [NoPlaceDataNote]);
        }

        if (places.Find(body) is not [var named, ..])
        {
            return new PlacesAtResult(null, kind, service, [], null, Notes(NoSuchPlaceNote));
        }

        var under = places.Under(named, PlaceKind.FromTool(kind), service);
        var shown = under.Select(p =>
        {
            var parent = places.Get(p.Parent);
            return new PlaceUnderResult(GameName.Of(p.Name), p.Kind.Words, parent is null || parent == named ? null : GameName.Of(parent.Name));
        });
        return new PlacesAtResult(Result(places.Describe(named), null, null), kind, service, [.. shown], null, Notes(), Figures.Count(under.Count));
    }

    public DistanceResult Distance(string? first, string second)
    {
        ArgumentNullException.ThrowIfNull(second);
        if (index() is not { } places)
        {
            return new DistanceResult(null, null, null, null, [NoPlaceDataNote]);
        }

        var tos = places.Find(second);
        IReadOnlyList<Place> froms;
        if (first is not null)
        {
            froms = places.Find(first);
        }
        else if (Here(places) is { Position: not null } here)
        {
            // From left out: from where the player is, as the game shows it, never a name the LLM gave (#323).
            froms = [here];
        }
        else
        {
            return new DistanceResult(null, tos.Count == 0 ? null : Result(places.Describe(tos[0]), null, null), null, null, Notes(NotKnownNote));
        }

        if (froms.Count == 0 || tos.Count == 0)
        {
            return new DistanceResult(
                froms.Count == 0 ? null : Result(places.Describe(froms[0]), null, null),
                tos.Count == 0 ? null : Result(places.Describe(tos[0]), null, null),
                null,
                null,
                Notes(NoSuchPlaceNote));
        }

        // The best-ranked pair in one system, so that a name two systems share means the one beside the other place.
        (Place From, Place To)? together = froms.SelectMany(a => tos.Select(b => (From: a, To: b)))
            .Where(p => places.SystemOf(p.From) is { } system && places.SystemOf(p.To) == system)
            .Select(p => ((Place From, Place To)?)p)
            .FirstOrDefault();
        var sameSystem = together is not null;
        var pair = together ?? (froms[0], tos[0]);

        var between = places.Between(pair.From, pair.To);
        return new DistanceResult(
            Result(places.Describe(pair.From), null, null),
            Result(places.Describe(pair.To), null, null),
            between?.Proximity is Away(var metres) ? Figures.Kilometres(metres) : null,
            between?.Proximity is AlsoAt(var body) ? GameName.Of(body.Name) : null,
            Notes(sameSystem ? null : DifferentSystemsNote));
    }

    /// <summary>
    /// Where the player is, the one place every tool reads: the trip's names now, resolved by the rules of
    /// docs/locations.md "Where the Player Is"; null when it is not known.
    /// </summary>
    private Place? Here(PlaceIndex places)
    {
        var now = trip();
        return places.PlayerAt(now.Start, now.Stop, now.Target);
    }

    /// <summary>
    /// The places nearest <paramref name="from"/> of the kind given that offer every service given, with the note
    /// <paramref name="offeredNote"/> when <paramref name="from"/> is such a place itself, and "none in this system" only
    /// when it isn't. A place with no position has none near it.
    /// </summary>
    private NearestResult Nearest(PlaceIndex places, Place from, IReadOnlyList<string> services, string? kind, string offeredNote)
    {
        var placeKind = PlaceKind.FromTool(kind);
        var nearest = places.Nearest(from, services, placeKind);
        var offered = PlaceIndex.Matches(from, services, placeKind);
        return new NearestResult(
            services,
            kind,
            null,
            [.. nearest.Select(Result)],
            Notes(offered ? offeredNote : null, nearest.Count == 0 && !offered ? NoneInSystemNote : null));
    }

    /// <summary>
    /// A place's description as it is sent: cleaned of GAME-13's characters again and cut at <see cref="GameText.LongestDescription"/> characters, though the
    /// store keeps it so, since a store is a file any program could have written; then without each sentence that holds
    /// a digit, so that the answer has no figure from it to say, which the prompt alone did not stop (#326). Null when
    /// nothing is left.
    /// </summary>
    internal static string? Description(Place place)
    {
        if (place.Description is not { } text)
        {
            return null;
        }

        var kept = Sentence.Split(GameText.Clean(text, GameText.LongestDescription)).Where(s => !s.Any(char.IsAsciiDigit));
        var sent = string.Join(" ", kept);
        return sent.Length == 0 ? null : sent;
    }

    private static PlaceResult Result(PlaceIndex places, Place? here, Place place)
    {
        if (here is not null && here != place && places.Between(here, place) is { } nearby)
        {
            return Result(nearby);
        }

        var description = places.Describe(place);
        return Result(description, null, null);
    }

    private static PlaceResult Result(NearbyPlace nearby) => nearby.Proximity switch
    {
        Away(var metres) => Result(nearby.Description, Figures.Kilometres(metres), null),
        AlsoAt(var body) => Result(nearby.Description, null, GameName.Of(body.Name)),
    };

    private static PlaceResult Result(PlaceDescription description, string? distance, GameName? alsoAt) => new(
        GameName.Of(description.Place.Name),
        description.Place.Kind.Words,
        description.On is { } on ? GameName.Of(on.Name) : null,
        description.System is { } system ? GameName.Of(system.Name) : null,
        description.Services,
        distance,
        alsoAt);

    /// <summary>The notes given, and "from an older patch" while the store is stale; null with none.</summary>
    private List<string>? Notes(params ReadOnlySpan<string?> notes)
    {
        List<string> all = [];
        foreach (var note in notes)
        {
            if (note is not null)
            {
                all.Add(note);
            }
        }

        if (stale())
        {
            all.Add(OlderPatchNote);
        }

        return all.Count == 0 ? null : all;
    }
}

/// <summary>
/// A place's kind as the LLM's tools name it (docs/voice.md "The Places as Tools"): in snake case for a tool's enum,
/// and in words as it is spoken.
/// </summary>
internal static class PlaceKindNames
{
    extension(PlaceKind)
    {
        /// <summary>The place kind a tool's kind names (<c>jump_point</c> is <see cref="PlaceKind.JumpPoint"/>); null for none or one it doesn't.</summary>
        public static PlaceKind? FromTool(string? kind)
        {
            if (kind is null)
            {
                return null;
            }

            for (var i = 0; i < ToolKinds.Length; i++)
            {
                if (ToolKinds[i] == kind)
                {
                    return (PlaceKind)i;
                }
            }

            return null;
        }
    }

    extension(PlaceKind kind)
    {
        /// <summary>The kind as the tool's enum names it, in snake case: <c>point_of_interest</c>.</summary>
        public string ToolKind => ToolKinds[(int)kind];

        /// <summary>The kind in words, as it is spoken: <c>point of interest</c>.</summary>
        public string Words => SpokenKinds[(int)kind];
    }

    /// <summary>Each kind's tool name, by the kind's value, made once so that no name is made to compare.</summary>
    private static readonly string[] ToolKinds = [.. Enum.GetValues<PlaceKind>().Select(kind => kind switch
    {
        PlaceKind.JumpPoint => "jump_point",
        PlaceKind.PointOfInterest => "point_of_interest",
        _ => kind.ToString().ToLowerInvariant(),
    })];

    /// <summary>Each kind in words, by the kind's value.</summary>
    private static readonly string[] SpokenKinds = [.. Enum.GetValues<PlaceKind>().Select(kind => kind switch
    {
        PlaceKind.JumpPoint => "jump point",
        PlaceKind.PointOfInterest => "point of interest",
        _ => kind.ToString().ToLowerInvariant(),
    })];
}