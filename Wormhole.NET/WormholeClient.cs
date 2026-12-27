using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Wormhole.Cryptography;
using Wormhole.Protocol;
using Wormhole.Rooms;
using Wormhole.Torrents;

namespace Wormhole;

/// <summary>
/// Creates, reads, changes and deletes rooms on Wormhole over HTTP.
/// </summary>
public sealed class WormholeClient : IWormholeClient
{
    // Matches the website.
    private const int _uploadConcurrency = 5;

    private static readonly TimeSpan _onlineSignalInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _cleanupTimeout = TimeSpan.FromSeconds(10);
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
    public async Task<WormholeRoom> UploadAsync(
        IReadOnlyList<WormholeFile> files,
        WormholeRoomLifetime lifetime = WormholeRoomLifetime.OneDay,
        WormholeDownloadLimit downloadLimit = WormholeDownloadLimit.Hundred,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ThrowIfUndefined(lifetime, downloadLimit);

        if (files.Count is 0)
            throw new ArgumentException("There are no files to upload.", nameof(files));

        var distinctPaths = files
            .Select(x => x.RoomPath)
            .ToHashSet();

        if (distinctPaths.Count != files.Count)
            throw new ArgumentException("Two files have the same room path.", nameof(files));

        var salt = RandomNumberGenerator.GetBytes(RoomKeys.KeyLength);
        var keys = new RoomKeys(RandomNumberGenerator.GetBytes(RoomKeys.KeyLength), salt);
        var contents = new RoomContents(files, keys.SecretKey);
        var created = await _api.CreateRoomAsync(keys.ReaderToken, salt, cancellationToken);

        try
        {
            if (contents.Layout.CloudSize > created.MaxCloudSize)
                throw new WormholeUploadTooLargeException(contents.Layout.CloudSize, created.MaxCloudSize);

            if (created.Lifetime != (int)lifetime || created.MaxDownloads != (int)downloadLimit)
                await _api.SetExpirationAsync(created.Id, created.WriterToken, lifetime, downloadLimit, cancellationToken);

            await FillRoomAsync(created, contents, keys, progress, cancellationToken);
        }
        catch
        {
            await TryDeleteRoomAsync(created);
            throw;
        }

        var createdAt = DateTimeOffset.FromUnixTimeMilliseconds(created.ExpiresAtTimestampMs).AddSeconds(-created.Lifetime);

        return new WormholeRoom(
            new WormholeLink(created.Id, Base64Url.EncodeToString(keys.SecretKey)),
            created.WriterToken,
            createdAt,
            createdAt.AddSeconds((int)lifetime),
            downloadLimit,
            contents.Files
                .Select(ToRoomFile)
                .ToArray());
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
    public async Task<WormholeRoom> UpdateExpiryAsync(
        WormholeRoom room,
        WormholeRoomLifetime? lifetime = null,
        WormholeDownloadLimit? downloadLimit = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        ThrowIfUndefined(lifetime, downloadLimit);

        if (lifetime is null && downloadLimit is null)
            throw new ArgumentException("There is nothing to change.", nameof(lifetime));

        var roomId = room.Link.RoomId;
        await _api.SetExpirationAsync(roomId, room.WriterToken, lifetime, downloadLimit, cancellationToken);
        var updated = await _api.GetRoomAsync(roomId, room.WriterToken, cancellationToken);
        var updatedLimit = (WormholeDownloadLimit)updated.MaxDownloads;

        return Enum.IsDefined(updatedLimit)
            ? room with { ExpiresAt = DateTimeOffset.FromUnixTimeMilliseconds(updated.ExpiresAtTimestampMs), DownloadLimit = updatedLimit }
            : throw new WormholeProtocolException("Wormhole sent an unknown download limit.");
    }

    /// <inheritdoc />
    public async Task DeleteAsync(WormholeLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var keys = await GetKeysAsync(link, cancellationToken);
        await _api.DeleteRoomAsync(link.RoomId, keys.ReaderToken, cancellationToken);
    }

    /// <summary>
    /// Checks an expiry given by the caller, since any number can be cast to an enum.
    /// </summary>
    /// <param name="lifetime">The lifetime, if there is one.</param>
    /// <param name="downloadLimit">The download limit, if there is one.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a value is not defined.</exception>
    private static void ThrowIfUndefined(WormholeRoomLifetime? lifetime, WormholeDownloadLimit? downloadLimit)
    {
        if (lifetime is { } lifetimeValue && !Enum.IsDefined(lifetimeValue))
            throw new ArgumentOutOfRangeException(nameof(lifetime), lifetime, "Wormhole does not offer this lifetime.");

        if (downloadLimit is { } limitValue && !Enum.IsDefined(limitValue))
            throw new ArgumentOutOfRangeException(nameof(downloadLimit), downloadLimit, "Wormhole does not offer this download limit.");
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
    /// Encrypts the files a first time to hash their pieces.
    /// </summary>
    /// <param name="contents">The contents of the room.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the encryption.</param>
    /// <returns>The hash of every piece.</returns>
    /// <exception cref="IOException">Thrown when a file cannot be read, or its length changed.</exception>
    private static async Task<IReadOnlyList<byte[]>> HashPiecesAsync(
        RoomContents contents,
        IProgress<WormholeTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var reporter = new ProgressReporter(progress, WormholeTransferStage.Preparing, contents.Layout.TotalLength);
        var hashes = new List<byte[]>(contents.Layout.PieceCount);

        await foreach (var piece in contents.ReadPiecesAsync(cancellationToken))
        {
            using (piece)
            {
                hashes.Add(piece.ComputeHash());
                reporter.Add(piece.Data.Length);
            }
        }

        return hashes;
    }

    /// <summary>
    /// Rounds a size to megabytes with at most two significant digits, or exactly 100. The website sends no more detail.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The rough size in megabytes.</returns>
    private static long RoundToMegabytes(long bytes)
    {
        const double bytesPerMegabyte = 1_000_000;
        const int largestQuantity = 100;

        var scale = 1L;
        var quantity = Math.Round(bytes / bytesPerMegabyte, MidpointRounding.AwayFromZero);

        while (quantity > largestQuantity)
        {
            scale *= 10;
            quantity = Math.Round(bytes / bytesPerMegabyte / scale, MidpointRounding.AwayFromZero);
        }

        return (long)quantity * scale;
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

    /// <summary>
    /// Sends the file list and pieces of a new room, while telling Wormhole that the uploader is still there.
    /// </summary>
    /// <param name="created">The new room.</param>
    /// <param name="contents">The contents of the room.</param>
    /// <param name="keys">The keys of the room.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <exception cref="IOException">Thrown when a file cannot be read, or changes during the upload.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or refuses the upload.</exception>
    private async Task FillRoomAsync(
        CreateRoomResponse created,
        RoomContents contents,
        RoomKeys keys,
        IProgress<WormholeTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Wormhole only accepts an upload after the first signal.
        await _api.SignalUploaderOnlineAsync(created.Id, created.WriterToken, cancellationToken);

        using var timer = new PeriodicTimer(_onlineSignalInterval);
        var signals = KeepSignalingAsync(created, timer, cancellationToken);

        try
        {
            var hashes = await HashPiecesAsync(contents, progress, cancellationToken);
            var (torrent, infoHash) = RoomTorrent.Write(contents.Files, contents.Layout, hashes, DateTimeOffset.UtcNow);
            var fileList = new SetFileListRequest(
                infoHash,
                FileListCipher.Encrypt(torrent, keys.FileListKey),
                RoomTorrent.IsMultiFile(contents.Files),
                RoundToMegabytes(contents.OriginalSize));

            await _api.SetFileListAsync(created.Id, created.WriterToken, fileList, cancellationToken);
            await UploadPiecesAsync(created, contents, hashes, progress, cancellationToken);
            await FinishUploadAsync(created, cancellationToken);
        }
        finally
        {
            timer.Dispose();
            await signals;
        }
    }

    /// <summary>
    /// Repeats the signal that the uploader is still there until the timer is disposed.
    /// </summary>
    /// <param name="created">The new room.</param>
    /// <param name="timer">Sets the pace.</param>
    /// <param name="cancellationToken">Cancels a signal being sent.</param>
    private async Task KeepSignalingAsync(CreateRoomResponse created, PeriodicTimer timer, CancellationToken cancellationToken)
    {
        while (await timer.WaitForNextTickAsync(CancellationToken.None))
        {
            try
            {
                await _api.SignalUploaderOnlineAsync(created.Id, created.WriterToken, cancellationToken);
            }
            catch (WormholeException)
            {
                // A missed signal doesn't stop the upload. If the room is gone, the upload itself reports it.
            }
        }
    }

    /// <summary>
    /// Uploads every piece, a few at a time.
    /// </summary>
    /// <param name="created">The new room.</param>
    /// <param name="contents">The contents of the room.</param>
    /// <param name="hashes">The hash of every piece, as sent in the file list.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <exception cref="IOException">Thrown when a file cannot be read, or changed since it was hashed.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole cannot be reached or refuses a piece.</exception>
    private async Task UploadPiecesAsync(
        CreateRoomResponse created,
        RoomContents contents,
        IReadOnlyList<byte[]> hashes,
        IProgress<WormholeTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var reporter = new ProgressReporter(progress, WormholeTransferStage.Uploading, contents.Layout.TotalLength);
        var authorizations = new ConcurrentBag<UploadAuthorization>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = _uploadConcurrency, CancellationToken = cancellationToken };

        await Parallel.ForEachAsync(contents.ReadPiecesAsync(cancellationToken), options, async (piece, pieceToken) =>
        {
            using (piece)
            {
                var hash = piece.ComputeHash();

                if (!hash.AsSpan().SequenceEqual(hashes[piece.Index]))
                    throw new IOException("A file changed while it was being uploaded.");

                await _retryPolicy.RunAsync(x => UploadPieceAsync(created, piece, hash, authorizations, x), pieceToken);
                reporter.Add(piece.Data.Length);
            }
        });
    }

    /// <summary>
    /// Uploads one piece, once. A place that fails is not used again.
    /// </summary>
    /// <param name="created">The new room.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="hash">The hash of the piece.</param>
    /// <param name="authorizations">The free places to upload to.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    /// <exception cref="HttpRequestException">Thrown when the storage cannot be reached or is failing.</exception>
    /// <exception cref="IOException">Thrown when the place no longer accepts pieces.</exception>
    /// <exception cref="WormholeException">Thrown when Wormhole offers no place, or the storage refuses the piece.</exception>
    private async Task<bool> UploadPieceAsync(
        CreateRoomResponse created,
        RoomPiece piece,
        byte[] hash,
        ConcurrentBag<UploadAuthorization> authorizations,
        CancellationToken cancellationToken)
    {
        if (!authorizations.TryTake(out var authorization))
            authorization = await _api.AuthorizeUploadAsync(created.Id, created.WriterToken, cancellationToken);

        await _storage.UploadAsync(authorization, created.Id, piece.Index, piece.Data, hash, cancellationToken);
        authorizations.Add(authorization);

        return true;
    }

    /// <summary>
    /// Ends an upload.
    /// </summary>
    /// <param name="created">The new room.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the upload could not be ended.</exception>
    private async Task FinishUploadAsync(CreateRoomResponse created, CancellationToken cancellationToken)
    {
        try
        {
            await _api.FinishUploadAsync(created.Id, created.WriterToken, cancellationToken);
        }
        catch (WormholeProtocolException)
        {
            // Wormhole refuses to end an upload twice, which happens when the first answer was lost.
            var room = await _api.GetRoomAsync(created.Id, created.WriterToken, cancellationToken);

            if (ParseUploadState(room.CloudState) is not WormholeUploadState.Uploaded)
                throw;
        }
    }

    /// <summary>
    /// Deletes the room of a failed upload, even when the upload was cancelled. The upload's own error matters more, so
    /// a failure here is ignored: nobody has the share link, and the room expires by itself.
    /// </summary>
    /// <param name="created">The room.</param>
    private async Task TryDeleteRoomAsync(CreateRoomResponse created)
    {
        using var timeout = new CancellationTokenSource(_cleanupTimeout);

        try
        {
            await _api.DeleteRoomAsync(created.Id, created.WriterToken, timeout.Token);
        }
        catch (Exception ex) when (ex is WormholeException or OperationCanceledException)
        {
        }
    }
}
