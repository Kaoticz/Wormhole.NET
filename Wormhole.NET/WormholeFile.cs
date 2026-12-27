using System.IO.Enumeration;

namespace Wormhole;

/// <summary>
/// A local file or stream to upload to a room.
/// </summary>
public sealed class WormholeFile
{
    private readonly Func<Stream> _open;

    /// <summary>
    /// Gets the path the file will have in the room, separated by <c>/</c>.
    /// </summary>
    public string RoomPath { get; }

    /// <summary>
    /// Gets the size in bytes of the file.
    /// </summary>
    public long Length { get; }

    /// <summary>
    /// Initializes the file.
    /// </summary>
    /// <param name="roomPath">The path the file will have in the room.</param>
    /// <param name="length">The size in bytes of the file.</param>
    /// <param name="open">Opens the contents from the start.</param>
    private WormholeFile(string roomPath, long length, Func<Stream> open)
    {
        RoomPath = roomPath;
        Length = length;
        _open = open;
    }

    /// <summary>
    /// Selects a file on this computer.
    /// </summary>
    /// <param name="path">The local path of the file.</param>
    /// <param name="roomPath">The path the file will have in the room, or <see langword="null"/> to use its name.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentException">Thrown when a path is empty, or the room path is not a plain relative path.</exception>
    /// <exception cref="IOException">Thrown when the file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read, or is a folder.</exception>
    public static WormholeFile FromPath(string path, string? roomPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        roomPath ??= Path.GetFileName(fullPath);
        ThrowIfInvalidRoomPath(roomPath);

        // Opening the file finds access problems early, and follows symbolic links to the real length.
        using var handle = File.OpenHandle(fullPath);

        return new WormholeFile(roomPath, RandomAccess.GetLength(handle), () => new FileStream(
            fullPath,
            new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan }));
    }

    /// <summary>
    /// Selects every file in a folder and its subfolders. Links to other folders are not followed.
    /// </summary>
    /// <param name="path">The local path of the folder. Its name becomes the first part of each room path.</param>
    /// <returns>The files, sorted by path. Empty folders are left out.</returns>
    /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
    /// <exception cref="IOException">Thrown when the folder does not exist, or a file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when a file or folder may not be read.</exception>
    public static IReadOnlyList<WormholeFile> FromDirectory(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var name = Path.GetFileName(root);
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = true };

        var paths = new FileSystemEnumerable<string>(root, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory,
            ShouldRecursePredicate = (ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) is 0
        };

        return paths
            .Order(StringComparer.Ordinal)
            .Select(x => FromPath(x, ToRoomPath(name, Path.GetRelativePath(root, x))))
            .ToArray();
    }

    /// <summary>
    /// Selects contents that are not in a local file.
    /// </summary>
    /// <param name="roomPath">The path the file will have in the room.</param>
    /// <param name="length">The size in bytes of the contents.</param>
    /// <param name="open">Opens the contents from the start. It is called more than once and must return the same bytes each time.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentException">Thrown when the room path is not a plain relative path.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="open"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the length is negative.</exception>
    public static WormholeFile FromStream(string roomPath, long length, Func<Stream> open)
    {
        ThrowIfInvalidRoomPath(roomPath);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(open);

        return new WormholeFile(roomPath, length, open);
    }

    /// <summary>
    /// Opens the contents from the start.
    /// </summary>
    /// <returns>The contents, to be disposed by the caller.</returns>
    /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read.</exception>
    internal Stream Open()
        => _open();

    /// <summary>
    /// Builds the room path of a file in a folder.
    /// </summary>
    /// <param name="directoryName">The name of the folder, which is empty for the root of a disk.</param>
    /// <param name="relativePath">The local path of the file within the folder.</param>
    /// <returns>The room path.</returns>
    private static string ToRoomPath(string directoryName, string relativePath)
    {
        var path = relativePath.Replace(Path.DirectorySeparatorChar, '/');
        return directoryName.Length is 0 ? path : $"{directoryName}/{path}";
    }

    /// <summary>
    /// Checks a room path given by the caller.
    /// </summary>
    /// <param name="roomPath">The room path.</param>
    /// <exception cref="ArgumentException">Thrown when the path is not a plain relative path.</exception>
    private static void ThrowIfInvalidRoomPath(string roomPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomPath);

        if (!Wormhole.RoomPath.IsValid(roomPath))
            throw new ArgumentException("The room path must be a relative path without '.' or '..'.", nameof(roomPath));
    }
}
