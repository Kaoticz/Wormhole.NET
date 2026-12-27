namespace Wormhole;

/// <summary>
/// An owned room: one whose writer token we hold, so its expiry can be changed.
/// </summary>
/// <param name="Link">The share link of the room.</param>
/// <param name="WriterToken">The secret that proves ownership of the room.</param>
/// <param name="CreatedAt">When the room was created.</param>
/// <param name="ExpiresAt">When the lifetime of the room ends.</param>
/// <param name="DownloadLimit">How many downloads the room allows in total.</param>
/// <param name="Files">The files in the room.</param>
public sealed record WormholeRoom(
    WormholeLink Link,
    string WriterToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    WormholeDownloadLimit DownloadLimit,
    IReadOnlyList<WormholeRoomFile> Files)
{
    /// <summary>
    /// Describes the room without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => $"{nameof(WormholeRoom)} {{ RoomId = {Link.RoomId} }}";
}
