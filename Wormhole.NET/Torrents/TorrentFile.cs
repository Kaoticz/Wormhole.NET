namespace Wormhole.Torrents;

/// <summary>
/// A file listed in a room's torrent.
/// </summary>
/// <param name="Path">The path of the file in the room, separated by <c>/</c>.</param>
/// <param name="EncryptedLength">The size in bytes of the encrypted file.</param>
/// <param name="Offset">Where the encrypted file starts in the joined contents of the room.</param>
internal sealed record TorrentFile(string Path, long EncryptedLength, long Offset)
{
    /// <summary>
    /// Gets where the encrypted file ends in the joined contents of the room.
    /// </summary>
    internal long End
        => Offset + EncryptedLength;
}
