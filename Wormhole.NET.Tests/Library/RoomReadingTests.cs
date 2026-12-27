using System.Net;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests reading and deleting rooms.
/// </summary>
public sealed class RoomReadingTests
{
    private static readonly byte[] _data = TestData.CreateBytes(1000);
    private readonly FakeWormhole _wormhole = new();

    /// <summary>
    /// Shows the files and expiry of a room without using a download.
    /// </summary>
    [Test]
    public async Task GetRoomInfoShowsFilesAndExpiry()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data), ("folder/empty.txt", Array.Empty<byte>()));
        room.UsedDownloads = 3;

        var info = await _wormhole.CreateClient().GetRoomInfoAsync(link);

        await Assert.That(info.RoomId).IsEqualTo(link.RoomId);
        await Assert.That(info.Files.SequenceEqual([new WormholeRoomFile("a.txt", 1000), new WormholeRoomFile("folder/empty.txt", 0)])).IsTrue();
        await Assert.That(info.ExpiresAt.ToUnixTimeMilliseconds()).IsEqualTo(room.ExpiresAt.ToUnixTimeMilliseconds());
        await Assert.That(info.DownloadLimit).IsEqualTo(100);
        await Assert.That(info.RemainingDownloads).IsEqualTo(97);
        await Assert.That(info.UploadState).IsEqualTo(WormholeUploadState.Uploaded);
        await Assert.That(room.UsedDownloads).IsEqualTo(3);
    }

    /// <summary>
    /// Shows a room whose file list was not sent yet.
    /// </summary>
    [Test]
    public async Task GetRoomInfoShowsUnfinishedRoom()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data));
        room.EncryptedTorrentFile = null;
        room.CloudState = "not-started";

        var info = await _wormhole.CreateClient().GetRoomInfoAsync(link);

        await Assert.That(info.Files).IsEmpty();
        await Assert.That(info.UploadState).IsEqualTo(WormholeUploadState.NotStarted);
    }

    /// <summary>
    /// Tells a room that is gone or never existed apart from one that exists.
    /// </summary>
    [Test]
    public async Task GoneRoomsAreReported()
    {
        var client = _wormhole.CreateClient();
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data));
        var unknownLink = new WormholeLink("unknown", link.SecretKey);

        await Assert.That(await client.ExistsAsync(link)).IsTrue();
        room.IsDeleted = true;

        await Assert.That(await client.ExistsAsync(link)).IsFalse();
        await Assert.That(await client.ExistsAsync(unknownLink)).IsFalse();
        await Assert.That(() => client.GetRoomInfoAsync(link)).Throws<WormholeRoomGoneException>();
        await Assert.That(() => client.GetRoomInfoAsync(unknownLink)).Throws<WormholeRoomGoneException>();
        await Assert.That(() => client.DeleteAsync(link)).Throws<WormholeRoomGoneException>();
    }

    /// <summary>
    /// Reports a wrong secret key without repeating it.
    /// </summary>
    [Test]
    public async Task WrongKeyIsReported()
    {
        var client = _wormhole.CreateClient();
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data));
        var wrongLink = new WormholeLink(link.RoomId, "AAECAwQFBgcICQoLDA0ODw");

        var exception = await Assert.That(() => client.GetRoomInfoAsync(wrongLink)).Throws<WormholeInvalidKeyException>();
        await Assert.That(() => client.DeleteAsync(wrongLink)).Throws<WormholeInvalidKeyException>();

        await Assert.That(exception?.ToString()).DoesNotContain(wrongLink.SecretKey);
        await Assert.That(room.IsDeleted).IsFalse();
    }

    /// <summary>
    /// Deletes a room with nothing but its share link.
    /// </summary>
    [Test]
    public async Task DeleteRemovesRoom()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data));

        await _wormhole.CreateClient().DeleteAsync(link);

        await Assert.That(room.IsDeleted).IsTrue();
    }

    /// <summary>
    /// Reports responses that don't follow the known protocol.
    /// </summary>
    /// <param name="response">The unexpected response.</param>
    [Test]
    [Arguments("")]
    [Arguments("null")]
    [Arguments("<html>")]
    [Arguments("{}")]
    [Arguments("{\"salt\":null}")]
    [Arguments("{\"salt\":\"AAAA\"}")]
    public async Task UnexpectedResponseIsReported(string response)
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", _data));
        _wormhole.Intercept = _ => FakeWormhole.Json(response);

        await Assert.That(() => _wormhole.CreateClient().GetRoomInfoAsync(link)).Throws<WormholeProtocolException>();
    }

    /// <summary>
    /// Reports an upload state that isn't known.
    /// </summary>
    [Test]
    public async Task UnknownUploadStateIsReported()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", _data));
        room.CloudState = "teleporting";

        await Assert.That(() => _wormhole.CreateClient().GetRoomInfoAsync(link)).Throws<WormholeProtocolException>();
    }

    /// <summary>
    /// Repeats requests after server errors, and gives up in the end.
    /// </summary>
    /// <param name="failures">How many requests fail.</param>
    /// <param name="succeeds">Whether the call works in the end.</param>
    [Test]
    [Arguments(4, true)]
    [Arguments(5, false)]
    public async Task ServerErrorsAreRetried(int failures, bool succeeds)
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", _data));
        _wormhole.Intercept = _ => failures-- > 0 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : null;
        var client = _wormhole.CreateClient();

        if (succeeds)
            await Assert.That(await client.ExistsAsync(link)).IsTrue();
        else
            await Assert.That(() => client.ExistsAsync(link)).Throws<WormholeException>();
    }

    /// <summary>
    /// Reports a lost connection as a failure of Wormhole.
    /// </summary>
    [Test]
    public async Task NetworkErrorIsWrapped()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", _data));
        _wormhole.Intercept = _ => throw new HttpRequestException("No network.");

        var exception = await Assert.That(() => _wormhole.CreateClient().ExistsAsync(link)).Throws<WormholeException>();

        await Assert.That(exception?.InnerException).IsTypeOf<HttpRequestException>();
    }

    /// <summary>
    /// Lets a cancellation reach the caller.
    /// </summary>
    [Test]
    public async Task CancellationPropagates()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", _data));

        await Assert.That(() => _wormhole.CreateClient().ExistsAsync(link, new CancellationToken(true))).Throws<OperationCanceledException>();
    }
}
