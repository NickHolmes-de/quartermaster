namespace Quartermaster;

/// <summary>
/// Builds the greeting the program prints, so that the text can be tested apart from the console.
/// </summary>
public static class Greeter
{
    /// <summary>
    /// Returns a greeting for <paramref name="name"/>, or for the world when the name is blank.
    /// </summary>
    public static string Greet(string? name)
    {
        var who = string.IsNullOrWhiteSpace(name) ? "world" : name.Trim();
        return $"Hello, {who}!";
    }
}
