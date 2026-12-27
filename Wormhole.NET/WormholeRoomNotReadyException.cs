namespace Wormhole;

/// <summary>
/// A room whose files are not stored on Wormhole: its upload is unfinished, or it needs a direct transfer.
/// </summary>
public sealed class WormholeRoomNotReadyException : WormholeException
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
    internal WormholeRoomNotReadyException(string roomId, Exception? innerException = null)
        : base($"The files of the room '{roomId}' are not available. The upload is unfinished, or it needs a direct transfer.", innerException)
        => RoomId = roomId;
}
