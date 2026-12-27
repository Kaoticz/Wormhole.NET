namespace Wormhole.Cli.Commands;

/// <summary>
/// Finds the room a user means. Errors never repeat what was typed, since it may hold a secret key.
/// </summary>
internal static class RoomFinder
{
    /// <summary>
    /// Finds the share link of a room.
    /// </summary>
    /// <param name="history">The upload history.</param>
    /// <param name="room">The share link, or the ID of an owned room.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The share link.</returns>
    /// <exception cref="CliException">Thrown when the text is neither, or the room is not in the history.</exception>
    internal static async Task<WormholeLink> FindLinkAsync(IWormholeUploadHistory history, string room, CancellationToken cancellationToken)
        => WormholeLink.TryParse(room, null, out var link)
            ? link
            : (await FindOwnedRoomAsync(history, room, cancellationToken)).Link;

    /// <summary>
    /// Finds an owned room.
    /// </summary>
    /// <param name="history">The upload history.</param>
    /// <param name="room">The share link or ID of the room.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The owned room.</returns>
    /// <exception cref="CliException">Thrown when the text is neither, or the room is not in the history.</exception>
    internal static async Task<WormholeRoom> FindOwnedRoomAsync(IWormholeUploadHistory history, string room, CancellationToken cancellationToken)
    {
        var roomId = WormholeLink.TryParse(room, null, out var link) ? link.RoomId : room;

        if (!roomId.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_') || roomId.Length is 0)
        {
            throw new CliException(
                ExitCode.InvalidArguments,
                "The room is neither a share link nor a room ID. Put share links in quotes, and include the part after '#'.");
        }

        return await history.FindAsync(roomId, cancellationToken)
            ?? throw new CliException(ExitCode.NotPermitted, $"The room '{roomId}' is not in the upload history. It may have expired.");
    }
}
