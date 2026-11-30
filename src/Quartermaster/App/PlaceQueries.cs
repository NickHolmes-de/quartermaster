using Quartermaster.Places;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The store of places as the LLM's tools (docs/voice.md "The Places as Tools"): each query reads the store loaded now,
/// and returns only the allow-list's records (DATA-13), every name cleaned and cut at 64 characters, every distance
/// rounded as it is to be spoken, and at most three places. Where the player is comes from what the game shows, the
/// stop of <c>CurrentTrip</c> mapped through the store's entity names (docs/locations.md "Where the Player Is"), never
/// from the LLM. The name the player said is used for the match alone, and is never in a result.
/// </summary>
/// <param name="index">The store's queries now, or null while there is no store.</param>
/// <param name="stale">Whether the store is from another build of the game than the one running.</param>
/// <param name="stop">The stop the player is at, as the ledger names it: the entity name of the last jump's destination.</param>
internal sealed class PlaceQueries(Func<PlaceIndex?> index, Func<bool> stale, Func<string?> stop) : IPlaceQueries
{
    public const string NoSuchPlaceNote = "no such place";
    public const string NotKnownNote = "where you are is not known";
    public const string NoneInSystemNote = "none in this system";
    public const string OlderPatchNote = "from an older patch";
    public const string NoPlaceDataNote = "no place data";
    public const string OfferedHereNote = "offered where you are";

    public WhereIsResult WhereIs(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (index() is not { } places)
        {
            return new WhereIsResult(null, [], [NoPlaceDataNote]);
        }

        var here = places.ForEntity(stop());
        var found = places.Find(place);
        var results = found.Take(LlmAllowList.MostPlaces).Select(p => Result(places, here, p)).ToList();
        return new WhereIsResult(here is null ? null : SpokenText.Name(here.Name), results, Notes(found.Count == 0 ? NoSuchPlaceNote : null));
    }

    public NearestServiceResult NearestService(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (index() is not { } places)
        {
            return new NearestServiceResult(service, null, [], [NoPlaceDataNote]);
        }

        if (places.ForEntity(stop()) is not { Position: not null } here)
        {
            return new NearestServiceResult(service, null, [], Notes(NotKnownNote));
        }

        var nearest = places.Nearest(here, service);
        var offeredHere = here.Services.Contains(service, StringComparer.Ordinal);
        return new NearestServiceResult(
            service,
            SpokenText.Name(here.Name),
            [.. nearest.Select(Result)],
            Notes(offeredHere ? OfferedHereNote : null, nearest.Count == 0 && !offeredHere ? NoneInSystemNote : null));
    }

    /// <summary>A place's kind in words, as it is spoken.</summary>
    internal static string KindName(PlaceKind kind) => kind switch
    {
        PlaceKind.JumpPoint => "jump point",
        PlaceKind.PointOfInterest => "point of interest",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private static PlaceResult Result(PlaceIndex places, Place? here, Place place)
    {
        if (here is not null && here != place && places.Between(here, place) is { } nearby)
        {
            return Result(nearby);
        }

        var description = places.Describe(place);
        return Result(description, null, null);
    }

    private static PlaceResult Result(NearbyPlace nearby) =>
        Result(nearby.Description, nearby.Distance, nearby.SharedBody is { } body ? SpokenText.Name(body.Name) : null);

    private static PlaceResult Result(PlaceDescription description, string? distance, string? alsoAt) => new(
        SpokenText.Name(description.Place.Name),
        KindName(description.Place.Kind),
        description.On is { } on ? SpokenText.Name(on.Name) : null,
        description.System is { } system ? SpokenText.Name(system.Name) : null,
        description.Services,
        distance,
        alsoAt);

    /// <summary>The notes given, and "from an older patch" while the store is stale; null with none.</summary>
    private List<string>? Notes(params string?[] notes)
    {
        List<string> all = [.. notes.OfType<string>()];
        if (stale())
        {
            all.Add(OlderPatchNote);
        }

        return all.Count == 0 ? null : all;
    }
}
