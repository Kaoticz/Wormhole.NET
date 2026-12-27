using Wormhole.Tests.Library;

namespace Wormhole.Tests.Cli;

/// <summary>
/// A client that knows a single room and records what it is asked to do.
/// </summary>
internal sealed class FakeWormholeClient : IWormholeClient
{
    /// <summary>
    /// Gets or sets the room that the client knows.
    /// </summary>
    internal WormholeRoom Room { get; set; } = TestData.CreateRoom("Ab3");

    /// <summary>
    /// Gets or sets the failure of every call, if they fail.
    /// </summary>
    internal Exception? Failure { get; set; }

    /// <summary>
    /// Gets or sets how many downloads are left.
    /// </summary>
    internal int RemainingDownloads { get; set; } = 100;

    /// <summary>
    /// Gets or sets whether the room exists.
    /// </summary>
    internal bool Exists { get; set; } = true;

    /// <summary>
    /// Gets the names of the calls so far.
    /// </summary>
    internal List<string> Calls { get; } = [];

    /// <summary>
    /// Gets the files of the last upload.
    /// </summary>
    internal IReadOnlyList<WormholeFile> UploadedFiles { get; private set; } = Array.Empty<WormholeFile>();

    /// <summary>
    /// Pretends to upload files.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <param name="lifetime">The lifetime.</param>
    /// <param name="downloadLimit">The download limit.</param>
    /// <param name="progress">Not used.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The room.</returns>
    public Task<WormholeRoom> UploadAsync(
        IReadOnlyList<WormholeFile> files,
        WormholeRoomLifetime lifetime = WormholeRoomLifetime.OneDay,
        WormholeDownloadLimit downloadLimit = WormholeDownloadLimit.Hundred,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        UploadedFiles = files;
        return AnswerAsync(nameof(UploadAsync), () => Room with { DownloadLimit = downloadLimit, ExpiresAt = Room.CreatedAt.AddSeconds((int)lifetime) });
    }

    /// <summary>
    /// Describes the room.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The description.</returns>
    public Task<WormholeRoomInfo> GetRoomInfoAsync(WormholeLink link, CancellationToken cancellationToken = default)
        => AnswerAsync(nameof(GetRoomInfoAsync), () => new WormholeRoomInfo(
            link.RoomId,
            Room.Files,
            Room.ExpiresAt,
            (int)Room.DownloadLimit,
            RemainingDownloads,
            WormholeUploadState.Uploaded));

    /// <summary>
    /// Tells whether the room exists.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The value of <see cref="Exists"/>.</returns>
    public Task<bool> ExistsAsync(WormholeLink link, CancellationToken cancellationToken = default)
        => AnswerAsync(nameof(ExistsAsync), () => Exists);

    /// <summary>
    /// Pretends to download the selected files.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="destinationDirectory">The destination folder.</param>
    /// <param name="filter">Selects files.</param>
    /// <param name="overwrite">Not used.</param>
    /// <param name="progress">Not used.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The selected files.</returns>
    public Task<IReadOnlyList<WormholeDownloadedFile>> DownloadAsync(
        WormholeLink link,
        string destinationDirectory,
        Func<WormholeRoomFile, bool>? filter = null,
        bool overwrite = false,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => AnswerAsync<IReadOnlyList<WormholeDownloadedFile>>(nameof(DownloadAsync), () => Room.Files
            .Where(x => filter is null || filter(x))
            .Select(x => new WormholeDownloadedFile(x, $"{destinationDirectory}/{x.Path}"))
            .ToArray());

    /// <summary>
    /// Changes the expiry of the room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="lifetime">The new lifetime.</param>
    /// <param name="downloadLimit">The new download limit.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The changed room.</returns>
    /// <exception cref="WormholeRoomGoneException">Thrown when the new expiry was already reached.</exception>
    public Task<WormholeRoom> UpdateExpiryAsync(
        WormholeRoom room,
        WormholeRoomLifetime? lifetime = null,
        WormholeDownloadLimit? downloadLimit = null,
        CancellationToken cancellationToken = default)
        => AnswerAsync(nameof(UpdateExpiryAsync), () =>
        {
            var used = (int)Room.DownloadLimit - RemainingDownloads;
            Room = room with
            {
                DownloadLimit = downloadLimit ?? room.DownloadLimit,
                ExpiresAt = lifetime is { } value ? room.CreatedAt.AddSeconds((int)value) : room.ExpiresAt
            };

            return (int)Room.DownloadLimit > used && Room.ExpiresAt > DateTimeOffset.UtcNow
                ? Room
                : throw new WormholeRoomGoneException(room.Link.RoomId);
        });

    /// <summary>
    /// Pretends to delete the room.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Not used.</param>
    public Task DeleteAsync(WormholeLink link, CancellationToken cancellationToken = default)
        => AnswerAsync(nameof(DeleteAsync), () => Exists = false);

    /// <summary>
    /// Records a call and answers it, or fails.
    /// </summary>
    /// <typeparam name="T">The type of the answer.</typeparam>
    /// <param name="call">The name of the call.</param>
    /// <param name="answer">Builds the answer.</param>
    /// <returns>The answer.</returns>
    private async Task<T> AnswerAsync<T>(string call, Func<T> answer)
    {
        await Task.Yield();

        lock (Calls)
            Calls.Add(call);

        return Failure is null ? answer() : throw Failure;
    }
}
