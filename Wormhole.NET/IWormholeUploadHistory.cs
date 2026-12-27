namespace Wormhole;

/// <summary>
/// The uploader's local list of owned rooms. It is the only way to recover a lost share link.
/// </summary>
/// <remarks>
/// It is optional: <see cref="IWormholeClient"/> never uses it by itself.
/// </remarks>
public interface IWormholeUploadHistory
{
    /// <summary>
    /// Adds a room, or replaces the one with the same ID.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="room"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">Thrown when the history cannot be read or written.</exception>
    /// <exception cref="WormholeException">Thrown when the history is damaged.</exception>
    Task SaveAsync(WormholeRoom room, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a room whose lifetime has not ended.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The room, or <see langword="null"/> when it is not in the history.</returns>
    /// <exception cref="ArgumentException">Thrown when the ID is empty.</exception>
    /// <exception cref="IOException">Thrown when the history cannot be read or written.</exception>
    /// <exception cref="WormholeException">Thrown when the history is damaged.</exception>
    Task<WormholeRoom?> FindAsync(string roomId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the rooms whose lifetime has not ended. Some may have been deleted or run out of downloads.
    /// </summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The rooms, oldest first.</returns>
    /// <exception cref="IOException">Thrown when the history cannot be read or written.</exception>
    /// <exception cref="WormholeException">Thrown when the history is damaged.</exception>
    Task<IReadOnlyList<WormholeRoom>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a room, if it is in the history. The room itself is not deleted.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="ArgumentException">Thrown when the ID is empty.</exception>
    /// <exception cref="IOException">Thrown when the history cannot be read or written.</exception>
    /// <exception cref="WormholeException">Thrown when the history is damaged.</exception>
    Task RemoveAsync(string roomId, CancellationToken cancellationToken = default);
}
