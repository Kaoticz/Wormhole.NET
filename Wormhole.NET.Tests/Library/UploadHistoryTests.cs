namespace Wormhole.Tests.Library;

/// <summary>
/// Tests the upload history file.
/// </summary>
public sealed class UploadHistoryTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly string _filePath;
    private readonly WormholeUploadHistory _history;

    /// <summary>
    /// Initializes a history whose file and folder don't exist yet.
    /// </summary>
    public UploadHistoryTests()
    {
        _filePath = _directory.GetPath("state/history.json");
        _history = new WormholeUploadHistory(_filePath);
    }

    /// <summary>
    /// Deletes the history.
    /// </summary>
    public void Dispose()
        => _directory.Dispose();

    /// <summary>
    /// Saves, replaces, finds, lists and removes rooms, also from another instance.
    /// </summary>
    [Test]
    public async Task KeepsRoomsAsync()
    {
        var first = TestData.CreateRoom("first");
        var second = TestData.CreateRoom("second") with { CreatedAt = first.CreatedAt.AddMinutes(1) };
        await _history.SaveAsync(second);
        await _history.SaveAsync(first);
        await _history.SaveAsync(first with { DownloadLimit = WormholeDownloadLimit.Five });

        var rooms = await new WormholeUploadHistory(_filePath).ListAsync();
        await Assert.That(rooms.Select(x => x.Link).SequenceEqual([first.Link, second.Link])).IsTrue();

        var found = await _history.FindAsync("first");
        await Assert.That(found?.WriterToken).IsEqualTo(first.WriterToken);
        await Assert.That(found?.ExpiresAt).IsEqualTo(first.ExpiresAt);
        await Assert.That(found?.DownloadLimit).IsEqualTo(WormholeDownloadLimit.Five);
        await Assert.That(found?.Files.SequenceEqual(first.Files)).IsTrue();

        await _history.RemoveAsync("first");
        await Assert.That(await _history.FindAsync("first")).IsNull();
        await Assert.That(await _history.FindAsync("second")).IsNotNull();
    }

    /// <summary>
    /// Creates nothing until a room is saved.
    /// </summary>
    [Test]
    public async Task ReadingCreatesNothingAsync()
    {
        await Assert.That(await _history.ListAsync()).IsEmpty();
        await _history.RemoveAsync("first");

        await Assert.That(_directory.ListFiles()).IsEmpty();
    }

    /// <summary>
    /// Forgets the secrets of expired rooms when the history is read.
    /// </summary>
    [Test]
    public async Task ExpiredRoomsAreRemovedAsync()
    {
        var room = TestData.CreateRoom("first") with { ExpiresAt = DateTimeOffset.UtcNow.AddMilliseconds(300) };
        await _history.SaveAsync(room);
        await Assert.That(await File.ReadAllTextAsync(_filePath)).Contains(room.Link.SecretKey);
        await Task.Delay(TimeSpan.FromMilliseconds(400));

        await Assert.That(await _history.ListAsync()).IsEmpty();
        await Assert.That(await File.ReadAllTextAsync(_filePath)).DoesNotContain(room.Link.SecretKey);
    }

    /// <summary>
    /// Lets only the owner read the file and its folder.
    /// </summary>
    [Test]
    public async Task OnlyOwnerCanReadFileAsync()
    {
        await _history.SaveAsync(TestData.CreateRoom("first"));

        if (OperatingSystem.IsWindows())
            return;

        await Assert.That(File.GetUnixFileMode(_filePath)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await Assert.That(File.GetUnixFileMode(_directory.GetPath("state")))
            .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// Loses no room when several are saved at once.
    /// </summary>
    [Test]
    public async Task ConcurrentSavesAreKeptAsync()
    {
        var saves = Enumerable
            .Range(0, 20)
            .Select(x => new WormholeUploadHistory(_filePath).SaveAsync(TestData.CreateRoom($"room{x}")));
        await Task.WhenAll(saves);

        await Assert.That(await _history.ListAsync()).Count().IsEqualTo(20);
    }

    /// <summary>
    /// Reports a damaged file and leaves it alone.
    /// </summary>
    /// <param name="contents">The contents of the file.</param>
    [Test]
    [Arguments("")]
    [Arguments("null")]
    [Arguments("[{}]")]
    [Arguments("[{\"link\":\"nope\",\"writerToken\":\"\",\"createdAt\":\"2026-01-01\",\"expiresAt\":\"2026-01-01\",\"downloadLimit\":1,\"files\":[]}]")]
    public async Task DamagedFileIsReportedAsync(string contents)
    {
        _directory.WriteFile("state/history.json", System.Text.Encoding.UTF8.GetBytes(contents));

        await Assert.That(() => _history.SaveAsync(TestData.CreateRoom("first"))).Throws<WormholeException>();
        await Assert.That(await File.ReadAllTextAsync(_filePath)).IsEqualTo(contents);
    }
}
