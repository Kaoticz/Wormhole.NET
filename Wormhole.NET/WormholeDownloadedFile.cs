namespace Wormhole;

/// <summary>
/// A file saved from a room.
/// </summary>
/// <param name="File">The file in the room.</param>
/// <param name="LocalPath">The full path of the saved file. Its name differs from the room's when the room repeats a path.</param>
public sealed record WormholeDownloadedFile(WormholeRoomFile File, string LocalPath);
