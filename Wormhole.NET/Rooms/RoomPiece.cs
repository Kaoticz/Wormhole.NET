using System.Buffers;
using System.Security.Cryptography;

namespace Wormhole.Rooms;

/// <summary>
/// A piece of a room's encrypted contents, held in a pooled buffer.
/// </summary>
/// <param name="index">The position of the piece.</param>
/// <param name="buffer">The pooled buffer, which the piece takes over.</param>
/// <param name="length">How much of the buffer the piece fills.</param>
internal sealed class RoomPiece(int index, byte[] buffer, int length) : IDisposable
{
    private readonly byte[] _buffer = buffer;
    private readonly int _length = length;

    /// <summary>
    /// Gets the position of the piece.
    /// </summary>
    internal int Index { get; } = index;

    /// <summary>
    /// Gets the contents. They are only valid until the piece is disposed.
    /// </summary>
    internal ReadOnlyMemory<byte> Data
        => _buffer.AsMemory(0, _length);

    /// <summary>
    /// Returns the buffer to the pool. Call it once.
    /// </summary>
    public void Dispose()
        => ArrayPool<byte>.Shared.Return(_buffer);

    /// <summary>
    /// Hashes the piece.
    /// </summary>
    /// <returns>The SHA-1 hash.</returns>
    internal byte[] ComputeHash()
        => SHA1.HashData(Data.Span);
}
