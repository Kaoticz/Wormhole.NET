namespace Wormhole;

/// <summary>
/// A file in a room.
/// </summary>
/// <param name="Path">The path of the file in the room, separated by <c>/</c>. It was chosen by the uploader and is not safe to use as a local path.</param>
/// <param name="Size">The size in bytes of the original file.</param>
public sealed record WormholeRoomFile(string Path, long Size);
