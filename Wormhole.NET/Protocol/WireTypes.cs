using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wormhole.Protocol;

/// <summary>
/// The request that creates a room.
/// </summary>
/// <param name="ReaderToken">The reader token of the room, in base64.</param>
/// <param name="Salt">The salt of the room.</param>
internal sealed record CreateRoomRequest(string ReaderToken, byte[] Salt)
{
    /// <summary>
    /// Describes the request without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => nameof(CreateRoomRequest);
}

/// <summary>
/// A room that was just created.
/// </summary>
/// <param name="Id">The ID of the room.</param>
/// <param name="WriterToken">The writer token, in base64.</param>
/// <param name="MaxCloudSize">The largest upload in bytes that Wormhole stores.</param>
/// <param name="ExpiresAtTimestampMs">When the lifetime of the room ends, in Unix milliseconds.</param>
/// <param name="Lifetime">The lifetime in seconds.</param>
/// <param name="MaxDownloads">The download limit.</param>
internal sealed record CreateRoomResponse(
    string Id,
    string WriterToken,
    long MaxCloudSize,
    long ExpiresAtTimestampMs,
    int Lifetime,
    int MaxDownloads)
{
    /// <summary>
    /// Describes the room without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => $"{nameof(CreateRoomResponse)} {{ Id = {Id} }}";
}

/// <summary>
/// The salt of a room.
/// </summary>
/// <param name="Salt">The salt.</param>
internal sealed record SaltResponse(byte[] Salt);

/// <summary>
/// The state of a room.
/// </summary>
/// <param name="EncryptedTorrentFile">The encrypted file list, or <see langword="null"/> when it was not sent yet.</param>
/// <param name="CloudState">How far the upload has got.</param>
/// <param name="ExpiresAtTimestampMs">When the lifetime of the room ends, in Unix milliseconds.</param>
/// <param name="MaxDownloads">The download limit.</param>
/// <param name="RemainingDownloads">How many downloads are left.</param>
internal sealed record RoomResponse(
    byte[]? EncryptedTorrentFile,
    string CloudState,
    long ExpiresAtTimestampMs,
    int MaxDownloads,
    int RemainingDownloads);

/// <summary>
/// The request that describes the files of a room.
/// </summary>
/// <param name="InfoHash">The info hash of the torrent, in hexadecimal.</param>
/// <param name="EncryptedTorrentFile">The encrypted torrent.</param>
/// <param name="MultiFile">Whether the torrent has a list of files.</param>
/// <param name="SizeMb">The rough size of the files in megabytes.</param>
internal sealed record SetFileListRequest(string InfoHash, byte[] EncryptedTorrentFile, bool MultiFile, long SizeMb);

/// <summary>
/// The request that changes the expiry of a room.
/// </summary>
/// <param name="Lifetime">The lifetime in seconds, or <see langword="null"/> to leave it unchanged.</param>
/// <param name="MaxDownloads">The download limit, or <see langword="null"/> to leave it unchanged.</param>
internal sealed record SetExpirationRequest(int? Lifetime, int? MaxDownloads);

/// <summary>
/// The request for places to upload pieces to.
/// </summary>
/// <param name="NumTokens">How many places are needed.</param>
internal sealed record AuthorizeUploadRequest(int NumTokens);

/// <summary>
/// A place to upload pieces to, one at a time.
/// </summary>
/// <param name="UploadUrl">The address that receives pieces.</param>
/// <param name="AuthorizationToken">The token that allows uploading to it.</param>
internal sealed record UploadAuthorization(Uri UploadUrl, string AuthorizationToken)
{
    /// <summary>
    /// Describes the authorization without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => nameof(UploadAuthorization);
}

/// <summary>
/// The request that ends an upload.
/// </summary>
/// <param name="Success">Whether every piece was stored.</param>
internal sealed record FinishUploadRequest(bool Success);

/// <summary>
/// The permission to download the pieces of a room.
/// </summary>
/// <param name="DownloadUrl">The base address of the storage.</param>
/// <param name="AuthorizationToken">The token that allows downloading from it.</param>
internal sealed record DownloadAuthorization(Uri DownloadUrl, string AuthorizationToken)
{
    /// <summary>
    /// Describes the authorization without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => nameof(DownloadAuthorization);
}

/// <summary>
/// Reads and writes the JSON sent to and received from Wormhole.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(CreateRoomRequest))]
[JsonSerializable(typeof(CreateRoomResponse))]
[JsonSerializable(typeof(SaltResponse))]
[JsonSerializable(typeof(RoomResponse))]
[JsonSerializable(typeof(SetFileListRequest))]
[JsonSerializable(typeof(SetExpirationRequest))]
[JsonSerializable(typeof(AuthorizeUploadRequest))]
[JsonSerializable(typeof(UploadAuthorization[]))]
[JsonSerializable(typeof(FinishUploadRequest))]
[JsonSerializable(typeof(DownloadAuthorization))]
internal sealed partial class WireJsonContext : JsonSerializerContext;
