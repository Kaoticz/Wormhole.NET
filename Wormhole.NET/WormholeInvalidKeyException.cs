namespace Wormhole;

/// <summary>
/// A secret key or writer token that Wormhole refused.
/// </summary>
public sealed class WormholeInvalidKeyException : WormholeException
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
    internal WormholeInvalidKeyException(string roomId, Exception? innerException = null)
        : base($"The key for the room '{roomId}' is wrong.", innerException)
        => RoomId = roomId;
}
