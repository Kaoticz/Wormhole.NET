using System.Text.Json;
using Wormhole.Cli;
using Wormhole.Cli.Output;
using Wormhole.Tests.Library;

namespace Wormhole.Tests.Cli;

/// <summary>
/// Tests the commands with a fake client and a real history file.
/// </summary>
public sealed class CliTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly FakeWormholeClient _client = new();
    private readonly WormholeUploadHistory _history;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    /// <summary>
    /// Initializes an empty history.
    /// </summary>
    public CliTests()
        => _history = new WormholeUploadHistory(_directory.GetPath("history.json"));

    /// <summary>
    /// Deletes the local files.
    /// </summary>
    public void Dispose()
        => _directory.Dispose();

    /// <summary>
    /// Prints only the share link to the standard output, and remembers the room.
    /// </summary>
    [Test]
    public async Task UploadPrintsLinkAndSavesRoomAsync()
    {
        var file = _directory.WriteFile("a.txt", [1]);
        _directory.WriteFile("folder/b.txt", [2]);

        var exitCode = await RunAsync("upload", file, _directory.GetPath("folder"), "--expires", "2h", "--downloads", "5");

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(_output.ToString()).IsEqualTo(_client.Room.Link + Environment.NewLine);
        await Assert.That(_client.UploadedFiles.Select(x => x.RoomPath).SequenceEqual(["a.txt", "folder/b.txt"])).IsTrue();
        var saved = await _history.FindAsync("Ab3");
        await Assert.That(saved?.DownloadLimit).IsEqualTo(WormholeDownloadLimit.Five);
        await Assert.That(saved?.ExpiresAt).IsEqualTo(_client.Room.CreatedAt.AddHours(2));
    }

    /// <summary>
    /// Leaves no trace of the room when asked to.
    /// </summary>
    [Test]
    public async Task UploadWithoutHistorySavesNothingAsync()
    {
        await Assert.That(await RunAsync("upload", _directory.WriteFile("a.txt", [1]), "--no-history")).IsEqualTo(0);
        await Assert.That(_directory.ListFiles().SequenceEqual(["a.txt"])).IsTrue();
    }

    /// <summary>
    /// Still prints the share link when the history cannot be used.
    /// </summary>
    [Test]
    public async Task UploadSurvivesDamagedHistoryAsync()
    {
        _directory.WriteFile("history.json", [1]);

        await Assert.That(await RunAsync("upload", _directory.WriteFile("a.txt", [1]))).IsEqualTo(0);
        await Assert.That(_output.ToString()).Contains(_client.Room.Link.ToString());
        await Assert.That(_error.ToString()).Contains("Warning");
    }

    /// <summary>
    /// Lists the rooms that still exist, or all of them, without printing share links.
    /// </summary>
    [Test]
    public async Task ListShowsRoomsAsync()
    {
        await _history.SaveAsync(_client.Room);

        await Assert.That(await RunAsync("list")).IsEqualTo(0);
        await Assert.That(_output.ToString()).Contains("Ab3");
        await Assert.That(_output.ToString()).DoesNotContain(_client.Room.Link.SecretKey);

        _client.Exists = false;
        _output.GetStringBuilder().Clear();
        await RunAsync("list", "--json");
        await Assert.That(_output.ToString().Trim()).IsEqualTo("[]");

        _client.Calls.Clear();
        await RunAsync("list", "--all");
        await Assert.That(_output.ToString()).Contains("Ab3");
        await Assert.That(_client.Calls).IsEmpty();
    }

    /// <summary>
    /// Recovers a share link while the room exists.
    /// </summary>
    [Test]
    public async Task LinkRecoversShareLinkAsync()
    {
        await _history.SaveAsync(_client.Room);

        await Assert.That(await RunAsync("link", "Ab3")).IsEqualTo(0);
        await Assert.That(_output.ToString().Trim()).IsEqualTo(_client.Room.Link.ToString());

        _client.Exists = false;
        await Assert.That(await RunAsync("link", "Ab3")).IsEqualTo(3);
    }

    /// <summary>
    /// Shows a room, replacing characters that could control the terminal.
    /// </summary>
    [Test]
    public async Task InfoShowsFilesSafelyAsync()
    {
        _client.Room = _client.Room with { Files = [new WormholeRoomFile("[red]a\u001b[2J\u202Etxt.exe", 1_500_000)] };
        _client.RemainingDownloads = 98;

        await Assert.That(await RunAsync("info", _client.Room.Link.ToString())).IsEqualTo(0);
        await Assert.That(_output.ToString()).Contains("[red]a\uFFFD[2J\uFFFDtxt.exe");
        await Assert.That(_output.ToString()).Contains("1.5 MB");
        await Assert.That(_output.ToString()).Contains("98 of 100 left");
    }

    /// <summary>
    /// Changes the expiry of an owned room and remembers it.
    /// </summary>
    [Test]
    public async Task ExpireChangesOwnedRoomAsync()
    {
        await _history.SaveAsync(_client.Room);

        await Assert.That(await RunAsync("expire", "Ab3", "--downloads", "5")).IsEqualTo(0);

        var saved = await _history.FindAsync("Ab3");
        await Assert.That(saved?.DownloadLimit).IsEqualTo(WormholeDownloadLimit.Five);
    }

    /// <summary>
    /// Asks before an expiry that was already reached, and forgets the room afterwards.
    /// </summary>
    /// <param name="option">The option that ends the room.</param>
    /// <param name="value">The value of the option.</param>
    [Test]
    [Arguments("--downloads", "1")]
    [Arguments("--expires", "1h")]
    public async Task ExpireConfirmsBeforeEndingRoomAsync(string option, string value)
    {
        _client.RemainingDownloads = 98;
        _client.Room = _client.Room with { CreatedAt = DateTimeOffset.UtcNow.AddHours(-3) };
        await _history.SaveAsync(_client.Room);

        await Assert.That(await RunAsync("expire", "Ab3", option, value)).IsEqualTo(2);

        await Assert.That(await RunWithAnswerAsync("n", "expire", "Ab3", option, value)).IsEqualTo(0);
        await Assert.That(_client.Calls).DoesNotContain(nameof(IWormholeClient.UpdateExpiryAsync));

        await Assert.That(await RunAsync("expire", "Ab3", option, value, "--yes")).IsEqualTo(0);
        await Assert.That(await _history.FindAsync("Ab3")).IsNull();
    }

    /// <summary>
    /// Downloads the files that match any pattern.
    /// </summary>
    /// <param name="patterns">The patterns, separated by spaces.</param>
    /// <param name="expected">The expected files, separated by spaces.</param>
    [Test]
    [Arguments("", "a.txt b.pdf photos/c.jpg")]
    [Arguments("*.pdf", "b.pdf")]
    [Arguments("c.*", "photos/c.jpg")]
    [Arguments("photos/* a.txt", "a.txt photos/c.jpg")]
    public async Task DownloadSelectsFilesAsync(string patterns, string expected)
    {
        _client.Room = _client.Room with
        {
            Files = [new WormholeRoomFile("a.txt", 1), new WormholeRoomFile("b.pdf", 1), new WormholeRoomFile("photos/c.jpg", 1)]
        };
        var options = patterns
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(x => new[] { "--file", x });

        var exitCode = await RunAsync(["download", _client.Room.Link.ToString(), "--output", "out", .. options]);

        var lines = expected
            .Split(' ')
            .Select(x => $"out/{x}{Environment.NewLine}");
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(_output.ToString()).IsEqualTo(string.Concat(lines));
    }

    /// <summary>
    /// Deletes only after a confirmation.
    /// </summary>
    [Test]
    public async Task DeleteNeedsConfirmationAsync()
    {
        await _history.SaveAsync(_client.Room);

        await Assert.That(await RunAsync("delete", "Ab3")).IsEqualTo(2);

        await Assert.That(await RunWithAnswerAsync("", "delete", "Ab3")).IsEqualTo(0);
        await Assert.That(_client.Exists).IsTrue();

        await Assert.That(await RunWithAnswerAsync("y", "delete", "Ab3")).IsEqualTo(0);
        await Assert.That(_client.Exists).IsFalse();
        await Assert.That(await _history.FindAsync("Ab3")).IsNull();
    }

    /// <summary>
    /// Forgets one room after a confirmation, without contacting Wormhole.
    /// </summary>
    [Test]
    public async Task ForgetRemovesOneRoomAsync()
    {
        await _history.SaveAsync(_client.Room);
        await _history.SaveAsync(TestData.CreateRoom("other"));

        await Assert.That(await RunAsync("forget", "Ab3")).IsEqualTo(2);
        await Assert.That(await RunWithAnswerAsync("n", "forget", "Ab3")).IsEqualTo(0);
        await Assert.That(await _history.FindAsync("Ab3")).IsNotNull();

        await Assert.That(await RunWithAnswerAsync("y", "forget", "Ab3")).IsEqualTo(0);
        await Assert.That(await _history.FindAsync("Ab3")).IsNull();
        await Assert.That(await _history.FindAsync("other")).IsNotNull();
        await Assert.That(_client.Calls).IsEmpty();
    }

    /// <summary>
    /// Forgets every room, and accepts a history that is already empty.
    /// </summary>
    [Test]
    public async Task ForgetAllEmptiesHistoryAsync()
    {
        await _history.SaveAsync(_client.Room);
        await _history.SaveAsync(TestData.CreateRoom("other"));

        await Assert.That(await RunAsync("forget", "--all")).IsEqualTo(2);
        await Assert.That(await _history.ListAsync()).Count().IsEqualTo(2);

        await Assert.That(await RunAsync("forget", "--all", "--yes")).IsEqualTo(0);
        await Assert.That(await _history.ListAsync()).IsEmpty();
        await Assert.That(await RunAsync("forget", "--all")).IsEqualTo(0);
        await Assert.That(_client.Calls).IsEmpty();
    }

    /// <summary>
    /// Writes valid JSON from every command.
    /// </summary>
    /// <param name="arguments">The arguments, separated by spaces.</param>
    /// <param name="property">A property expected in the result.</param>
    [Test]
    [Arguments("upload FILE", "link")]
    [Arguments("list", "expiresAt")]
    [Arguments("link Ab3", "link")]
    [Arguments("info Ab3", "remainingDownloads")]
    [Arguments("expire Ab3 --downloads 5", "downloadLimit")]
    [Arguments("download Ab3", "localPath")]
    [Arguments("delete Ab3 --yes", "deleted")]
    [Arguments("forget Ab3 --yes", "forgotten")]
    public async Task CommandsWriteJsonAsync(string arguments, string property)
    {
        await _history.SaveAsync(_client.Room);
        var file = _directory.WriteFile("a.txt", [1]);

        var args = arguments
            .Replace("FILE", file)
            .Split(' ');

        var exitCode = await RunAsync([.. args, "--json"]);
        using var document = JsonDocument.Parse(_output.ToString());
        var result = document.RootElement.ValueKind is JsonValueKind.Array ? document.RootElement[0] : document.RootElement;

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(result.TryGetProperty(property, out _)).IsTrue();
        await Assert.That(_output.ToString()).DoesNotContain(_client.Room.WriterToken);
    }

    /// <summary>
    /// Refuses invalid arguments without calling the client.
    /// </summary>
    /// <param name="arguments">The arguments, separated by spaces.</param>
    [Test]
    [Arguments("")]
    [Arguments("teleport")]
    [Arguments("upload")]
    [Arguments("upload missing.txt")]
    [Arguments("upload EMPTY")]
    [Arguments("upload FILE FILE")]
    [Arguments("upload FILE --expires 3h")]
    [Arguments("upload FILE --downloads 7")]
    [Arguments("expire Ab3")]
    [Arguments("forget")]
    [Arguments("forget Ab3 --all")]
    [Arguments("info https://example.com/Ab3#AAECAwQFBgcICQoLDA0ODw")]
    [Arguments("info https://wormhole.app/Ab3")]
    [Arguments("info https://wormhole.app/Ab3#AAECAwQFBgcICQoLDA0ODw extra#AAECAwQFBgcICQoLDA0ODw")]
    public async Task InvalidArgumentsReturn2Async(string arguments)
    {
        await _history.SaveAsync(_client.Room);
        Directory.CreateDirectory(_directory.GetPath("empty"));
        var text = arguments
            .Replace("FILE", _directory.WriteFile("a.txt", [1]))
            .Replace("EMPTY", _directory.GetPath("empty"));

        var exitCode = await RunAsync(text.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        await Assert.That(exitCode).IsEqualTo(2);
        await Assert.That(_client.Calls).IsEmpty();
        await Assert.That(_output.ToString()).IsEmpty();
        await Assert.That(_error.ToString()).Contains("Error:");
        await Assert.That(_error.ToString()).DoesNotContain("AAECAw");
    }

    /// <summary>
    /// Returns 2 when no file matches.
    /// </summary>
    [Test]
    public async Task DownloadWithoutMatchReturns2Async()
        => await Assert.That(await RunAsync("download", _client.Room.Link.ToString(), "--file", "*.zip")).IsEqualTo(2);

    /// <summary>
    /// Returns 4 for a room that is not an owned one.
    /// </summary>
    /// <param name="arguments">The arguments, separated by spaces.</param>
    [Test]
    [Arguments("info Ab3")]
    [Arguments("link Ab3")]
    [Arguments("forget Ab3 --yes")]
    [Arguments("expire https://wormhole.app/Ab3#AAECAwQFBgcICQoLDA0ODw --downloads 5")]
    public async Task UnknownOwnedRoomReturns4Async(string arguments)
        => await Assert.That(await RunAsync(arguments.Split(' '))).IsEqualTo(4);

    /// <summary>
    /// Turns each failure into its exit code.
    /// </summary>
    [Test]
    public async Task FailuresHaveTheirExitCodeAsync()
    {
        var failures = new (Exception Exception, int ExitCode)[]
        {
            (new WormholeException("No network."), 1),
            (new IOException("Disk full."), 1),
            (new OperationCanceledException(), 1),
            (new WormholeProtocolException("Odd."), 1),
            (new WormholeRoomGoneException("Ab3"), 3),
            (new WormholeInvalidKeyException("Ab3"), 4),
            (new WormholeUploadTooLargeException(2, 1), 5),
            (new WormholeRoomNotReadyException("Ab3"), 5)
        };

        foreach (var (exception, exitCode) in failures)
        {
            _client.Failure = exception;
            await Assert.That(await RunAsync("download", _client.Room.Link.ToString())).IsEqualTo(exitCode);
        }

        await Assert.That(_output.ToString()).IsEmpty();
    }

    /// <summary>
    /// Ignores a relative <c>XDG_STATE_HOME</c>, as its specification says.
    /// </summary>
    [Test]
    public async Task StateDirectoryFollowsXdgAsync()
    {
        var fallback = Path.Join("/home/me", ".local", "state");

        await Assert.That(HistoryLocation.GetStateDirectory("/state", "/home/me")).IsEqualTo("/state");
        await Assert.That(HistoryLocation.GetStateDirectory("state", "/home/me")).IsEqualTo(fallback);
        await Assert.That(HistoryLocation.GetStateDirectory(null, "/home/me")).IsEqualTo(fallback);
    }

    /// <summary>
    /// Runs a command line without a terminal.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The exit code.</returns>
    private Task<int> RunAsync(params string[] args)
        => RunWithAnswerAsync(null, args);

    /// <summary>
    /// Runs a command line.
    /// </summary>
    /// <param name="answer">What a person answers to questions, or <see langword="null"/> when there is no terminal.</param>
    /// <param name="args">The arguments.</param>
    /// <returns>The exit code.</returns>
    private Task<int> RunWithAnswerAsync(string? answer, params string[] args)
    {
        var console = new CliConsole(new StringReader(answer ?? ""), _output, _error, answer is not null, false, true);
        return CliApplication.RunAsync(args, new CliServices(_client, _history, console));
    }
}
