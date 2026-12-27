using Wormhole.Torrents;

namespace Wormhole.Protocol;

/// <summary>
/// Reads part of the joined encrypted files of a room, continuing where it stopped after network failures.
/// </summary>
internal sealed class RoomContentStream : Stream
{
    private static readonly TimeSpan _stallTimeout = TimeSpan.FromMinutes(1);

    private readonly PieceStorage _storage;
    private readonly RetryPolicy _retryPolicy;
    private readonly DownloadAuthorization _authorization;
    private readonly string _roomId;
    private readonly PieceLayout _layout;
    private readonly long _end;
    private long _position;
    private long _responseEnd;
    private HttpResponseMessage? _response;
    private Stream? _body;

    /// <inheritdoc />
    public override bool CanRead
        => true;

    /// <inheritdoc />
    public override bool CanSeek
        => false;

    /// <inheritdoc />
    public override bool CanWrite
        => false;

    /// <inheritdoc />
    public override long Length
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    /// Initializes the stream without contacting the storage.
    /// </summary>
    /// <param name="storage">The storage that holds the pieces.</param>
    /// <param name="retryPolicy">Repeats the reads that fail.</param>
    /// <param name="authorization">The permission to download.</param>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="layout">How the joined files are cut into pieces.</param>
    /// <param name="start">The first byte to read.</param>
    /// <param name="end">The byte to stop before.</param>
    internal RoomContentStream(
        PieceStorage storage,
        RetryPolicy retryPolicy,
        DownloadAuthorization authorization,
        string roomId,
        PieceLayout layout,
        long start,
        long end)
    {
        _storage = storage;
        _retryPolicy = retryPolicy;
        _authorization = authorization;
        _roomId = roomId;
        _layout = layout;
        _position = start;
        _end = end;
    }

    /// <summary>
    /// Reads the next bytes.
    /// </summary>
    /// <param name="buffer">Receives the bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>How many bytes were read, or zero at the end.</returns>
    /// <exception cref="WormholeException">Thrown when the storage refuses the request or keeps failing.</exception>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => _position == _end || buffer.IsEmpty
            ? 0
            : await _retryPolicy.RunAsync(x => ReadOnceAsync(buffer, x), cancellationToken);

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override int Read(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            CloseResponse();

        base.Dispose(disposing);
    }

    /// <summary>
    /// Reads the next bytes, giving up on the current response when it fails or stalls.
    /// </summary>
    /// <param name="buffer">Receives the bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>How many bytes were read.</returns>
    /// <exception cref="IOException">Thrown when the response ends too early.</exception>
    /// <exception cref="HttpRequestException">Thrown when the storage cannot be reached or is failing.</exception>
    /// <exception cref="WormholeException">Thrown when the storage refuses the request.</exception>
    private async Task<int> ReadOnceAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        using var stallSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stallSource.CancelAfter(_stallTimeout);

        try
        {
            var body = _body ?? await OpenBodyAsync(stallSource.Token);
            var count = (int)Math.Min(buffer.Length, _responseEnd - _position);
            var read = await body.ReadAsync(buffer[..count], stallSource.Token);

            if (read is 0)
                throw new IOException("The storage closed the connection too early.");

            _position += read;

            if (_position == _responseEnd)
                CloseResponse();

            return read;
        }
        catch
        {
            CloseResponse();
            throw;
        }
    }

    /// <summary>
    /// Requests the rest of the current piece, up to the end of the stream.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The body of the response.</returns>
    /// <exception cref="HttpRequestException">Thrown when the storage cannot be reached or is failing.</exception>
    /// <exception cref="WormholeException">Thrown when the storage refuses the request.</exception>
    private async Task<Stream> OpenBodyAsync(CancellationToken cancellationToken)
    {
        var index = (int)(_position / _layout.PieceLength);
        var offset = (int)(_position % _layout.PieceLength);
        var length = (int)Math.Min(_layout.GetPieceLength(index) - offset, _end - _position);

        _response = await _storage.OpenAsync(_authorization, _roomId, index, offset, length, cancellationToken);
        _responseEnd = _position + length;
        _body = await _response.Content.ReadAsStreamAsync(cancellationToken);

        return _body;
    }

    /// <summary>
    /// Discards the current response, so the next read starts another one.
    /// </summary>
    private void CloseResponse()
    {
        _response?.Dispose();
        _response = null;
        _body = null;
    }
}
