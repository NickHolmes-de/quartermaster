using Quartermaster.Places;

namespace Quartermaster.App;

/// <summary>
/// A place's kind as the <c>places</c> view names it, in snake case (docs/crew-member-query.md "The Views").
/// </summary>
internal static class PlaceKindNames
{
    extension(PlaceKind kind)
    {
        /// <summary>The kind as the view names it, in snake case: <c>point_of_interest</c>.</summary>
        public string ToolKind => ToolKinds[(int)kind];
    }

    /// <summary>The kind <paramref name="word"/> names, as <c>ToolKind</c> gives it; a place for a word it doesn't give.</summary>
    public static PlaceKind FromToolKind(string word) => Array.IndexOf(ToolKinds, word) is var index and >= 0 ? (PlaceKind)index : PlaceKind.Place;

    /// <summary>Each kind's name, by the kind's value, made once so that no name is made to compare.</summary>
    private static readonly string[] ToolKinds = [.. Enum.GetValues<PlaceKind>().Select(kind => kind switch
    {
        PlaceKind.JumpPoint => "jump_point",
        PlaceKind.PointOfInterest => "point_of_interest",
        _ => kind.ToString().ToLowerInvariant(),
    })];
}
