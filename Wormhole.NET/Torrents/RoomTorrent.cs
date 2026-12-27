using System.Security.Cryptography;
using System.Text;
using Wormhole.Cryptography;

namespace Wormhole.Torrents;

/// <summary>
/// The torrent that lists the files of a room.
/// </summary>
/// <param name="Files">The files, in the order they are stored.</param>
/// <param name="Layout">How the joined files are cut into pieces.</param>
internal sealed record RoomTorrent(IReadOnlyList<TorrentFile> Files, PieceLayout Layout)
{
    private const string _trackerUrl = "wss://wormhole.app/websocket";
    private const string _multiFileName = "torrent";
    private const int _nonceLength = 16;

    /// <summary>
    /// Writes a new torrent.
    /// </summary>
    /// <param name="files">The files, in the order they are stored.</param>
    /// <param name="layout">How the joined files are cut into pieces.</param>
    /// <param name="pieceHashes">The SHA-1 hash of every piece.</param>
    /// <param name="createdAt">When the torrent was created.</param>
    /// <returns>The torrent and its info hash, in hexadecimal.</returns>
    internal static (byte[] Torrent, string InfoHash) Write(
        IReadOnlyList<TorrentFile> files,
        PieceLayout layout,
        IReadOnlyList<byte[]> pieceHashes,
        DateTimeOffset createdAt)
    {
        var info = new Dictionary<string, object>
        {
            // Wormhole refuses an info hash that another room already used, so every torrent is made unique.
            ["nonce"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(_nonceLength)),
            ["piece length"] = (long)layout.PieceLength,
            ["pieces"] = pieceHashes
                .SelectMany(x => x)
                .ToArray(),
            ["private"] = 1L
        };

        if (IsMultiFile(files))
        {
            info["name"] = _multiFileName;
            info["files"] = files
                .Select(CreateFileEntry)
                .ToArray();
        }
        else
        {
            info["name"] = files[0].Path;
            info["length"] = files[0].EncryptedLength;
        }

        var torrent = Bencode.Encode(new Dictionary<string, object>
        {
            ["announce"] = _trackerUrl,
            ["announce-list"] = new object[] { new object[] { _trackerUrl } },
            ["creation date"] = createdAt.ToUnixTimeSeconds(),
            ["info"] = info,
            ["private"] = 1L,
            ["url-list"] = Array.Empty<object>()
        });

        return (torrent, Convert.ToHexStringLower(SHA1.HashData(Bencode.Encode(info))));
    }

    /// <summary>
    /// Reads the torrent of a room.
    /// </summary>
    /// <param name="data">The torrent.</param>
    /// <returns>The torrent.</returns>
    /// <exception cref="WormholeProtocolException">Thrown when the torrent is malformed.</exception>
    internal static RoomTorrent Read(ReadOnlySpan<byte> data)
    {
        try
        {
            var info = Get<Dictionary<string, object>>(Bencode.DecodeDictionary(data), "info");
            var files = ReadFiles(info);
            var layout = new PieceLayout(files[^1].End, checked((int)Get<long>(info, "piece length")));

            return layout.PieceLength > 0 && Get<byte[]>(info, "pieces").Length == (long)layout.PieceCount * SHA1.HashSizeInBytes
                ? new RoomTorrent(files, layout)
                : throw new FormatException("The pieces do not match the files.");
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            throw new WormholeProtocolException("The room's file list is malformed.", ex);
        }
    }

    /// <summary>
    /// Checks whether files need a multi-file torrent. A single-file one has no place for folders.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns><see langword="true"/> when the torrent has a list of files.</returns>
    internal static bool IsMultiFile(IReadOnlyList<TorrentFile> files)
        => files.Count > 1 || files[0].Path.Contains('/');

    /// <summary>
    /// Builds the entry of one file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The entry.</returns>
    private static Dictionary<string, object> CreateFileEntry(TorrentFile file)
        => new()
        {
            ["length"] = file.EncryptedLength,
            ["path"] = file.Path.Split('/')
        };

    /// <summary>
    /// Reads the files of a torrent.
    /// </summary>
    /// <param name="info">The info dictionary of the torrent.</param>
    /// <returns>The files. There is always at least one.</returns>
    /// <exception cref="FormatException">Thrown when a value is missing or malformed.</exception>
    /// <exception cref="OverflowException">Thrown when the sizes are too large to represent.</exception>
    private static TorrentFile[] ReadFiles(Dictionary<string, object> info)
    {
        if (!info.ContainsKey("files"))
            return [CreateFile(Encoding.UTF8.GetString(Get<byte[]>(info, "name")), Get<long>(info, "length"), 0)];

        var files = new List<TorrentFile>();
        var offset = 0L;

        foreach (var item in Get<List<object>>(info, "files"))
        {
            if (item is not Dictionary<string, object> entry)
                throw new FormatException("A file entry is malformed.");

            var segments = Get<List<object>>(entry, "path").Select(x => x is byte[] segment
                ? Encoding.UTF8.GetString(segment)
                : throw new FormatException("A file path is malformed."));

            var file = CreateFile(string.Join('/', segments), Get<long>(entry, "length"), offset);
            offset = file.End;
            files.Add(file);
        }

        return files.Count > 0
            ? files.ToArray()
            : throw new FormatException("There are no files.");
    }

    /// <summary>
    /// Builds a file after checking its size.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="encryptedLength">The size of the encrypted file.</param>
    /// <param name="offset">Where the encrypted file starts.</param>
    /// <returns>The file.</returns>
    /// <exception cref="FormatException">Thrown when no file encrypts to that size.</exception>
    /// <exception cref="OverflowException">Thrown when the sizes are too large to represent.</exception>
    private static TorrentFile CreateFile(string path, long encryptedLength, long offset)
    {
        if (ContentCipher.GetDecryptedSize(encryptedLength) < 0)
            throw new FormatException("A file size is invalid.");

        _ = checked(offset + encryptedLength);
        return new TorrentFile(path, encryptedLength, offset);
    }

    /// <summary>
    /// Gets a value of the expected type.
    /// </summary>
    /// <typeparam name="T">The expected type.</typeparam>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The key of the value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="FormatException">Thrown when the value is missing or has another type.</exception>
    private static T Get<T>(IReadOnlyDictionary<string, object> dictionary, string key)
        => dictionary.TryGetValue(key, out var value) && value is T typed
            ? typed
            : throw new FormatException($"The '{key}' value is missing or invalid.");
}
