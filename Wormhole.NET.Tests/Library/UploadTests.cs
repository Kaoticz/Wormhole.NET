using System.Net;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests uploading files and changing the expiry of owned rooms.
/// </summary>
public sealed class UploadTests : IDisposable
{
    private readonly FakeWormhole _wormhole = new();
    private readonly TemporaryDirectory _directory = new();

    /// <summary>
    /// Deletes the local files.
    /// </summary>
    public void Dispose()
        => _directory.Dispose();

    /// <summary>
    /// Uploads a folder and downloads it again, byte for byte.
    /// </summary>
    [Test]
    public async Task FolderSurvivesRoundTripAsync()
    {
        var sizes = new[] { 0, 1, 65_518, 65_519, 65_520, 11_000_000 };

        foreach (var size in sizes)
            _directory.WriteFile($"source/sub{size % 2}/{size}.bin", TestData.CreateBytes(size));

        _directory.WriteFile("source/.hidden", [1]);
        var progress = new ProgressRecorder();

        var room = await _wormhole.Client.UploadAsync(WormholeFile.FromDirectory(_directory.GetPath("source")), progress: progress);
        await _wormhole.Client.DownloadAsync(room.Link, _directory.GetPath("copy"));

        foreach (var size in sizes)
        {
            var copy = await File.ReadAllBytesAsync(_directory.GetPath($"copy/source/sub{size % 2}/{size}.bin"));
            await Assert.That(copy.AsSpan().SequenceEqual(TestData.CreateBytes(size))).IsTrue();
        }

        await Assert.That(room.Files).Count().IsEqualTo(sizes.Length + 1);
        await Assert.That(_wormhole.Rooms[room.Link.RoomId].Pieces).Count().IsEqualTo(3);
        await Assert.That(_wormhole.CountRequests("auth-upload")).IsLessThanOrEqualTo(3);

        foreach (var stage in new[] { WormholeTransferStage.Preparing, WormholeTransferStage.Uploading })
        {
            var last = progress.Reports.Last(x => x.Stage == stage);
            await Assert.That(last.CompletedBytes).IsEqualTo(last.TotalBytes);
        }
    }

