namespace Wormhole.Torrents;

/// <summary>
/// How the joined contents of a room are cut into pieces.
/// </summary>
/// <param name="TotalLength">The size in bytes of the joined encrypted files.</param>
/// <param name="PieceLength">The size in bytes of every piece but the last, which may be smaller.</param>
internal sealed record PieceLayout(long TotalLength, int PieceLength)
{
    private const int _pieceLengthUnit = 16 * 1024;
    private const long _preferredPieceLength = 5_000_000;
    private const double _bytesPerKibibyte = 1024;

    /// <summary>
    /// Gets the number of pieces.
    /// </summary>
    internal int PieceCount
        => checked((int)((TotalLength + PieceLength - 1) / PieceLength));

    /// <summary>
    /// Gets the storage the website counts for the room: every piece at its full length.
    /// </summary>
    internal long CloudSize
        => (long)PieceLength * PieceCount;

    /// <summary>
    /// Picks the same layout as the website: about 5 MB per piece, or more for very large rooms.
    /// </summary>
    /// <param name="totalLength">The size in bytes of the joined encrypted files.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="OverflowException">Thrown when the size is too large to represent.</exception>
    internal static PieceLayout Create(long totalLength)
    {
        var kibibytes = Math.Max(1, totalLength / _bytesPerKibibyte);
        var powerOfTwo = 1L << (int)(Math.Log2(kibibytes) + 0.5);
        var preferred = (Math.Min(_preferredPieceLength, totalLength) + _pieceLengthUnit - 1) / _pieceLengthUnit * _pieceLengthUnit;

        return new PieceLayout(totalLength, checked((int)Math.Max(Math.Max(_pieceLengthUnit, powerOfTwo), preferred)));
    }

    /// <summary>
    /// Gets the size of one piece.
    /// </summary>
    /// <param name="index">The position of the piece.</param>
    /// <returns>The size in bytes.</returns>
    internal int GetPieceLength(int index)
        => (int)Math.Min(PieceLength, TotalLength - ((long)index * PieceLength));
}
