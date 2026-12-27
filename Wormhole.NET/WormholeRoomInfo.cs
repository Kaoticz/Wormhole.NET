namespace Wormhole;

/// <summary>
/// What any valid share link reveals about a room.
/// </summary>
/// <param name="RoomId">The ID of the room.</param>
/// <param name="Files">The files in the room. Empty when the uploader has not sent the file list yet.</param>
/// <param name="ExpiresAt">When the lifetime of the room ends.</param>
/// <param name="DownloadLimit">How many downloads the room allows in total.</param>
/// <param name="RemainingDownloads">How many downloads are left.</param>
/// <param name="UploadState">How far the upload has got.</param>
public sealed record WormholeRoomInfo(
    string RoomId,
    IReadOnlyList<WormholeRoomFile> Files,
    DateTimeOffset ExpiresAt,
    int DownloadLimit,
    int RemainingDownloads,
    WormholeUploadState UploadState);
