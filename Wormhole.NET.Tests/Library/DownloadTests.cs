using System.Net;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests downloading files.
/// </summary>
public sealed class DownloadTests : IDisposable
{
    private readonly FakeWormhole _wormhole = new();
    private readonly TemporaryDirectory _directory = new();

    /// <summary>
    /// Deletes the downloaded files.
    /// </summary>
    public void Dispose()
        => _directory.Dispose();

    /// <summary>
    /// Downloads files around the record boundary, and files that span pieces, byte for byte.
    /// </summary>
    [Test]
    public async Task DownloadsEveryFile()
    {
        var sizes = new[] { 0, 1, 65_518, 65_519, 65_520, 6_000_000, 10, 5_100_000 };
        var files = sizes
            .Select((size, index) => ($"folder/{index}.bin", TestData.CreateBytes(size)))
            .ToArray();
        var (link, room) = await _wormhole.AddRoomAsync(files);
        var progress = new ProgressRecorder();

        var saved = await _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath, progress: progress);

        await Assert.That(room.Pieces).Count().IsEqualTo(3);
        await Assert.That(saved).Count().IsEqualTo(sizes.Length);
        await Assert.That(_directory.ListFiles()).Count().IsEqualTo(sizes.Length);

        foreach (var ((path, data), file) in files.Zip(saved))
        {
            await Assert.That(file.File).IsEqualTo(new WormholeRoomFile(path, data.Length));
            await Assert.That(file.LocalPath).IsEqualTo(_directory.GetPath(path));
            await Assert.That((await File.ReadAllBytesAsync(file.LocalPath)).AsSpan().SequenceEqual(data)).IsTrue();
        }

