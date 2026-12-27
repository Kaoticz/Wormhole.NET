using System.Security.Cryptography;
using System.Text;
using Wormhole.Torrents;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests the torrent that lists a room's files.
/// </summary>
public sealed class RoomTorrentTests
{
    /// <summary>
    /// Reads the text of a torrent recorded from the website, with its piece hashes replaced.
    /// </summary>
    [Test]
    public async Task ReadsWebsiteTorrentAsync()
    {
        var data = Encoding.ASCII.GetBytes(
            "d8:announce28:wss://wormhole.app/websocket13:announce-listll28:wss://wormhole.app/websocketee"
            + "10:created by15:WebTorrent/010813:creation datei1798395796e4:infod5:filesl"
            + "d6:lengthi42e4:pathl5:t.txteed6:lengthi45e4:pathl3:sub5:n.txteee4:name7:torrent"
            + "5:nonce32:bb56cf8a18a23ddbacd94e8434ea33a012:piece lengthi16384e6:pieces20:aaaaaaaaaaaaaaaaaaaa"
            + "7:privatei1ee7:privatei1e8:url-listlee");

        var torrent = RoomTorrent.Read(data);

        await Assert.That(torrent.Layout).IsEqualTo(new PieceLayout(87, 16384));
        await Assert.That(torrent.Files[0]).IsEqualTo(new TorrentFile("t.txt", 42, 0));
        await Assert.That(torrent.Files[1]).IsEqualTo(new TorrentFile("sub/n.txt", 45, 42));
    }

    /// <summary>
    /// Reads back torrents with one file, one file in a folder, and several files.
    /// </summary>
    /// <param name="paths">The paths of the files, separated by commas.</param>
    [Test]
    [Arguments("a.txt")]
    [Arguments("folder/a.txt")]
    [Arguments("a.txt,folder/ação 😀.txt")]
    public async Task TorrentSurvivesRoundTripAsync(string paths)
    {
        var files = paths
            .Split(',')
            .Select((path, index) => new TorrentFile(path, 100, index * 100))
            .ToArray();
        var layout = PieceLayout.Create(files[^1].End);

        var (data, infoHash) = RoomTorrent.Write(files, layout, [new byte[SHA1.HashSizeInBytes]], DateTimeOffset.UnixEpoch);
        var (_, otherInfoHash) = RoomTorrent.Write(files, layout, [new byte[SHA1.HashSizeInBytes]], DateTimeOffset.UnixEpoch);
        var torrent = RoomTorrent.Read(data);

        await Assert.That(torrent.Files.SequenceEqual(files)).IsTrue();
        await Assert.That(torrent.Layout).IsEqualTo(layout);
        await Assert.That(infoHash).Length().IsEqualTo(SHA1.HashSizeInBytes * 2);
        await Assert.That(infoHash).IsNotEqualTo(otherInfoHash);
    }

    /// <summary>
    /// Refuses malformed torrents.
    /// </summary>
    /// <param name="data">The torrent.</param>
    [Test]
    [Arguments("")]
    [Arguments("i1e")]
    [Arguments("d")]
    [Arguments("de")]
    [Arguments("d4:info")]
    [Arguments("d4:infod99999999999:")]
    [Arguments("d4:infod-1:")]
    [Arguments("d4:infod5:filesleee")]
    [Arguments("d4:infod6:lengthi5e4:name1:a12:piece lengthi16384e6:pieces20:aaaaaaaaaaaaaaaaaaaaee")]
    [Arguments("d4:infod6:lengthi50e4:name1:a12:piece lengthi0e6:pieces20:aaaaaaaaaaaaaaaaaaaaee")]
    [Arguments("d4:infod6:lengthi50e4:name1:a12:piece lengthi16384e6:pieces5:aaaaaee")]
    [Arguments("d4:infod6:lengthi9223372036854775807e4:name1:a12:piece lengthi16384e6:pieces5:aaaaaee")]
    public async Task RefusesMalformedTorrentAsync(string data)
        => await Assert.That(() => RoomTorrent.Read(Encoding.ASCII.GetBytes(data))).Throws<WormholeProtocolException>();

    /// <summary>
    /// Refuses data nested deeply enough to overflow the stack.
    /// </summary>
    [Test]
    public async Task RefusesDeepNestingAsync()
        => await Assert.That(() => RoomTorrent.Read(Encoding.ASCII.GetBytes("d1:a" + new string('l', 1_000_000)))).Throws<WormholeProtocolException>();

    /// <summary>
    /// Cuts rooms into the same pieces as the website.
    /// </summary>
    /// <param name="totalLength">The size of the joined encrypted files.</param>
    /// <param name="pieceLength">The expected size of a piece.</param>
    /// <param name="pieceCount">The expected number of pieces.</param>
    [Test]
    [Arguments(123, 16_384, 1)]
    [Arguments(16_384, 16_384, 1)]
    [Arguments(16_385, 32_768, 1)]
    [Arguments(5_013_504, 5_013_504, 1)]
    [Arguments(5_013_505, 5_013_504, 2)]
    [Arguments(5_500_000_000, 5_013_504, 1_098)]
    [Arguments(10_000_000_000, 8_388_608, 1_193)]
    public async Task PicksWebsiteLayoutAsync(long totalLength, int pieceLength, int pieceCount)
    {
        var layout = PieceLayout.Create(totalLength);

        await Assert.That(layout.PieceLength).IsEqualTo(pieceLength);
        await Assert.That(layout.PieceCount).IsEqualTo(pieceCount);
        await Assert.That(layout.GetPieceLength(pieceCount - 1)).IsEqualTo((int)(totalLength - ((long)pieceLength * (pieceCount - 1))));
    }
}
