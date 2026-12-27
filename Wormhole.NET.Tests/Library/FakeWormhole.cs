using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Wormhole.Cryptography;
using Wormhole.Torrents;

namespace Wormhole.Tests.Library;

/// <summary>
/// An in-memory stand-in for Wormhole and Backblaze that behaves as recorded from the real services.
/// </summary>
internal sealed class FakeWormhole : HttpMessageHandler
{
    private const string _uploadHost = "upload.example";
    private const string _downloadHost = "download.example";
    private const string _downloadToken = "download-token";

    private readonly Lock _lock = new();
    private readonly List<string> _requests = [];

    /// <summary>
    /// Gets a client that talks to this service and doesn't wait between attempts.
    /// </summary>
    internal WormholeClient Client { get; }

    /// <summary>
    /// Gets the rooms by ID.
    /// </summary>
    internal Dictionary<string, FakeRoom> Rooms { get; } = [];

    /// <summary>
    /// Gets or sets the largest upload in bytes that the service stores.
    /// </summary>
    internal long MaxCloudSize { get; set; } = 5_500_000_000;

    /// <summary>
    /// Gets or sets a replacement for the normal response. It receives the method and path, and returns
    /// <see langword="null"/> to let the request through.
    /// </summary>
    internal Func<string, HttpResponseMessage?>? Intercept { get; set; }

    /// <summary>
    /// Gets the method and path of every request so far.
    /// </summary>
    internal IReadOnlyList<string> Requests
    {
        get
        {
            lock (_lock)
                return _requests.ToArray();
        }
    }

    /// <summary>
    /// Initializes the service without rooms.
    /// </summary>
    internal FakeWormhole()
        => Client = new WormholeClient(new HttpClient(this), TimeSpan.Zero);

    /// <summary>
    /// Counts the requests whose method and path contain a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of requests.</returns>
    internal int CountRequests(string text)
        => Requests.Count(x => x.Contains(text));

    /// <summary>
    /// Stores a finished room, encrypted like the website does.
    /// </summary>
    /// <param name="files">The path and contents of each file.</param>
    /// <returns>The share link and the room.</returns>
    internal async Task<(WormholeLink Link, FakeRoom Room)> AddRoomAsync(params (string Path, byte[] Data)[] files)
    {
        var secretKey = RandomNumberGenerator.GetBytes(RoomKeys.KeyLength);
        var salt = RandomNumberGenerator.GetBytes(RoomKeys.KeyLength);
        var keys = new RoomKeys(secretKey, salt);
        var link = new WormholeLink($"room{Rooms.Count}", Base64Url.EncodeToString(secretKey));
        using var contents = new MemoryStream();
        var torrentFiles = new List<TorrentFile>();

        foreach (var (path, data) in files)
        {
            var encrypted = await TestData.EncryptAsync(data, secretKey, RandomNumberGenerator.GetBytes(ContentCipher.SaltLength));
            torrentFiles.Add(new TorrentFile(path, encrypted.Length, contents.Length));
            contents.Write(encrypted);
        }

        var pieces = contents
            .ToArray()
            .Chunk(PieceLayout.Create(contents.Length).PieceLength)
            .ToArray();
        var (torrent, _) = RoomTorrent.Write(
            torrentFiles,
            PieceLayout.Create(contents.Length),
            pieces
                .Select(SHA1.HashData)
                .ToArray(),
            DateTimeOffset.UtcNow);

        var room = new FakeRoom
        {
            ReaderToken = keys.ReaderToken,
            Salt = Convert.ToBase64String(salt),
            EncryptedTorrentFile = Convert.ToBase64String(FileListCipher.Encrypt(torrent, keys.FileListKey)),
            CloudState = "uploaded"
        };

        foreach (var (index, piece) in pieces.Index())
            room.Pieces[index] = piece;

        Rooms[link.RoomId] = room;
        return (link, room);
    }

    /// <summary>
    /// Answers a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var line = $"{request.Method} {uri.AbsolutePath}";
        var body = request.Content is null
            ? Array.Empty<byte>()
            : await request.Content.ReadAsByteArrayAsync(cancellationToken);

        lock (_lock)
            _requests.Add(line);

        if (Intercept?.Invoke(line) is { } response)
            return response;

