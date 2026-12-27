using Wormhole.Cryptography;
using Wormhole.Protocol;
using Wormhole.Torrents;

namespace Wormhole;

/// <summary>
/// Creates, reads, changes and deletes rooms on Wormhole over HTTP.
/// </summary>
public sealed class WormholeClient : IWormholeClient
{
    private static readonly TimeSpan _firstRetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly WormholeApi _api;
    private readonly PieceStorage _storage;
    private readonly RetryPolicy _retryPolicy;

    /// <summary>
    /// Initializes the client with the HTTP client used for every request.
    /// </summary>
    /// <param name="httpClient">
    /// The HTTP client, owned and disposed by the caller. Its timeout applies to each request, and a request can carry
    /// about 5 MB, or 8 MB in very large rooms.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    public WormholeClient(HttpClient httpClient) : this(httpClient, _firstRetryDelay)
    {
    }

    /// <summary>
    /// Initializes the client with a custom wait between attempts.
    /// </summary>
    /// <param name="httpClient">The HTTP client, owned and disposed by the caller.</param>
    /// <param name="firstRetryDelay">How long to wait before repeating a failed request for the first time.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    internal WormholeClient(HttpClient httpClient, TimeSpan firstRetryDelay)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _retryPolicy = new RetryPolicy(firstRetryDelay);
        _api = new WormholeApi(httpClient, _retryPolicy);
        _storage = new PieceStorage(httpClient);
    }

    /// <inheritdoc />
    public async Task<WormholeRoomInfo> GetRoomInfoAsync(WormholeLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var keys = await GetKeysAsync(link, cancellationToken);
        var room = await _api.GetRoomAsync(link.RoomId, keys.ReaderToken, cancellationToken);
        var files = ReadTorrent(room, keys)?.Files ?? Array.Empty<TorrentFile>();

        return new WormholeRoomInfo(
            link.RoomId,
            files
                .Select(ToRoomFile)
                .ToArray(),
            DateTimeOffset.FromUnixTimeMilliseconds(room.ExpiresAtTimestampMs),
            room.MaxDownloads,
            room.RemainingDownloads,
            ParseUploadState(room.CloudState));
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(WormholeLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        try
        {
            await _api.GetSaltAsync(link.RoomId, cancellationToken);
            return true;
        }
        catch (WormholeRoomGoneException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WormholeDownloadedFile>> DownloadAsync(
        WormholeLink link,
        string destinationDirectory,
        Func<WormholeRoomFile, bool>? filter = null,
        bool overwrite = false,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var keys = await GetKeysAsync(link, cancellationToken);
        var room = await _api.GetRoomAsync(link.RoomId, keys.ReaderToken, cancellationToken);
        var torrent = ReadTorrent(room, keys);

        if (torrent is null || ParseUploadState(room.CloudState) is not WormholeUploadState.Uploaded)
            throw new WormholeRoomNotReadyException(link.RoomId);

        // Unsafe names and existing files are found first, because the authorization uses up a download.
        var plan = PlanDownload(torrent, Path.GetFullPath(destinationDirectory), filter, overwrite);

        if (plan.Count is 0)
            return Array.Empty<WormholeDownloadedFile>();

        Directory.CreateDirectory(destinationDirectory);

        var authorization = await _api.AuthorizeDownloadAsync(link.RoomId, keys.ReaderToken, cancellationToken);
        var reporter = new ProgressReporter(progress, WormholeTransferStage.Downloading, plan.Sum(x => x.Source.EncryptedLength));

        for (var index = 0; index < plan.Count;)
        {
            // Files stored next to each other are read as one stream, so small files don't need a request each.
            var count = CountAdjacentFiles(plan, index);

            await using var contents = new RoomContentStream(
                _storage,
                _retryPolicy,
                authorization,
                link.RoomId,
                torrent.Layout,
                plan[index].Source.Offset,
                plan[index + count - 1].Source.End);

            foreach (var (source, file) in plan.Skip(index).Take(count))
                await SaveFileAsync(contents, source, file.LocalPath, keys, overwrite, reporter, cancellationToken);

            index += count;
        }

        return plan
            .Select(x => x.File)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task DeleteAsync(WormholeLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var keys = await GetKeysAsync(link, cancellationToken);
        await _api.DeleteRoomAsync(link.RoomId, keys.ReaderToken, cancellationToken);
    }

    /// <summary>
    /// Decrypts and reads the file list of a room.
    /// </summary>
    /// <param name="room">The state of the room.</param>
    /// <param name="keys">The keys of the room.</param>
    /// <returns>The file list, or <see langword="null"/> when the uploader has not sent it yet.</returns>
    /// <exception cref="WormholeProtocolException">Thrown when the file list is malformed.</exception>
    private static RoomTorrent? ReadTorrent(RoomResponse room, RoomKeys keys)
        => room.EncryptedTorrentFile is null
            ? null
            : RoomTorrent.Read(FileListCipher.Decrypt(room.EncryptedTorrentFile, keys.FileListKey));

    /// <summary>
    /// Describes a file to the caller.
    /// </summary>
    /// <param name="file">The file as listed in the torrent.</param>
    /// <returns>The file, with its original size.</returns>
    private static WormholeRoomFile ToRoomFile(TorrentFile file)
        => new(file.Path, ContentCipher.GetDecryptedSize(file.EncryptedLength));

    /// <summary>
    /// Reads the upload state sent by Wormhole.
    /// </summary>
    /// <param name="cloudState">The text of the state.</param>
    /// <returns>The state.</returns>
    /// <exception cref="WormholeProtocolException">Thrown when the state is unknown.</exception>
    private static WormholeUploadState ParseUploadState(string cloudState)
        => cloudState switch
        {
            "not-started" => WormholeUploadState.NotStarted,
            "uploading" => WormholeUploadState.Uploading,
            "uploaded" => WormholeUploadState.Uploaded,
            "upload-failed" => WormholeUploadState.Failed,
            "sender-left" => WormholeUploadState.SenderLeft,
            _ => throw new WormholeProtocolException("Wormhole sent an unknown upload state.")
        };

    /// <summary>
    /// Decides where each selected file is saved.
    /// </summary>
    /// <param name="torrent">The file list of the room.</param>
    /// <param name="directory">The full path of the destination folder.</param>
    /// <param name="filter">Selects files, or <see langword="null"/> to select them all.</param>
    /// <param name="overwrite">Whether existing files may be replaced.</param>
    /// <returns>The selected files, in the order of the room.</returns>
    /// <exception cref="IOException">Thrown when a file already exists.</exception>
    /// <exception cref="WormholeException">Thrown when a file name is unsafe.</exception>
    private static List<(TorrentFile Source, WormholeDownloadedFile File)> PlanDownload(
        RoomTorrent torrent,
        string directory,
        Func<WormholeRoomFile, bool>? filter,
        bool overwrite)
    {
        var plan = new List<(TorrentFile Source, WormholeDownloadedFile File)>();
        var usedPaths = new HashSet<string>(RoomPath.LocalComparer);

        foreach (var source in torrent.Files)
        {
            var file = ToRoomFile(source);

            if (filter is not null && !filter(file))
                continue;

            // The website accepts repeated names, so later ones get a number like in a browser.
            var path = RoomPath.Resolve(directory, file.Path);
            var uniquePath = path;

            for (var number = 1; !usedPaths.Add(uniquePath); number++)
                uniquePath = Path.Join(Path.GetDirectoryName(path), $"{Path.GetFileNameWithoutExtension(path)} ({number}){Path.GetExtension(path)}");

            if (Directory.Exists(uniquePath) || (!overwrite && File.Exists(uniquePath)))
                throw new IOException($"The file '{uniquePath}' already exists.");

            plan.Add((source, new WormholeDownloadedFile(file, uniquePath)));
        }

        return plan;
    }

    /// <summary>
    /// Counts the selected files that are stored one after the other.
    /// </summary>
    /// <param name="plan">The selected files.</param>
    /// <param name="start">The position of the first one.</param>
    /// <returns>How many files follow each other, including the first.</returns>
    private static int CountAdjacentFiles(List<(TorrentFile Source, WormholeDownloadedFile File)> plan, int start)
    {
        var count = 1;

        while (start + count < plan.Count && plan[start + count].Source.Offset == plan[start + count - 1].Source.End)
            count++;

        return count;
    }

    /// <summary>
    /// Decrypts a file into a temporary one, which takes the final name only once it is complete.
    /// </summary>
    /// <param name="contents">The stream positioned at the start of the encrypted file.</param>
    /// <param name="source">The file as listed in the torrent.</param>
    /// <param name="localPath">The final path.</param>
    /// <param name="keys">The keys of the room.</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <param name="reporter">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    /// <exception cref="WormholeException">Thrown when the contents are damaged or the transfer fails.</exception>
    private static async Task SaveFileAsync(
        RoomContentStream contents,
        TorrentFile source,
        string localPath,
        RoomKeys keys,
        bool overwrite,
        ProgressReporter reporter,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(localPath) ?? throw new IOException("The file has no folder.");
        var temporaryPath = Path.Join(directory, $".{Guid.NewGuid():N}.part");
        Directory.CreateDirectory(directory);

        try
        {
            await using (var destination = new FileStream(
                temporaryPath,
                new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous }))
            {
                await ContentCipher.DecryptAsync(contents, source.EncryptedLength, keys.SecretKey, destination, reporter.Add, cancellationToken);
            }

            File.Move(temporaryPath, localPath, overwrite);
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }

    /// <summary>
    /// Derives the keys of a room from its share link and salt.
    /// </summary>
    /// <param name="link">The share link.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="WormholeException">Thrown when the salt cannot be read.</exception>
    private async Task<RoomKeys> GetKeysAsync(WormholeLink link, CancellationToken cancellationToken)
        => new(link.DecodeSecretKey(), await _api.GetSaltAsync(link.RoomId, cancellationToken));
}
