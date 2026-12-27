using System.Text;
using Wormhole.Cryptography;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests the derived keys and the encryption of the file list.
/// </summary>
public sealed class RoomKeysTests
{
    private static readonly CryptoFixture _fixture = CryptoFixture.Load();
    private static readonly RoomKeys _keys = new(_fixture.SecretKey, _fixture.RoomSalt);

    /// <summary>
    /// Derives the same reader token as <c>wormhole-crypto</c>.
    /// </summary>
    [Test]
    public async Task ReaderTokenMatchesWormholeCryptoAsync()
        => await Assert.That(_keys.ReaderToken).IsEqualTo(_fixture.ReaderToken);

    /// <summary>
    /// Decrypts a file list encrypted by <c>wormhole-crypto</c>.
    /// </summary>
    [Test]
    public async Task DecryptsWormholeCryptoFileListAsync()
    {
        var fileList = FileListCipher.Decrypt(_fixture.EncryptedFileList, _keys.FileListKey);

        await Assert.That(Encoding.UTF8.GetString(fileList)).IsEqualTo(_fixture.FileList);
    }

    /// <summary>
    /// Decrypts its own output, which differs each time because the IV is fresh.
    /// </summary>
    [Test]
    public async Task FileListSurvivesRoundTripWithFreshIvAsync()
    {
        var fileList = TestData.CreateBytes(1000);
        var first = FileListCipher.Encrypt(fileList, _keys.FileListKey);
        var second = FileListCipher.Encrypt(fileList, _keys.FileListKey);

        await Assert.That(FileListCipher.Decrypt(first, _keys.FileListKey).AsSpan().SequenceEqual(fileList)).IsTrue();
        await Assert.That(first.AsSpan().SequenceEqual(second)).IsFalse();
    }

    /// <summary>
    /// Refuses a file list that is too short or was altered.
    /// </summary>
    [Test]
    public async Task RefusesDamagedFileListAsync()
    {
        var altered = _fixture.EncryptedFileList.ToArray();
        altered[^1] ^= 1;

        await Assert.That(() => FileListCipher.Decrypt(altered, _keys.FileListKey)).Throws<WormholeProtocolException>();
        await Assert.That(() => FileListCipher.Decrypt(new byte[31], _keys.FileListKey)).Throws<WormholeProtocolException>();
    }
}
