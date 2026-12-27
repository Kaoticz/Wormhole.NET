namespace Wormhole;

/// <summary>
/// A room that expired, was deleted, ran out of downloads or never existed.
/// </summary>
public sealed class WormholeRoomGoneException : WormholeException
{
    /// <summary>
    /// Gets the ID of the room.
    /// </summary>
    public string RoomId { get; }

    /// <summary>
    /// Initializes the exception.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="innerException">The original failure, if there is one.</param>
    internal WormholeRoomGoneException(string roomId, Exception? innerException = null)
        : base($"The room '{roomId}' does not exist. It may have expired, been deleted or run out of downloads.", innerException)
        => RoomId = roomId;
}
