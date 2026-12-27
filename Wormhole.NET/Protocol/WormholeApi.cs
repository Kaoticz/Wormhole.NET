using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Wormhole.Cryptography;

namespace Wormhole.Protocol;

/// <summary>
/// The internal API of the Wormhole website.
/// </summary>
/// <param name="httpClient">The HTTP client used for every request.</param>
/// <param name="retryPolicy">Repeats the requests that are safe to repeat.</param>
internal sealed class WormholeApi(HttpClient httpClient, RetryPolicy retryPolicy)
{
    private const string _roomsUrl = "https://wormhole.app/api/room";
    private const string _authorizationScheme = "Bearer";
    private const string _authorizationVersion = "sync-v1";

    private readonly HttpClient _httpClient = httpClient;
    private readonly RetryPolicy _retryPolicy = retryPolicy;

    /// <summary>
    /// Creates an empty room.
    /// </summary>
    /// <param name="readerToken">The reader token of the room.</param>
    /// <param name="salt">The salt of the room.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The new room.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal async Task<CreateRoomResponse> CreateRoomAsync(string readerToken, byte[] salt, CancellationToken cancellationToken)
    {
        var content = CreateContent(new CreateRoomRequest(readerToken, salt), WireJsonContext.Default.CreateRoomRequest);
        var room = await SendAsync(
            HttpMethod.Post,
            "",
            "",
            null,
            content,
            WireJsonContext.Default.CreateRoomResponse,
            cancellationToken: cancellationToken);

        // The ID becomes part of the share link and of later addresses.
        return WormholeLink.IsRoomId(room.Id)
            ? room
            : throw new WormholeProtocolException("Wormhole sent an unexpected room ID.");
    }

