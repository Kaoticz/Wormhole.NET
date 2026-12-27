namespace Wormhole;

/// <summary>
/// An upload over the size that Wormhole stores. It would need a direct transfer, which is not supported.
/// </summary>
public sealed class WormholeUploadTooLargeException : WormholeException
{
    /// <summary>
    /// Gets the size in bytes of the upload, once encrypted.
    /// </summary>
    public long Size { get; }

    /// <summary>
    /// Gets the largest size in bytes that Wormhole stores.
    /// </summary>
    public long MaximumSize { get; }

    /// <summary>
    /// Initializes the exception.
    /// </summary>
    /// <param name="size">The size in bytes of the upload, once encrypted.</param>
    /// <param name="maximumSize">The largest size in bytes that Wormhole stores.</param>
    internal WormholeUploadTooLargeException(long size, long maximumSize)
        : base($"The upload needs {size} bytes, but Wormhole stores at most {maximumSize} bytes.")
    {
        Size = size;
        MaximumSize = maximumSize;
    }
}
