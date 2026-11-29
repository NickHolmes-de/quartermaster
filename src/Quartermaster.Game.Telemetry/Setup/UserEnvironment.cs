namespace Quartermaster.Game.Telemetry.Setup;

/// <summary>
/// The Windows user's environment variables, which a program started afterwards inherits, so that tests can
/// stand in for it.
/// </summary>
internal interface IUserEnvironment
{
    /// <summary>The variable's value for the user; null when it is not set.</summary>
    string? Get(string name);

    /// <summary>Sets the variable for the user, and tells the running programs that it changed.</summary>
    void Set(string name, string value);
}

/// <summary>
/// The user's variables in <c>HKCU\Environment</c>. Setting one broadcasts <c>WM_SETTINGCHANGE</c> with
/// <c>Environment</c>, as <c>setx</c> does, so that Explorer, and a launcher started from it afterwards, has it.
/// Setting can wait up to a second on each window that does not answer, so it runs off the dispatcher.
/// </summary>
internal sealed class WindowsUserEnvironment : IUserEnvironment
{
    public string? Get(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);

    public void Set(string name, string value) => Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
}
