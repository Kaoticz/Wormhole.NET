namespace Wormhole;

/// <summary>
/// Creates, reads, changes and deletes rooms on Wormhole.
/// </summary>
public interface IWormholeClient
{
    /// <summary>
    /// Uploads files to a new room. If the upload fails or is cancelled, the room is deleted.
    /// </summary>
    /// <param name="files">The files, whose room paths must be different.</param>
    /// <param name="lifetime">How long the room lasts, counted from its creation.</param>
    /// <param name="downloadLimit">How many downloads the room allows in total.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>The room, including its share link and writer token.</returns>
    /// <exception cref="ArgumentException">Thrown when there are no files, or two of them share a room path.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="files"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the lifetime or download limit is not a defined value.</exception>
    /// <exception cref="IOException">Thrown when a file cannot be read, or changes during the upload.</exception>
    /// <exception cref="WormholeUploadTooLargeException">Thrown when the files are over the size that Wormhole stores.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or refuses the upload.</exception>
    Task<WormholeRoom> UploadAsync(
        IReadOnlyList<WormholeFile> files,
        WormholeRoomLifetime lifetime = WormholeRoomLifetime.OneDay,
        WormholeDownloadLimit downloadLimit = WormholeDownloadLimit.Hundred,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the files and expiry of a room. This does not use up a download.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>What the link reveals about the room.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="WormholeRoomGoneException">Thrown when the room does not exist.</exception>
    /// <exception cref="WormholeInvalidKeyException">Thrown when the secret key is wrong.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or sends an unexpected response.</exception>
    Task<WormholeRoomInfo> GetRoomInfoAsync(WormholeLink link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a room still exists. The secret key is not checked.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the room exists.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or sends an unexpected response.</exception>
    Task<bool> ExistsAsync(WormholeLink link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads files from a room. This uses up one download, however many files are selected, unless none are.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="destinationDirectory">The folder that receives the files. It is created if needed.</param>
    /// <param name="filter">Selects files, or <see langword="null"/> to select them all.</param>
    /// <param name="overwrite">Whether to replace files that already exist.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the download. Files already finished are kept.</param>
    /// <returns>The saved files, in the order of the room.</returns>
    /// <exception cref="ArgumentException">Thrown when the folder is empty text.</exception>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">Thrown when a file already exists or cannot be written.</exception>
    /// <exception cref="WormholeRoomGoneException">Thrown when the room does not exist.</exception>
    /// <exception cref="WormholeInvalidKeyException">Thrown when the secret key is wrong.</exception>
    /// <exception cref="WormholeRoomNotReadyException">Thrown when the files are not stored on Wormhole.</exception>
    /// <exception cref="WormholeException">Thrown when a file name is unsafe, contents are damaged or the transfer fails.</exception>
    Task<IReadOnlyList<WormholeDownloadedFile>> DownloadAsync(
        WormholeLink link,
        string destinationDirectory,
        Func<WormholeRoomFile, bool>? filter = null,
        bool overwrite = false,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the expiry of an owned room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="lifetime">The new lifetime, counted from the room's creation, or <see langword="null"/> to leave it unchanged.</param>
    /// <param name="downloadLimit">The new download limit, or <see langword="null"/> to leave it unchanged.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The room with its new expiry.</returns>
    /// <exception cref="ArgumentException">Thrown when there is nothing to change.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="room"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the lifetime or download limit is not a defined value.</exception>
    /// <exception cref="WormholeRoomGoneException">Thrown when the room does not exist, or the new expiry ended it.</exception>
    /// <exception cref="WormholeInvalidKeyException">Thrown when the writer token is wrong.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or sends an unexpected response.</exception>
    Task<WormholeRoom> UpdateExpiryAsync(
        WormholeRoom room,
        WormholeRoomLifetime? lifetime = null,
        WormholeDownloadLimit? downloadLimit = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a room for everyone.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="WormholeRoomGoneException">Thrown when the room does not exist.</exception>
    /// <exception cref="WormholeInvalidKeyException">Thrown when the secret key is wrong.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or sends an unexpected response.</exception>
    Task DeleteAsync(WormholeLink link, CancellationToken cancellationToken = default);
}
