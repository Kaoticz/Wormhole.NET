namespace Wormhole.Cli;

/// <summary>
/// Decides where the upload history is kept.
/// </summary>
internal static class HistoryLocation
{
    private const string _directoryName = "wormhole-net";
    private const string _fileName = "history.json";

    /// <summary>
    /// Finds the path of the history file.
    /// </summary>
    /// <returns>The state folder of the user on Linux, or their application data folder elsewhere.</returns>
    internal static string GetFilePath()
        => Path.Join(
            OperatingSystem.IsLinux()
                ? GetStateDirectory(
                    Environment.GetEnvironmentVariable("XDG_STATE_HOME"),
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            _directoryName,
            _fileName);

    /// <summary>
    /// Finds the state folder as described by the XDG specification, which ignores relative paths.
    /// </summary>
    /// <param name="stateHome">The value of <c>XDG_STATE_HOME</c>, if it is set.</param>
    /// <param name="userDirectory">The home folder of the user.</param>
    /// <returns>The state folder.</returns>
    internal static string GetStateDirectory(string? stateHome, string userDirectory)
        => stateHome is not null && Path.IsPathRooted(stateHome)
            ? stateHome
            : Path.Join(userDirectory, ".local", "state");
}
