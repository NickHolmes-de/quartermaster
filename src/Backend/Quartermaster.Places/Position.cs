namespace Quartermaster.Places;

/// <summary>
/// A position in metres within a system.
/// </summary>
public readonly record struct Position(double X, double Y, double Z)
{
    /// <summary>
    /// The straight-line distance to <paramref name="other"/>, in metres.
    /// </summary>
    public double DistanceTo(Position other)
    {
        var (x, y, z) = (X - other.X, Y - other.Y, Z - other.Z);
        return Math.Sqrt((x * x) + (y * y) + (z * z));
    }
}
