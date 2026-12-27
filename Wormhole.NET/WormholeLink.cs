using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using Wormhole.Cryptography;

namespace Wormhole;

/// <summary>
/// The share link of a room, including its secret key.
/// </summary>
public sealed record WormholeLink : IParsable<WormholeLink>
{
    private const string _host = "wormhole.app";

    /// <summary>
    /// Gets the ID of the room.
    /// </summary>
    public string RoomId { get; }

    /// <summary>
    /// Gets the secret key of the room, in unpadded base64url.
    /// </summary>
    public string SecretKey { get; }

    /// <summary>
    /// Initializes a share link from its parts.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="secretKey">The secret key of the room, in unpadded base64url.</param>
    /// <exception cref="ArgumentException">Thrown when a part is missing or malformed.</exception>
    public WormholeLink(string roomId, string secretKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretKey);

        if (!IsRoomId(roomId))
            throw new ArgumentException("The room ID is malformed.", nameof(roomId));

        if (!TryDecodeKey(secretKey, out var key))
            throw new ArgumentException("The secret key is malformed.", nameof(secretKey));

        RoomId = roomId;
        SecretKey = Base64Url.EncodeToString(key);
    }

    /// <summary>
    /// Reads a share link.
    /// </summary>
    /// <param name="s">The text of the link.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The share link.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">Thrown when the text is not a share link.</exception>
    public static WormholeLink Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);

        return TryParse(s, provider, out var link)
            ? link
            : throw new FormatException("The text is not a Wormhole share link.");
    }

    /// <summary>
    /// Reads a share link without throwing when the text is not one.
    /// </summary>
    /// <param name="s">The text of the link.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The share link, or <see langword="null"/> when the text is not one.</param>
    /// <returns><see langword="true"/> when the text is a share link.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out WormholeLink result)
    {
        result = null;

        if (!Uri.TryCreate(s?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || uri.Host != _host)
        {
            return false;
        }

        var roomId = uri.AbsolutePath.Trim('/');
        var secretKey = uri.Fragment.TrimStart('#');

        if (!IsRoomId(roomId) || !TryDecodeKey(secretKey, out _))
            return false;

        result = new WormholeLink(roomId, secretKey);
        return true;
    }

    /// <summary>
    /// Builds the address that opens the room in a browser.
    /// </summary>
    /// <returns>The address, including the secret key.</returns>
    public Uri ToUri()
        => new(ToString());

    /// <summary>
    /// Builds the text of the share link.
    /// </summary>
    /// <returns>The text of the link, including the secret key.</returns>
    public override string ToString()
        => $"https://{_host}/{RoomId}#{SecretKey}";

    /// <summary>
    /// Checks that a text has the form of a room ID.
    /// </summary>
    /// <param name="value">The text to check.</param>
    /// <returns><see langword="true"/> when the text can be a room ID.</returns>
    internal static bool IsRoomId(string value)
        => value.Length > 0 && value.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_');

    /// <summary>
    /// Decodes the secret key.
    /// </summary>
    /// <returns>The bytes of the secret key.</returns>
    internal byte[] DecodeSecretKey()
        => Base64Url.DecodeFromChars(SecretKey);

    /// <summary>
    /// Decodes a secret key without throwing when it is malformed.
    /// </summary>
    /// <param name="value">The secret key, in base64url.</param>
    /// <param name="key">The bytes of the key.</param>
    /// <returns><see langword="true"/> when the key is well formed.</returns>
    private static bool TryDecodeKey(string value, out byte[] key)
    {
        key = new byte[RoomKeys.KeyLength];

        return Base64Url.IsValid(value, out var length)
            && length == RoomKeys.KeyLength
            && Base64Url.TryDecodeFromChars(value, key, out _);
    }
}