    /// <summary>
    /// Gets the salt of a room.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The salt.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal async Task<byte[]> GetSaltAsync(string roomId, CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            HttpMethod.Get,
            roomId,
            "/salt",
            null,
            null,
            WireJsonContext.Default.SaltResponse,
            cancellationToken: cancellationToken);

        return response.Salt.Length is RoomKeys.KeyLength
            ? response.Salt
            : throw new WormholeProtocolException("Wormhole sent an unexpected salt.");
    }

    /// <summary>
    /// Gets the state of a room.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="token">The reader or writer token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The state.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task<RoomResponse> GetRoomAsync(string roomId, string token, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Get, roomId, "", token, null, WireJsonContext.Default.RoomResponse, cancellationToken: cancellationToken);

    /// <summary>
    /// Tells Wormhole that the uploader is still there.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="writerToken">The writer token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task SignalUploaderOnlineAsync(string roomId, string writerToken, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Patch, roomId, "/uploader-online", writerToken, null, cancellationToken);

    /// <summary>
    /// Sends the file list of a room.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="writerToken">The writer token.</param>
    /// <param name="request">The file list.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task SetFileListAsync(string roomId, string writerToken, SetFileListRequest request, CancellationToken cancellationToken)
        => SendAsync(
            HttpMethod.Patch,
            roomId,
            "",
            writerToken,
            CreateContent(request, WireJsonContext.Default.SetFileListRequest),
            cancellationToken);

    /// <summary>
    /// Changes the expiry of a room.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="writerToken">The writer token.</param>
    /// <param name="lifetime">The lifetime, or <see langword="null"/> to leave it unchanged.</param>
    /// <param name="downloadLimit">The download limit, or <see langword="null"/> to leave it unchanged.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task SetExpirationAsync(
        string roomId,
        string writerToken,
        WormholeRoomLifetime? lifetime,
        WormholeDownloadLimit? downloadLimit,
        CancellationToken cancellationToken)
    {
        var request = new SetExpirationRequest((int?)lifetime, (int?)downloadLimit);
        var content = CreateContent(request, WireJsonContext.Default.SetExpirationRequest);

        return SendAsync(HttpMethod.Patch, roomId, "/expiration", writerToken, content, cancellationToken);
    }

    /// <summary>
    /// Gets a place to upload pieces to.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="writerToken">The writer token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The place, which takes one piece at a time.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal async Task<UploadAuthorization> AuthorizeUploadAsync(string roomId, string writerToken, CancellationToken cancellationToken)
    {
        var content = CreateContent(new AuthorizeUploadRequest(1), WireJsonContext.Default.AuthorizeUploadRequest);
        var authorizations = await SendAsync(
            HttpMethod.Post,
            roomId,
            "/b2/auth-upload",
            writerToken,
            content,
            WireJsonContext.Default.UploadAuthorizationArray,
            cancellationToken: cancellationToken);

        return authorizations is [var authorization, ..]
            ? authorization
            : throw new WormholeProtocolException("Wormhole did not say where to upload the files.");
    }

    /// <summary>
    /// Ends an upload, which makes the room's files available.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="writerToken">The writer token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task FinishUploadAsync(string roomId, string writerToken, CancellationToken cancellationToken)
        => SendAsync(
            HttpMethod.Post,
            roomId,
            "/b2/finish-upload",
            writerToken,
            CreateContent(new FinishUploadRequest(true), WireJsonContext.Default.FinishUploadRequest),
            cancellationToken);

    /// <summary>
    /// Uses up one download to get permission to read the room's files. The request is never repeated.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="readerToken">The reader token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The permission, which covers every file.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task<DownloadAuthorization> AuthorizeDownloadAsync(string roomId, string readerToken, CancellationToken cancellationToken)
        => SendAsync(
            HttpMethod.Post,
            roomId,
            "/b2/auth-download",
            readerToken,
            null,
            WireJsonContext.Default.DownloadAuthorization,
            false,
            cancellationToken);

    /// <summary>
    /// Deletes a room.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="token">The reader or writer token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    internal Task DeleteRoomAsync(string roomId, string token, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Delete, roomId, "", token, null, cancellationToken);

    /// <summary>
    /// Encodes the body of a request.
    /// </summary>
    /// <typeparam name="T">The type of the body.</typeparam>
    /// <param name="value">The body.</param>
    /// <param name="typeInfo">How the body is written.</param>
    /// <returns>The encoded body.</returns>
    private static byte[] CreateContent<T>(T value, JsonTypeInfo<T> typeInfo)
        => JsonSerializer.SerializeToUtf8Bytes(value, typeInfo);

    /// <summary>
    /// Turns a refused request into the matching error.
    /// </summary>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="exception">The refused request.</param>
    /// <returns>The error.</returns>
    private static WormholeException CreateException(string roomId, HttpRequestException exception)
        => exception.StatusCode switch
        {
            HttpStatusCode.Gone or HttpStatusCode.NotFound => new WormholeRoomGoneException(roomId, exception),
            HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => new WormholeInvalidKeyException(roomId, exception),
            _ => new WormholeProtocolException($"Wormhole refused the request (status {(int?)exception.StatusCode}).", exception)
        };

    /// <summary>
    /// Sends a request whose response has no useful body.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="path">The path below the room.</param>
    /// <param name="token">The reader or writer token.</param>
    /// <param name="content">The body, if there is one.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    private Task SendAsync(HttpMethod method, string roomId, string path, string token, byte[]? content, CancellationToken cancellationToken)
        => SendAsync(method, roomId, path, token, content, (_, _) => Task.FromResult(true), true, cancellationToken);

    /// <summary>
    /// Sends a request and reads its JSON response.
    /// </summary>
    /// <typeparam name="T">The type of the response.</typeparam>
    /// <param name="method">The HTTP method.</param>
    /// <param name="roomId">The ID of the room, or an empty text to create one.</param>
    /// <param name="path">The path below the room.</param>
    /// <param name="token">The reader or writer token, if the request needs one.</param>
    /// <param name="content">The body, if there is one.</param>
    /// <param name="responseType">How the response is read.</param>
    /// <param name="canRepeat">Whether the request may be repeated after a transient failure.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    private Task<T> SendAsync<T>(
        HttpMethod method,
        string roomId,
        string path,
        string? token,
        byte[]? content,
        JsonTypeInfo<T> responseType,
        bool canRepeat = true,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            method,
            roomId,
            path,
            token,
            content,
            async (x, attemptToken) => await x.ReadFromJsonAsync(responseType, attemptToken) ?? throw new JsonException("The response is empty."),
            canRepeat,
            cancellationToken);
    }

    /// <summary>
    /// Sends a request and turns failures into the matching error.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="method">The HTTP method.</param>
    /// <param name="roomId">The ID of the room, or an empty text to create one.</param>
    /// <param name="path">The path below the room.</param>
    /// <param name="token">The reader or writer token, if the request needs one.</param>
    /// <param name="content">The body, if there is one.</param>
    /// <param name="read">Reads the response.</param>
    /// <param name="canRepeat">Whether the request may be repeated after a transient failure.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The result.</returns>
    /// <exception cref="WormholeException">Thrown when the request fails.</exception>
    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string roomId,
        string path,
        string? token,
        byte[]? content,
        Func<HttpContent, CancellationToken, Task<T>> read,
        bool canRepeat,
        CancellationToken cancellationToken)
    {
        try
        {
            return canRepeat
                ? await _retryPolicy.RunAsync(SendOnceAsync, cancellationToken)
                : await RetryPolicy.RunOnceAsync(SendOnceAsync, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw CreateException(roomId, ex);
        }
        catch (JsonException ex)
        {
            throw new WormholeProtocolException("Wormhole sent an unexpected response.", ex);
        }

        async Task<T> SendOnceAsync(CancellationToken attemptToken)
        {
            using var request = new HttpRequestMessage(method, roomId.Length is 0 ? _roomsUrl : $"{_roomsUrl}/{roomId}{path}");

            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue(_authorizationScheme, $"{_authorizationVersion} {token}");

            if (content is not null)
            {
                request.Content = new ByteArrayContent(content);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(MediaTypeNames.Application.Json);
            }

            using var response = await _httpClient.SendAsync(request, attemptToken);
            response.EnsureSuccessStatusCode();

            return await read(response.Content, attemptToken);
        }
    }
}
