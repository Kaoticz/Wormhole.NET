using System.Security.Cryptography;

namespace Wormhole.Cryptography;

/// <summary>
/// The values derived from a room's secret key and salt.
/// </summary>
internal sealed class RoomKeys
{
    /// <summary>
    /// The length in bytes of the secret key, the room salt and every derived key.
    /// </summary>
    internal const int KeyLength = 16;

    /// <summary>
    /// Gets the key that encrypts file contents.
    /// </summary>
    internal byte[] SecretKey { get; }

    /// <summary>
    /// Gets the proof that someone may read or delete the room, in base64.
    /// </summary>
    internal string ReaderToken { get; }

    /// <summary>
    /// Gets the key that encrypts the file list.
    /// </summary>
    internal byte[] FileListKey { get; }

    /// <summary>
    /// Derives the keys of a room.
    /// </summary>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="salt">The salt of the room.</param>
    internal RoomKeys(byte[] secretKey, byte[] salt)
    {
        SecretKey = secretKey;
        ReaderToken = Convert.ToBase64String(Derive(secretKey, salt, "authentication"u8));
        FileListKey = Derive(secretKey, salt, "metadata"u8);
    }

    /// <summary>
    /// Derives one key.
    /// </summary>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="salt">The salt of the room.</param>
    /// <param name="info">The purpose of the derived key.</param>
    /// <returns>The derived key.</returns>
    private static byte[] Derive(byte[] secretKey, byte[] salt, ReadOnlySpan<byte> info)
    {
        var key = new byte[KeyLength];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secretKey, key, salt, info);

        return key;
    }
}
