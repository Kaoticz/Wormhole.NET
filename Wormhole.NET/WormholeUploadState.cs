namespace Wormhole;

/// <summary>
/// How far the upload of a room has got.
/// </summary>
public enum WormholeUploadState
{
    /// <summary>
    /// Nothing was uploaded yet.
    /// </summary>
    NotStarted,

    /// <summary>
    /// The files are being uploaded.
    /// </summary>
    Uploading,

    /// <summary>
    /// The files are stored and can be downloaded.
    /// </summary>
    Uploaded,

    /// <summary>
    /// The files are not stored. The upload failed, or it needs a direct transfer.
    /// </summary>
    Failed,

    /// <summary>
    /// The uploader went offline before uploading the files.
    /// </summary>
    SenderLeft
}