    /// <summary>
    /// Uploads a room of empty files, which still has contents: the headers.
    /// </summary>
    [Test]
    public async Task UploadsEmptyFileAsync()
    {
        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("empty.txt", 0, () => new MemoryStream())]);
        var info = await _wormhole.Client.GetRoomInfoAsync(room.Link);

        await Assert.That(info.Files.SequenceEqual([new WormholeRoomFile("empty.txt", 0)])).IsTrue();
        await Assert.That(info.UploadState).IsEqualTo(WormholeUploadState.Uploaded);
    }

    /// <summary>
    /// Sets the chosen expiry and returns what the service holds.
    /// </summary>
    [Test]
    public async Task UploadSetsExpiryAsync()
    {
        var file = WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]));

        var room = await _wormhole.Client.UploadAsync([file], WormholeRoomLifetime.TwoHours, WormholeDownloadLimit.Five);
        var stored = _wormhole.Rooms[room.Link.RoomId];

        await Assert.That(stored.Lifetime).IsEqualTo(7200);
        await Assert.That(stored.MaxDownloads).IsEqualTo(5);
        await Assert.That(room.DownloadLimit).IsEqualTo(WormholeDownloadLimit.Five);
        await Assert.That(room.WriterToken).IsEqualTo(stored.WriterToken);
        await Assert.That(room.ExpiresAt - room.CreatedAt).IsEqualTo(TimeSpan.FromHours(2));
        await Assert.That(room.ExpiresAt.ToUnixTimeMilliseconds()).IsEqualTo(stored.ExpiresAt.ToUnixTimeMilliseconds());
    }

    /// <summary>
    /// Keeps secrets out of the text of a room.
    /// </summary>
    [Test]
    public async Task RoomTextHasNoSecretsAsync()
    {
        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]))]);

        await Assert.That(room.ToString()).DoesNotContain(room.WriterToken);
        await Assert.That(room.ToString()).DoesNotContain(room.Link.SecretKey);
    }

    /// <summary>
    /// Refuses an upload over the server limit, says both sizes and deletes the room.
    /// </summary>
    [Test]
    public async Task TooLargeUploadIsRefusedAsync()
    {
        _wormhole.MaxCloudSize = 20_000;
        var file = WormholeFile.FromStream("a.bin", 30_000, () => throw new InvalidOperationException("The file must not be read."));

        var exception = await Assert.That(() => _wormhole.Client.UploadAsync([file])).Throws<WormholeUploadTooLargeException>();

        await Assert.That(exception?.Size).IsEqualTo(32_768);
        await Assert.That(exception?.MaximumSize).IsEqualTo(20_000);
        await Assert.That(_wormhole.Rooms["room0"].IsDeleted).IsTrue();
    }

    /// <summary>
    /// Stops before sending a piece that changed after it was hashed, and deletes the room.
    /// </summary>
    /// <param name="secondLength">The length of the file when it is read again.</param>
    [Test]
    [Arguments(100)]
    [Arguments(99)]
    [Arguments(101)]
    public async Task ChangedFileIsNotSentAsync(int secondLength)
    {
        var opened = 0;
        var file = WormholeFile.FromStream("a.bin", 100, () => new MemoryStream(opened++ is 0 ? new byte[100] : TestData.CreateBytes(secondLength)));

        await Assert.That(() => _wormhole.Client.UploadAsync([file])).Throws<IOException>();

        await Assert.That(_wormhole.Rooms["room0"].Pieces).IsEmpty();
        await Assert.That(_wormhole.Rooms["room0"].IsDeleted).IsTrue();
    }

    /// <summary>
    /// Asks for another upload address after one fails.
    /// </summary>
    /// <param name="statusCode">How the storage fails.</param>
    [Test]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    [Arguments(HttpStatusCode.Unauthorized)]
    public async Task FailedPieceUsesAnotherAddressAsync(HttpStatusCode statusCode)
    {
        var failures = 0;
        _wormhole.Intercept = x => x.StartsWith("POST /", StringComparison.Ordinal) && !x.Contains("/api/") && failures++ is 0 ? new HttpResponseMessage(statusCode) : null;

        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]))]);

        await Assert.That(_wormhole.CountRequests("auth-upload")).IsEqualTo(2);
        await Assert.That(_wormhole.Rooms[room.Link.RoomId].Pieces).Count().IsEqualTo(1);
    }

    /// <summary>
    /// Reports the original error and deletes the room when the storage keeps failing.
    /// </summary>
    [Test]
    public async Task FailedUploadDeletesRoomAsync()
    {
        _wormhole.Intercept = x => x.StartsWith("POST /", StringComparison.Ordinal) && !x.Contains("/api/") ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : null;
        var file = WormholeFile.FromStream("a.bin", 30_000_000, () => new MemoryStream(new byte[30_000_000]));

        await Assert.That(() => _wormhole.Client.UploadAsync([file])).Throws<WormholeException>();
        await Assert.That(_wormhole.Rooms["room0"].IsDeleted).IsTrue();
    }

    /// <summary>
    /// Deletes the room when the upload is cancelled.
    /// </summary>
    [Test]
    public async Task CancelledUploadDeletesRoomAsync()
    {
        using var source = new CancellationTokenSource();
        var file = WormholeFile.FromStream("a.bin", 6_000_000, () => new MemoryStream(new byte[6_000_000]));

        await Assert.That(() => _wormhole.Client.UploadAsync([file], progress: new CallbackProgress(source.Cancel), cancellationToken: source.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(_wormhole.Rooms["room0"].IsDeleted).IsTrue();
    }

    /// <summary>
    /// Accepts an upload that had ended although the answer was lost.
    /// </summary>
    [Test]
    public async Task LostFinishAnswerIsAcceptedAsync()
    {
        var lost = false;
        _wormhole.Intercept = x =>
        {
            if (lost || !x.Contains("finish-upload"))
                return null;

            lost = true;
            _wormhole.Rooms["room0"].CloudState = "uploaded";
            throw new HttpRequestException("The connection broke.");
        };

        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]))]);

        await Assert.That(await _wormhole.Client.ExistsAsync(room.Link)).IsTrue();
    }

    /// <summary>
    /// Refuses invalid arguments without contacting the service.
    /// </summary>
    [Test]
    public async Task InvalidArgumentsAreRefusedAsync()
    {
        var file = WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]));

        await Assert.That(() => _wormhole.Client.UploadAsync([])).Throws<ArgumentException>();
        await Assert.That(() => _wormhole.Client.UploadAsync([file, file])).Throws<ArgumentException>();
        await Assert.That(() => _wormhole.Client.UploadAsync([file], (WormholeRoomLifetime)1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => _wormhole.Client.UploadAsync([file], downloadLimit: (WormholeDownloadLimit)2)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => WormholeFile.FromStream("../a.txt", 1, () => new MemoryStream())).Throws<ArgumentException>();
        await Assert.That(() => WormholeFile.FromPath(_directory.GetPath("missing.txt"))).Throws<IOException>();
        await Assert.That(_wormhole.Requests).IsEmpty();
    }

    /// <summary>
    /// Changes one part of the expiry and leaves the other alone.
    /// </summary>
    [Test]
    public async Task UpdateExpiryChangesOnePartAsync()
    {
        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]))]);

        var limited = await _wormhole.Client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.Ten);
        var shortened = await _wormhole.Client.UpdateExpiryAsync(limited, WormholeRoomLifetime.OneHour);

        await Assert.That(limited).IsEqualTo(room with { DownloadLimit = WormholeDownloadLimit.Ten });
        await Assert.That(shortened).IsEqualTo(limited with { ExpiresAt = room.CreatedAt.AddHours(1) });
    }

    /// <summary>
    /// Reports a room that the new expiry ended, and arguments or tokens that are wrong.
    /// </summary>
    [Test]
    public async Task UpdateExpiryReportsFailuresAsync()
    {
        var room = await _wormhole.Client.UploadAsync([WormholeFile.FromStream("a.txt", 1, () => new MemoryStream([1]))]);
        _wormhole.Rooms[room.Link.RoomId].UsedDownloads = 5;

        await Assert.That(() => _wormhole.Client.UpdateExpiryAsync(room)).Throws<ArgumentException>();
        await Assert.That(() => _wormhole.Client.UpdateExpiryAsync(room, (WormholeRoomLifetime)5)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => _wormhole.Client.UpdateExpiryAsync(room with { WriterToken = "AAAA" }, WormholeRoomLifetime.OneDay))
            .Throws<WormholeInvalidKeyException>();
        await Assert.That(() => _wormhole.Client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.Five)).Throws<WormholeRoomGoneException>();
    }
}
