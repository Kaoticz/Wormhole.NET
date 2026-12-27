using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wormhole.History;

/// <summary>
/// An owned room as written to the history file.
/// </summary>
/// <param name="Link">The text of the share link.</param>
/// <param name="WriterToken">The writer token.</param>
/// <param name="CreatedAt">When the room was created.</param>
/// <param name="ExpiresAt">When the lifetime of the room ends.</param>
/// <param name="DownloadLimit">The download limit.</param>
/// <param name="Files">The files in the room.</param>
internal sealed record StoredRoom(
    string Link,
    string WriterToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    int DownloadLimit,
    IReadOnlyList<WormholeRoomFile> Files)
{
    /// <summary>
    /// Describes the room without its secrets.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
        => nameof(StoredRoom);

    /// <summary>
    /// Converts a room to its stored form.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <returns>The stored form.</returns>
    internal static StoredRoom FromRoom(WormholeRoom room)
        => new(room.Link.ToString(), room.WriterToken, room.CreatedAt, room.ExpiresAt, (int)room.DownloadLimit, room.Files);

    /// <summary>
    /// Converts the stored form back to a room.
    /// </summary>
    /// <returns>The room.</returns>
    /// <exception cref="FormatException">Thrown when the share link is malformed.</exception>
    internal WormholeRoom ToRoom()
        => new(WormholeLink.Parse(Link), WriterToken, CreatedAt, ExpiresAt, (WormholeDownloadLimit)DownloadLimit, Files);
}

/// <summary>
/// Reads and writes the JSON of the history file.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    WriteIndented = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(IReadOnlyList<StoredRoom>))]
internal sealed partial class HistoryJsonContext : JsonSerializerContext;
