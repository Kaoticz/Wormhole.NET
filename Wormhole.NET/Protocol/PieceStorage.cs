using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;

namespace Wormhole.Protocol;

/// <summary>
/// The Backblaze storage that holds the pieces of a room.
/// </summary>
/// <param name="httpClient">The HTTP client used for every request.</param>
internal sealed class PieceStorage(HttpClient httpClient)
{
    private const string _bucketName = "socket-dev-prod";
    private const string _authorizationHeader = "Authorization";
    private const string _fileNameHeader = "X-Bz-File-Name";
    private const string _hashHeader = "X-Bz-Content-Sha1";

    private readonly HttpClient _httpClient = httpClient;

    /// <summary>
    /// Uploads one piece, once.
    /// </summary>
    /// <param name="authorization">The place to upload to.</param>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="index">The position of the piece.</param>
    /// <param name="data">The contents of the piece.</param>
    /// <param name="hash">The SHA-1 hash of the piece.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <exception cref="HttpRequestException">Thrown when the storage cannot be reached or refuses the piece.</exception>
    /// <exception cref="IOException">Thrown when the place no longer accepts pieces, so another one is needed.</exception>
    internal async Task UploadAsync(
        UploadAuthorization authorization,
        string roomId,
        int index,
        ReadOnlyMemory<byte> data,
        byte[] hash,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, authorization.UploadUrl);
        request.Headers.TryAddWithoutValidation(_authorizationHeader, authorization.AuthorizationToken);
        request.Headers.TryAddWithoutValidation(_fileNameHeader, $"{roomId}/{index}");
        request.Headers.TryAddWithoutValidation(_hashHeader, Convert.ToHexStringLower(hash));
        request.Content = new ReadOnlyMemoryContent(data);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(MediaTypeNames.Application.Octet);

        using var response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode is HttpStatusCode.Unauthorized)
            throw new IOException("The permission to upload ended.");

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Starts reading part of a piece.
    /// </summary>
    /// <param name="authorization">The permission to download.</param>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="index">The position of the piece.</param>
    /// <param name="offset">The first byte to read.</param>
    /// <param name="length">How many bytes to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response, whose body holds exactly the requested bytes. It is disposed by the caller.</returns>
    /// <exception cref="HttpRequestException">Thrown when the storage cannot be reached or is failing.</exception>
    /// <exception cref="WormholeException">Thrown when the storage refuses the request.</exception>
    internal async Task<HttpResponseMessage> OpenAsync(
        DownloadAuthorization authorization,
        string roomId,
        int index,
        int offset,
        int length,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(authorization.DownloadUrl, $"/file/{_bucketName}/{roomId}/{index}"));
        request.Headers.TryAddWithoutValidation(_authorizationHeader, authorization.AuthorizationToken);
        request.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);

        var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        try
        {
            ThrowIfRefused(roomId, response, length);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Checks that a download response holds the requested bytes.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="response">The response.</param>
    /// <param name="length">How many bytes were requested.</param>
    /// <exception cref="HttpRequestException">Thrown when the storage is failing.</exception>
    /// <exception cref="WormholeException">Thrown when the storage refused the request.</exception>
    private static void ThrowIfRefused(string roomId, HttpResponseMessage response, int length)
    {
        switch (response.StatusCode)
        {
            // The storage answers 200 instead of 206 when the range covers the whole piece.
            case HttpStatusCode.OK or HttpStatusCode.PartialContent when response.Content.Headers.ContentLength == length:
                return;
            case HttpStatusCode.NotFound:
                throw new WormholeRoomGoneException(roomId);
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                throw new WormholeException("The permission to download ended. Starting again uses up another download.");
            case HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError:
                response.EnsureSuccessStatusCode();
                break;
        }

        throw new WormholeProtocolException($"The storage sent an unexpected response (status {(int)response.StatusCode}).");
    }
}