        lock (_lock)
        {
            return uri.Host switch
            {
                "wormhole.app" => AnswerApi(request, uri.AbsolutePath, body),
                _uploadHost => StorePiece(request, body),
                _downloadHost => ReadPiece(request, uri.AbsolutePath),
                _ => new HttpResponseMessage(HttpStatusCode.BadGateway)
            };
        }
    }

    /// <summary>
    /// Answers with JSON.
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage Json(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>
    /// Answers a request to the website's API.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="path">The path of the request.</param>
    /// <param name="body">The body of the request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage AnswerApi(HttpRequestMessage request, string path, byte[] body)
    {
        var parts = path
            .Trim('/')
            .Split('/');
        var json = body.Length > 0 ? JsonNode.Parse(body) : null;

        if (parts.Length is 2)
            return CreateRoom(json);

        if (!Rooms.TryGetValue(parts[2], out var room))
            return new HttpResponseMessage(HttpStatusCode.NotFound);

        if (room.IsGone)
            return new HttpResponseMessage(HttpStatusCode.Gone);

        var action = $"{request.Method} {string.Join('/', parts.Skip(3))}";

        if (action is "GET salt")
            return Json(new JsonObject { ["salt"] = room.Salt }.ToJsonString());

        var token = request.Headers.Authorization?.Parameter;
        var isWriter = token == $"sync-v1 {room.WriterToken}";

        if (!isWriter && (token != $"sync-v1 {room.ReaderToken}" || !IsReaderAction(action)))
            return new HttpResponseMessage(HttpStatusCode.Forbidden);

        switch (action)
        {
            case "GET ":
                return Json(DescribeRoom(room).ToJsonString());
            case "DELETE ":
                room.IsDeleted = true;
                return Json("{}");
            case "PATCH ":
                room.EncryptedTorrentFile = json?["encryptedTorrentFile"]?.GetValue<string>();
                return Json("{}");
            case "PATCH uploader-online":
                room.CloudState = room.CloudState is "sender-left" ? "not-started" : room.CloudState;
                return Json("{}");
            case "PATCH expiration":
                room.Lifetime = json?["lifetime"]?.GetValue<int>() ?? room.Lifetime;
                room.MaxDownloads = json?["maxDownloads"]?.GetValue<int>() ?? room.MaxDownloads;
                return Json("{}");
            case "POST b2/auth-upload" when room.CloudState is "not-started" or "uploading":
                room.CloudState = "uploading";
                return Json($$"""[{"uploadUrl":"https://{{_uploadHost}}/{{Guid.NewGuid()}}","authorizationToken":"upload-token"}]""");
            case "POST b2/finish-upload" when room.CloudState is "uploading":
                room.CloudState = "uploaded";
                return Json("{}");
            case "POST b2/auth-download" when room.CloudState is "uploaded":
                room.UsedDownloads++;
                return Json($$"""{"downloadUrl":"https://{{_downloadHost}}","authorizationToken":"{{_downloadToken}}"}""");
            default:
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }
    }

    /// <summary>
    /// Checks whether a reader token is enough for a request.
    /// </summary>
    /// <param name="action">The method and the path below the room.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool IsReaderAction(string action)
        => action is "GET " or "DELETE " or "POST b2/auth-download";

    /// <summary>
    /// Describes a room like the real service.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <returns>The description.</returns>
    private static JsonObject DescribeRoom(FakeRoom room)
        => new()
        {
            ["encryptedTorrentFile"] = room.EncryptedTorrentFile,
            ["cloudState"] = room.CloudState,
            ["expiresAtTimestampMs"] = room.ExpiresAt.ToUnixTimeMilliseconds(),
            ["lifetime"] = room.Lifetime,
            ["maxDownloads"] = room.MaxDownloads,
            ["remainingDownloads"] = room.MaxDownloads - room.UsedDownloads
        };

    /// <summary>
    /// Creates an empty room.
    /// </summary>
    /// <param name="json">The body of the request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage CreateRoom(JsonNode? json)
    {
        var id = $"room{Rooms.Count}";
        var room = new FakeRoom
        {
            ReaderToken = json?["readerToken"]?.GetValue<string>() ?? "",
            Salt = json?["salt"]?.GetValue<string>() ?? ""
        };
        Rooms[id] = room;

        var response = DescribeRoom(room);
        response["id"] = id;
        response["writerToken"] = room.WriterToken;
        response["maxCloudSize"] = MaxCloudSize;

        return Json(response.ToJsonString());
    }

    /// <summary>
    /// Stores a piece after checking its hash.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="body">The contents of the piece.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage StorePiece(HttpRequestMessage request, byte[] body)
    {
        var name = request.Headers
            .GetValues("X-Bz-File-Name")
            .Single()
            .Split('/');
        var hash = request.Headers.GetValues("X-Bz-Content-Sha1");

        if (hash.Single() != Convert.ToHexStringLower(SHA1.HashData(body)))
            return new HttpResponseMessage(HttpStatusCode.BadRequest);

        Rooms[name[0]].Pieces[int.Parse(name[1])] = body;
        return Json("{}");
    }

    /// <summary>
    /// Sends the requested range of a piece.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="path">The path of the request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage ReadPiece(HttpRequestMessage request, string path)
    {
        var parts = path.Split('/');

        if (request.Headers.GetValues("Authorization").Single() != _downloadToken)
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);

        if (!Rooms.TryGetValue(parts[^2], out var room) || !room.Pieces.TryGetValue(int.Parse(parts[^1]), out var piece))
            return new HttpResponseMessage(HttpStatusCode.NotFound);

        var range = request.Headers.Range?.Ranges.Single() ?? new RangeItemHeaderValue(0, piece.Length - 1);
        var from = (int)(range.From ?? 0);
        var to = (int)(range.To ?? piece.Length - 1);

        var data = piece[from..(to + 1)];
        var statusCode = data.Length == piece.Length ? HttpStatusCode.OK : HttpStatusCode.PartialContent;

        return new HttpResponseMessage(statusCode) { Content = new ByteArrayContent(data) };
    }
}