        await Assert.That(room.UsedDownloads).IsEqualTo(1);
        await Assert.That(progress.Reports[^1].CompletedBytes).IsEqualTo(progress.Reports[^1].TotalBytes);
        await Assert.That(progress.Reports[^1].Stage).IsEqualTo(WormholeTransferStage.Downloading);
    }

    /// <summary>
    /// Downloads only the chosen files, reading only the pieces that hold them.
    /// </summary>
    [Test]
    public async Task DownloadsChosenFiles()
    {
        var (link, room) = await _wormhole.AddRoomAsync(
            ("a.txt", TestData.CreateBytes(10)),
            ("big.bin", TestData.CreateBytes(11_000_000)),
            ("b.txt", TestData.CreateBytes(20)));

        var saved = await _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath, x => x.Path.EndsWith(".txt"));

        await Assert.That(saved.Select(x => x.File.Path).SequenceEqual(["a.txt", "b.txt"])).IsTrue();
        await Assert.That(await File.ReadAllBytesAsync(_directory.GetPath("b.txt"))).IsEquivalentTo(TestData.CreateBytes(20));
        await Assert.That(_wormhole.CountRequests("/file/")).IsEqualTo(2);
        await Assert.That(room.UsedDownloads).IsEqualTo(1);
    }

    /// <summary>
    /// Uses no download when the filter selects nothing.
    /// </summary>
    [Test]
    public async Task DownloadsNothingWithoutUsingDownload()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", TestData.CreateBytes(10)));

        await Assert.That(await _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath, _ => false)).IsEmpty();
        await Assert.That(room.UsedDownloads).IsEqualTo(0);
    }

    /// <summary>
    /// Keeps existing files unless told otherwise, and finds them before using a download.
    /// </summary>
    [Test]
    public async Task ExistingFilesNeedOverwrite()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", TestData.CreateBytes(10)));
        var path = _directory.WriteFile("a.txt", [1]);
        var client = _wormhole.CreateClient();

        await Assert.That(() => client.DownloadAsync(link, _directory.FullPath)).Throws<IOException>();
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(new byte[] { 1 });
        await Assert.That(room.UsedDownloads).IsEqualTo(0);

        await client.DownloadAsync(link, _directory.FullPath, overwrite: true);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(TestData.CreateBytes(10));
    }

    /// <summary>
    /// Gives a number to repeated names, which the website accepts.
    /// </summary>
    [Test]
    public async Task RepeatedNamesAreNumbered()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", [1]), ("a.txt", [2]), ("a.txt", [3]));

        var saved = await _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath);

        await Assert.That(_directory.ListFiles().SequenceEqual(["a (1).txt", "a (2).txt", "a.txt"])).IsTrue();
        await Assert.That(await File.ReadAllBytesAsync(saved[2].LocalPath)).IsEquivalentTo(new byte[] { 3 });
    }

    /// <summary>
    /// Refuses names that would write outside the destination, before using a download.
    /// </summary>
    /// <param name="path">The unsafe path.</param>
    [Test]
    [Arguments("../a.txt")]
    [Arguments("folder/../../a.txt")]
    [Arguments("/etc/a.txt")]
    [Arguments("folder//a.txt")]
    [Arguments("./a.txt")]
    [Arguments("..")]
    [Arguments("a\0.txt")]
    [Arguments(" ")]
    public async Task UnsafeNamesAreRefused(string path)
    {
        var (link, room) = await _wormhole.AddRoomAsync((path, [1]), ("b.txt", [2]));
        var destination = _directory.GetPath("destination");

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, destination)).Throws<WormholeException>();
        await Assert.That(_directory.ListFiles()).IsEmpty();
        await Assert.That(room.UsedDownloads).IsEqualTo(0);
    }

    /// <summary>
    /// Leaves nothing behind when the contents were altered.
    /// </summary>
    [Test]
    public async Task DamagedContentsLeaveNoFile()
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", TestData.CreateBytes(200_000)));
        room.Pieces[0][150_000] ^= 1;

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath)).Throws<WormholeException>();
        await Assert.That(_directory.ListFiles()).IsEmpty();
    }

    /// <summary>
    /// Continues where a broken connection stopped, without asking for another authorization.
    /// </summary>
    [Test]
    public async Task BrokenConnectionIsResumed()
    {
        var data = TestData.CreateBytes(300_000);
        var (link, room) = await _wormhole.AddRoomAsync(("a.bin", data));
        var failures = 0;
        _wormhole.Intercept = x => x.Contains("/file/") && failures++ is 0
            ? new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new BrokenContent(room.Pieces[0], 100_000) }
            : null;

        var saved = await _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath);

        await Assert.That((await File.ReadAllBytesAsync(saved[0].LocalPath)).AsSpan().SequenceEqual(data)).IsTrue();
        await Assert.That(_wormhole.CountRequests("/file/")).IsEqualTo(2);
        await Assert.That(room.UsedDownloads).IsEqualTo(1);
    }

    /// <summary>
    /// Never repeats the authorization, since it may have used up a download even when it failed.
    /// </summary>
    [Test]
    public async Task AuthorizationIsNotRepeated()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", [1]));
        _wormhole.Intercept = x => x.Contains("auth-download") ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : null;

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath)).Throws<WormholeException>();
        await Assert.That(_wormhole.CountRequests("auth-download")).IsEqualTo(1);
    }

    /// <summary>
    /// Reports an authorization that ended, instead of silently using another download.
    /// </summary>
    [Test]
    public async Task EndedAuthorizationIsReported()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.txt", [1]));
        _wormhole.Intercept = x => x.Contains("/file/") ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : null;

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath)).Throws<WormholeException>();
        await Assert.That(_wormhole.CountRequests("auth-download")).IsEqualTo(1);
    }

    /// <summary>
    /// Refuses a room whose files are not stored.
    /// </summary>
    /// <param name="cloudState">The upload state of the room.</param>
    [Test]
    [Arguments("uploading")]
    [Arguments("upload-failed")]
    public async Task UnfinishedRoomIsNotReady(string cloudState)
    {
        var (link, room) = await _wormhole.AddRoomAsync(("a.txt", [1]));
        room.CloudState = cloudState;

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath)).Throws<WormholeRoomNotReadyException>();
    }

    /// <summary>
    /// Stops when cancelled, leaving no partial file.
    /// </summary>
    [Test]
    public async Task CancellationLeavesNoPartialFile()
    {
        var (link, _) = await _wormhole.AddRoomAsync(("a.bin", TestData.CreateBytes(300_000)));
        using var source = new CancellationTokenSource();
        var progress = new CallbackProgress(source.Cancel);

        await Assert.That(() => _wormhole.CreateClient().DownloadAsync(link, _directory.FullPath, progress: progress, cancellationToken: source.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(_directory.ListFiles()).IsEmpty();
    }

    /// <summary>
    /// Response contents that promise everything but stop early.
    /// </summary>
    /// <param name="data">The full contents.</param>
    /// <param name="available">How many bytes are sent before the connection breaks.</param>
    private sealed class BrokenContent(byte[] data, int available) : HttpContent
    {
        /// <inheritdoc />
        protected override Task<Stream> CreateContentReadStreamAsync()
            => Task.FromResult<Stream>(new MemoryStream(data, 0, available));

        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(data, 0, available);

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = data.Length;
            return true;
        }
    }
}
