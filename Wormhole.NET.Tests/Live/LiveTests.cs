using Wormhole.Tests.Library;

namespace Wormhole.Tests.Live;

/// <summary>
/// Tests every feature against the real service, with tiny dummy files. Each test deletes its room.
/// </summary>
[LiveOnly]
[NotInParallel]
public sealed class LiveTests : IDisposable
{
    private readonly HttpClient _httpClient = new();
    private readonly TemporaryDirectory _directory = new();
    private readonly WormholeClient _client;

    /// <summary>
    /// Initializes a client for the real service.
    /// </summary>
    public LiveTests()
        => _client = new WormholeClient(_httpClient);

    /// <summary>
    /// Deletes the local files.
    /// </summary>
    public void Dispose()
    {
        _httpClient.Dispose();
        _directory.Dispose();
    }

    /// <summary>
    /// Uploads a folder, reads it, downloads it whole and in part, changes its expiry and deletes it.
    /// </summary>
    [Test]
    public async Task RoomLifecycleAsync()
    {
        var data = TestData.CreateBytes(70_000);
        _directory.WriteFile("source/a.bin", data);
        _directory.WriteFile("source/sub/ação.txt", [1, 2, 3]);
        _directory.WriteFile("source/sub/empty.txt", []);
        var room = await _client.UploadAsync(
            WormholeFile.FromDirectory(_directory.GetPath("source")),
            WormholeRoomLifetime.TwoHours,
            WormholeDownloadLimit.Five);

        try
        {
            var info = await _client.GetRoomInfoAsync(room.Link);
            await Assert.That(info.Files.SequenceEqual(room.Files)).IsTrue();
            await Assert.That(info.ExpiresAt).IsEqualTo(room.ExpiresAt);
            await Assert.That(info.DownloadLimit).IsEqualTo(5);
            await Assert.That(info.RemainingDownloads).IsEqualTo(5);
            await Assert.That(info.UploadState).IsEqualTo(WormholeUploadState.Uploaded);

            var all = await _client.DownloadAsync(room.Link, _directory.GetPath("all"));
            await Assert.That(all).Count().IsEqualTo(3);
            await Assert.That((await File.ReadAllBytesAsync(_directory.GetPath("all/source/a.bin"))).AsSpan().SequenceEqual(data)).IsTrue();

            var some = await _client.DownloadAsync(room.Link, _directory.GetPath("some"), x => x.Path.EndsWith("ação.txt", StringComparison.Ordinal));
            await Assert.That(await File.ReadAllBytesAsync(some[0].LocalPath)).IsEquivalentTo(new byte[] { 1, 2, 3 });
            await Assert.That((await _client.GetRoomInfoAsync(room.Link)).RemainingDownloads).IsEqualTo(3);

            var updated = await _client.UpdateExpiryAsync(room, WormholeRoomLifetime.SixHours, WormholeDownloadLimit.Ten);
            await Assert.That(updated.ExpiresAt).IsEqualTo(room.CreatedAt.AddHours(6));
            await Assert.That(updated.DownloadLimit).IsEqualTo(WormholeDownloadLimit.Ten);
        }
        finally
        {
            await _client.DeleteAsync(room.Link);
        }

        await Assert.That(await _client.ExistsAsync(room.Link)).IsFalse();
        await Assert.That(() => _client.GetRoomInfoAsync(room.Link)).Throws<WormholeRoomGoneException>();
    }

    /// <summary>
    /// Recognizes a wrong key, and a limit that ends the room.
    /// </summary>
    [Test]
    public async Task RoomFailuresAsync()
    {
        var room = await _client.UploadAsync([WormholeFile.FromPath(_directory.WriteFile("a.txt", [1]))]);

        try
        {
            var wrongLink = new WormholeLink(room.Link.RoomId, "AAECAwQFBgcICQoLDA0ODw");
            await Assert.That(() => _client.GetRoomInfoAsync(wrongLink)).Throws<WormholeInvalidKeyException>();

            await _client.DownloadAsync(room.Link, _directory.GetPath("copy"));
            await Assert.That(() => _client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.One)).Throws<WormholeRoomGoneException>();
        }
        finally
        {
            if (await _client.ExistsAsync(room.Link))
                await _client.DeleteAsync(room.Link);
        }
    }
}
