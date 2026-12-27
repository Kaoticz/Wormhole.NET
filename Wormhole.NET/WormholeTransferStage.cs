namespace Wormhole;

/// <summary>
/// The step an upload or download is in.
/// </summary>
public enum WormholeTransferStage
{
    /// <summary>
    /// The files are being read to describe the room, before the upload.
    /// </summary>
    Preparing,

    /// <summary>
    /// The files are being uploaded.
    /// </summary>
    Uploading,

    /// <summary>
    /// The files are being downloaded.
    /// </summary>
    Downloading
}
