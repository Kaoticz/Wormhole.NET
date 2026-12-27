namespace Wormhole.Rooms;

/// <summary>
/// Checks the paths that files have in a room, which come from someone else when downloading.
/// </summary>
internal static class RoomPath
{
    /// <summary>
    /// How paths are compared on this system.
    /// </summary>
    internal static readonly StringComparer LocalComparer = OperatingSystem.IsLinux()
        ? StringComparer.Ordinal
        : StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Checks that a path is relative and stays within its room.
    /// </summary>
    /// <param name="path">The path, separated by <c>/</c>.</param>
    /// <returns><see langword="true"/> when every part of the path is a plain name.</returns>
    internal static bool IsValid(string path)
        => path
            .Split('/')
            .All(x => !string.IsNullOrWhiteSpace(x) && x is not "." and not ".." && !x.Contains('\0'));

    /// <summary>
    /// Finds where a file from a room belongs on this computer.
    /// </summary>
    /// <param name="directory">The full path of the destination folder.</param>
    /// <param name="path">The path of the file in the room.</param>
    /// <returns>The full local path, always inside the destination folder.</returns>
    /// <exception cref="WormholeException">Thrown when the path is unsafe or not allowed on this system.</exception>
    internal static string Resolve(string directory, string path)
    {
        var hasInvalidName = path
            .Split('/')
            .Any(x => x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);

        if (hasInvalidName || !IsValid(path))
            throw CreateUnsafeException();

        var root = Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;
        var expected = root + path.Replace('/', Path.DirectorySeparatorChar);

        // Windows rewrites some names, such as devices and names that end in a dot. Those are refused too.
        return Path.GetFullPath(expected) == expected ? expected : throw CreateUnsafeException();
    }

    /// <summary>
    /// Creates the error for an unsafe path. It leaves the path out, since the text is not trusted.
    /// </summary>
    /// <returns>The exception.</returns>
    private static WormholeException CreateUnsafeException()
        => new("The room has a file whose name is not safe to save on this computer.");
}
