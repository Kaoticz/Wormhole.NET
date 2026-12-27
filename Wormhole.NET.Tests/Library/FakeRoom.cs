namespace Wormhole.Tests.Library;

/// <summary>
/// A room held by <see cref="FakeWormhole"/>.
/// </summary>
internal sealed class FakeRoom
{
    /// <summary>
    /// Gets the reader token, in base64.
    /// </summary>
    internal required string ReaderToken { get; init; }

    /// <summary>
    /// Gets the salt, in base64.
    /// </summary>
    internal required string Salt { get; init; }

    /// <summary>
    /// Gets the writer token, in base64.
    /// </summary>
    internal string WriterToken { get; } = Convert.ToBase64String(Guid.NewGuid().ToByteArray());

    /// <summary>
    /// Gets when the room was created.
    /// </summary>
    internal DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Gets the stored pieces by position.
    /// </summary>
    internal Dictionary<int, byte[]> Pieces { get; } = [];

    /// <summary>
    /// Gets or sets the encrypted file list, in base64.
    /// </summary>
    internal string? EncryptedTorrentFile { get; set; }

    /// <summary>
    /// Gets or sets the upload state.
    /// </summary>
    internal string CloudState { get; set; } = "sender-left";

    /// <summary>
    /// Gets or sets the lifetime in seconds.
    /// </summary>
    internal int Lifetime { get; set; } = 86400;

    /// <summary>
    /// Gets or sets the download limit.
    /// </summary>
    internal int MaxDownloads { get; set; } = 100;

    /// <summary>
    /// Gets or sets how many downloads were used.
    /// </summary>
    internal int UsedDownloads { get; set; }

    /// <summary>
    /// Gets or sets whether the room was deleted.
    /// </summary>
    internal bool IsDeleted { get; set; }

    /// <summary>
    /// Gets when the lifetime ends.
    /// </summary>
    internal DateTimeOffset ExpiresAt
        => CreatedAt.AddSeconds(Lifetime);

    /// <summary>
    /// Gets whether the room no longer exists.
    /// </summary>
    internal bool IsGone
        => IsDeleted || UsedDownloads >= MaxDownloads || ExpiresAt <= DateTimeOffset.UtcNow;
}
