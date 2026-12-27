using System.Buffers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Wormhole.Cryptography;
using Wormhole.Torrents;

namespace Wormhole.Rooms;

/// <summary>
/// The local files of a new room, encrypted and cut into pieces on demand.
/// </summary>
/// <remarks>
/// Each file keeps its salt, so the files can be encrypted twice to the same bytes: once to hash the pieces, and once
/// to upload them. A piece must only be sent when it matches its first hash. Otherwise a file changed in between, and
/// sending it would reveal different data under the same key and nonce.
/// </remarks>
internal sealed class RoomContents
{
    private readonly IReadOnlyList<(WormholeFile File, byte[] Salt)> _sources;
    private readonly byte[] _secretKey;

    /// <summary>
    /// Gets the files as listed in the torrent.
    /// </summary>
    internal IReadOnlyList<TorrentFile> Files { get; }

    /// <summary>
    /// Gets how the joined files are cut into pieces.
    /// </summary>
    internal PieceLayout Layout { get; }

    /// <summary>
    /// Gets the size in bytes of the original files.
    /// </summary>
    internal long OriginalSize { get; }

    /// <summary>
    /// Initializes the contents without reading the files.
    /// </summary>
    /// <param name="files">The local files.</param>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <exception cref="OverflowException">Thrown when the files are too large to represent.</exception>
    internal RoomContents(IReadOnlyList<WormholeFile> files, byte[] secretKey)
    {
        _secretKey = secretKey;
        _sources = files
            .Select(x => (x, RandomNumberGenerator.GetBytes(ContentCipher.SaltLength)))
            .ToArray();

        var torrentFiles = new List<TorrentFile>(files.Count);
        var offset = 0L;

        foreach (var file in files)
        {
            var torrentFile = new TorrentFile(file.RoomPath, ContentCipher.GetEncryptedSize(file.Length), offset);
            offset = checked(offset + torrentFile.EncryptedLength);
            torrentFiles.Add(torrentFile);
        }

        Files = torrentFiles;
        Layout = PieceLayout.Create(offset);
        OriginalSize = files.Sum(x => x.Length);
    }

    /// <summary>
    /// Encrypts the files and yields their pieces in order.
    /// </summary>
    /// <param name="cancellationToken">Cancels the encryption.</param>
    /// <returns>The pieces, each to be disposed by the caller.</returns>
    /// <exception cref="IOException">Thrown when a file cannot be read, or its length changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when a file may not be read.</exception>
    internal async IAsyncEnumerable<RoomPiece> ReadPiecesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var index = 0;
        var filled = 0;
        var buffer = ArrayPool<byte>.Shared.Rent(Layout.PieceLength);

        foreach (var (file, salt) in _sources)
        {
            await using var source = file.Open();

            await foreach (var chunk in ContentCipher.EncryptAsync(source, file.Length, _secretKey, salt, cancellationToken: cancellationToken))
            {
                var rest = chunk;

                while (!rest.IsEmpty)
                {
                    var count = Math.Min(rest.Length, Layout.PieceLength - filled);
                    rest[..count].CopyTo(buffer.AsMemory(filled));
                    rest = rest[count..];
                    filled += count;

                    if (filled < Layout.PieceLength)
                        continue;

                    yield return new RoomPiece(index++, buffer, filled);
                    buffer = ArrayPool<byte>.Shared.Rent(Layout.PieceLength);
                    filled = 0;
                }
            }
        }

        if (filled > 0)
            yield return new RoomPiece(index, buffer, filled);
        else
            ArrayPool<byte>.Shared.Return(buffer);
    }
}
