namespace Quartermaster.Places;

/// <summary>The place is <paramref name="Metres"/> away in a straight line, and on or around no body the other shares.</summary>
public sealed record Away(double Metres);

/// <summary>Both places are on or around <paramref name="Body"/>, so no distance is given, since it turns with the body.</summary>
public sealed record AlsoAt(Place Body);

/// <summary>How far a place is from another: a distance, or the body both are on or around instead.</summary>
public union Proximity(Away, AlsoAt);
