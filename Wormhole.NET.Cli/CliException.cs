namespace Wormhole.Cli;

/// <summary>
/// A failure found by the command line itself, with the exit code that describes it.
/// </summary>
/// <param name="exitCode">The exit code.</param>
/// <param name="message">The error message.</param>
internal sealed class CliException(int exitCode, string message) : Exception(message)
{
    /// <summary>
    /// Gets the exit code.
    /// </summary>
    internal int ExitCode { get; } = exitCode;
}
