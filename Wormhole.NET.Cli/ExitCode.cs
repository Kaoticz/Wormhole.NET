namespace Wormhole.Cli;

/// <summary>
/// The numbers the command returns to the shell.
/// </summary>
internal static class ExitCode
{
    /// <summary>
    /// The command worked.
    /// </summary>
    internal const int Success = 0;

    /// <summary>
    /// Something unexpected happened, or the network failed.
    /// </summary>
    internal const int Failure = 1;

    /// <summary>
    /// The arguments are invalid.
    /// </summary>
    internal const int InvalidArguments = 2;

    /// <summary>
    /// The room does not exist anymore.
    /// </summary>
    internal const int RoomGone = 3;

    /// <summary>
    /// The key is wrong, or the room is not an owned one.
    /// </summary>
    internal const int NotPermitted = 4;

    /// <summary>
    /// The files are too large, or not stored on Wormhole.
    /// </summary>
    internal const int NeedsDirectTransfer = 5;
}
