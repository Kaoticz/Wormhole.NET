using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wormhole.Cli.Output;

/// <summary>
/// An owned room, as written by <c>upload</c> and <c>list</c>.
/// </summary>
/// <param name="RoomId">The ID of the room.</param>
/// <param name="Link">The share link. Only <c>upload</c> writes it.</param>
/// <param name="ExpiresAt">When the lifetime of the room ends.</param>
/// <param name="DownloadLimit">The download limit.</param>
/// <param name="Files">The files in the room.</param>
internal sealed record RoomJson(
    string RoomId,
    string? Link,
    DateTimeOffset ExpiresAt,
    int DownloadLimit,
    IReadOnlyList<WormholeRoomFile> Files)
{
    /// <summary>
    /// Describes the room without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => $"{nameof(RoomJson)} {{ RoomId = {RoomId} }}";
}

/// <summary>
/// A share link, as written by <c>link</c>.
/// </summary>
/// <param name="RoomId">The ID of the room.</param>
/// <param name="Link">The share link.</param>
internal sealed record LinkJson(string RoomId, string Link)
{
    /// <summary>
    /// Describes the link without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => $"{nameof(LinkJson)} {{ RoomId = {RoomId} }}";
}

/// <summary>
/// The new expiry of a room, as written by <c>expire</c>.
/// </summary>
/// <param name="RoomId">The ID of the room.</param>
/// <param name="Expired">Whether the change ended the room.</param>
/// <param name="ExpiresAt">When the lifetime ends, unless the room ended.</param>
/// <param name="DownloadLimit">The download limit, unless the room ended.</param>
internal sealed record ExpiryJson(string RoomId, bool Expired, DateTimeOffset? ExpiresAt, int? DownloadLimit);

/// <summary>
/// A saved file, as written by <c>download</c>.
/// </summary>
/// <param name="Path">The path of the file in the room.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="LocalPath">The full path of the saved file.</param>
internal sealed record DownloadedFileJson(string Path, long Size, string LocalPath);

/// <summary>
/// A deleted room, as written by <c>delete</c>.
/// </summary>
/// <param name="RoomId">The ID of the room.</param>
/// <param name="Deleted">Always <see langword="true"/>.</param>
internal sealed record DeletedJson(string RoomId, bool Deleted);

/// <summary>
/// The rooms removed from the upload history, as written by <c>forget</c>.
/// </summary>
/// <param name="Forgotten">The IDs of the rooms.</param>
internal sealed record ForgottenJson(IReadOnlyList<string> Forgotten);

/// <summary>
/// Writes the JSON results.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    WriteIndented = true,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RoomJson))]
[JsonSerializable(typeof(IReadOnlyList<RoomJson>))]
[JsonSerializable(typeof(LinkJson))]
[JsonSerializable(typeof(WormholeRoomInfo))]
[JsonSerializable(typeof(ExpiryJson))]
[JsonSerializable(typeof(IReadOnlyList<DownloadedFileJson>))]
[JsonSerializable(typeof(DeletedJson))]
[JsonSerializable(typeof(ForgottenJson))]
internal sealed partial class CliJsonContext : JsonSerializerContext;
