using Wormhole.Cryptography;

namespace Wormhole.Tests.Library;

/// <summary>
/// Data shared by the tests.
/// </summary>
internal static class TestData
{
    /// <summary>
    /// Creates predictable file contents.
    /// </summary>
    /// <param name="size">The size of the file.</param>
    /// <returns>The contents.</returns>
    internal static byte[] CreateBytes(int size)
    {
        var data = new byte[size];

        for (var index = 0; index < size; index++)
            data[index] = unchecked((byte)((index * 31) + 7));

        return data;
    }

    /// <summary>
    /// Creates an owned room that expires in a day.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <returns>The room.</returns>
    internal static WormholeRoom CreateRoom(string roomId)
        => new(
            new WormholeLink(roomId, "AAECAwQFBgcICQoLDA0ODw"),
            $"writer-token-of-{roomId}",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddDays(1),
            WormholeDownloadLimit.Hundred,
            [new WormholeRoomFile("a.txt", 1234)]);

    /// <summary>
    /// Encrypts file contents in memory.
    /// </summary>
    /// <param name="data">The contents.</param>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="salt">The salt of the file.</param>
    /// <param name="recordSize">The size of a full encrypted record.</param>
    /// <returns>The encrypted file.</returns>
    internal static async Task<byte[]> EncryptAsync(byte[] data, byte[] secretKey, byte[] salt, int recordSize = ContentCipher.RecordSize)
    {
        using var output = new MemoryStream();

        await foreach (var chunk in ContentCipher.EncryptAsync(new MemoryStream(data), data.Length, secretKey, salt, recordSize))
            output.Write(chunk.Span);

        return output.ToArray();
    }
}
