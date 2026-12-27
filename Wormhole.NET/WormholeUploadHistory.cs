using System.Text.Json;
using Wormhole.History;

namespace Wormhole;

/// <summary>
/// An upload history kept in a JSON file. The file holds secret keys and writer tokens in plain text, so on Unix only
/// its owner can read it.
/// </summary>
public sealed class WormholeUploadHistory : IWormholeUploadHistory
{
    private const UnixFileMode _ownerFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode _ownerDirectoryMode = _ownerFileMode | UnixFileMode.UserExecute;

    private static readonly TimeSpan _lockRetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);

    private readonly string _filePath;
    private readonly string _directory;

    /// <summary>
    /// Initializes the history without touching the file.
    /// </summary>
    /// <param name="filePath">The path of the file. It is created, along with its folder, when a room is first saved.</param>
    /// <exception cref="ArgumentException">Thrown when the path is empty or has no file name.</exception>
    public WormholeUploadHistory(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        _filePath = Path.GetFullPath(filePath);
        _directory = Path.GetDirectoryName(_filePath) ?? throw new ArgumentException("The path has no file name.", nameof(filePath));
    }

    /// <inheritdoc />
    public async Task SaveAsync(WormholeRoom room, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);

        await UpdateAsync(x => [.. x.Where(y => y.Link.RoomId != room.Link.RoomId), room], cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WormholeRoom?> FindAsync(string roomId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);

        var rooms = await ListAsync(cancellationToken);
        return rooms.FirstOrDefault(x => x.Link.RoomId == roomId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WormholeRoom>> ListAsync(CancellationToken cancellationToken = default)
        => File.Exists(_filePath)
            ? await UpdateAsync(x => x, cancellationToken)
            : Array.Empty<WormholeRoom>();

    /// <inheritdoc />
    public async Task RemoveAsync(string roomId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);

        if (!File.Exists(_filePath))
            return;

        await UpdateAsync(
            x => x
                .Where(y => y.Link.RoomId != roomId)
                .ToArray(),
            cancellationToken);
    }

    /// <summary>
    /// Changes the history while no other process can, and removes expired rooms. The file is only written when needed.
    /// </summary>
    /// <param name="change">Builds the new list from the current one.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The new list, oldest room first.</returns>
    /// <exception cref="IOException">Thrown when the file cannot be read or written.</exception>
    /// <exception cref="WormholeException">Thrown when the file is damaged.</exception>
    private async Task<IReadOnlyList<WormholeRoom>> UpdateAsync(
        Func<IReadOnlyList<WormholeRoom>, IReadOnlyList<WormholeRoom>> change,
        CancellationToken cancellationToken)
    {
        CreateDirectory();
        await using var fileLock = await LockAsync(cancellationToken);

        var current = await ReadAsync(cancellationToken);
        var updated = change(current)
            .Where(x => x.ExpiresAt > DateTimeOffset.UtcNow)
            .OrderBy(x => x.CreatedAt)
            .ToArray();

        if (!updated.SequenceEqual(current))
            await WriteAsync(updated, cancellationToken);

        return updated;
    }

    /// <summary>
    /// Creates the folder of the file. A new one is only open to its owner.
    /// </summary>
    /// <exception cref="IOException">Thrown when the folder cannot be created.</exception>
    private void CreateDirectory()
    {
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(_directory);
        else
            Directory.CreateDirectory(_directory, _ownerDirectoryMode);
    }

    /// <summary>
    /// Waits until no other process is using the history. The lock is a separate file, because the history file itself
    /// is replaced at every change.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The lock, released when disposed.</returns>
    /// <exception cref="IOException">Thrown when the lock stays taken, or its file cannot be created.</exception>
    private async Task<FileStream> LockAsync(CancellationToken cancellationToken)
    {
        var startedAt = TimeProvider.System.GetTimestamp();

        while (true)
        {
            try
            {
                return new FileStream(_filePath + ".lock", CreateOptions(FileMode.OpenOrCreate));
            }
            catch (IOException) when (TimeProvider.System.GetElapsedTime(startedAt) < _lockTimeout)
            {
                await Task.Delay(_lockRetryDelay, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Reads the file.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rooms, or none when the file does not exist.</returns>
    /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
    /// <exception cref="WormholeException">Thrown when the file is damaged.</exception>
    private async Task<IReadOnlyList<WormholeRoom>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
            return Array.Empty<WormholeRoom>();

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var rooms = await JsonSerializer.DeserializeAsync(stream, HistoryJsonContext.Default.IReadOnlyListStoredRoom, cancellationToken);

            return (rooms ?? throw new JsonException("The file is empty."))
                .Select(x => x.ToRoom())
                .ToArray();
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            throw new WormholeException($"The upload history '{_filePath}' is damaged. Fix or delete it to continue.", ex);
        }
    }

    /// <summary>
    /// Replaces the file in one step, so an interrupted write never damages it.
    /// </summary>
    /// <param name="rooms">The rooms to write.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    private async Task WriteAsync(IReadOnlyList<WormholeRoom> rooms, CancellationToken cancellationToken)
    {
        var temporaryPath = _filePath + ".tmp";
        var stored = rooms
            .Select(StoredRoom.FromRoom)
            .ToArray();

        // A leftover from an interrupted write could have a wider mode, which a new file never has.
        File.Delete(temporaryPath);

        await using (var stream = new FileStream(temporaryPath, CreateOptions(FileMode.CreateNew)))
        {
            await JsonSerializer.SerializeAsync(stream, stored, HistoryJsonContext.Default.IReadOnlyListStoredRoom, cancellationToken);
        }

        File.Move(temporaryPath, _filePath, true);
    }

    /// <summary>
    /// Describes a file that only this process may use, and only its owner may read.
    /// </summary>
    /// <param name="mode">How the file is opened.</param>
    /// <returns>The options.</returns>
    private static FileStreamOptions CreateOptions(FileMode mode)
    {
        var options = new FileStreamOptions
        {
            Mode = mode,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous
        };

        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = _ownerFileMode;

        return options;
    }
}
