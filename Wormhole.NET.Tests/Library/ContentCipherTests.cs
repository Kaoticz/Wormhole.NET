using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Wormhole.Cryptography;

namespace Wormhole.Tests.Library;

/// <summary>
/// Tests the encryption of file contents.
/// </summary>
public sealed class ContentCipherTests
{
    private const string _rfc8188Text = "I am the walrus";
    private static readonly CryptoFixture _fixture = CryptoFixture.Load();

    /// <summary>
    /// Encrypts the first example of RFC 8188, section 3.1.
    /// </summary>
    [Test]
    public async Task EncryptMatchesRfc8188ExampleAsync()
    {
        var expected = Base64Url.DecodeFromChars("I1BsxtFttlv3u_Oo94xnmwAAEAAA-NAVub2qFgBEuQKRapoZu-IxkIva3MEB1PD-ly8Thjg");
        var secretKey = Base64Url.DecodeFromChars("yqdlZ-tYemfogSmv7Ws5PQ");

        var encrypted = await TestData.EncryptAsync(Encoding.UTF8.GetBytes(_rfc8188Text), secretKey, expected[..ContentCipher.SaltLength], 4096);

        await Assert.That(encrypted).IsEquivalentTo(expected);
    }

    /// <summary>
    /// Decrypts both examples of RFC 8188, including one with a key ID, padding and several records.
    /// </summary>
    /// <param name="secretKey">The key of the example.</param>
    /// <param name="encrypted">The encrypted text of the example.</param>
    [Test]
    [Arguments("yqdlZ-tYemfogSmv7Ws5PQ", "I1BsxtFttlv3u_Oo94xnmwAAEAAA-NAVub2qFgBEuQKRapoZu-IxkIva3MEB1PD-ly8Thjg")]
    [Arguments("BO3ZVPxUlnLORbVGMpbT1Q", "uNCkWiNYzKTnBN9ji3-qWAAAABkCYTHOG8chz_gnvgOqdGYovxyjuqRyJFjEDyoF1Fvkj6hQPdPHI51OEUKEpgz3SsLWIqS_uA")]
    public async Task DecryptMatchesRfc8188ExampleAsync(string secretKey, string encrypted)
    {
        var data = Base64Url.DecodeFromChars(encrypted);
        using var output = new MemoryStream();

        await ContentCipher.DecryptAsync(new MemoryStream(data), data.Length, Base64Url.DecodeFromChars(secretKey), output);

        await Assert.That(Encoding.UTF8.GetString(output.ToArray())).IsEqualTo(_rfc8188Text);
    }

    /// <summary>
    /// Encrypts files around the record boundary to the same bytes as <c>wormhole-crypto</c>, then decrypts them.
    /// </summary>
    [Test]
    public async Task FilesMatchWormholeCryptoAsync()
    {
        foreach (var file in _fixture.Files)
        {
            var data = TestData.CreateBytes(file.Size);
            var encrypted = await TestData.EncryptAsync(data, _fixture.SecretKey, file.Salt);
            using var output = new MemoryStream();
            await ContentCipher.DecryptAsync(new MemoryStream(encrypted), encrypted.Length, _fixture.SecretKey, output);

            await Assert.That(Convert.ToHexStringLower(SHA256.HashData(encrypted))).IsEqualTo(file.EncryptedSha256);
            await Assert.That(output.ToArray().AsSpan().SequenceEqual(data)).IsTrue();
            await Assert.That(ContentCipher.GetEncryptedSize(file.Size)).IsEqualTo(file.EncryptedSize);
            await Assert.That(ContentCipher.GetDecryptedSize(file.EncryptedSize)).IsEqualTo(file.Size);
        }
    }

    /// <summary>
    /// Refuses a file with a changed byte, wherever it is.
    /// </summary>
    /// <param name="position">The position of the changed byte.</param>
    [Test]
    [Arguments(0)]
    [Arguments(17)]
    [Arguments(30)]
    [Arguments(70_000)]
    public async Task DecryptRefusesAlteredFileAsync(int position)
    {
        var encrypted = await TestData.EncryptAsync(TestData.CreateBytes(70_000), _fixture.SecretKey, _fixture.RoomSalt);
        encrypted[position] ^= 1;

        await Assert.That(() => ContentCipher.DecryptAsync(new MemoryStream(encrypted), encrypted.Length, _fixture.SecretKey, Stream.Null))
            .Throws<WormholeException>();
    }

    /// <summary>
    /// Refuses a file cut at a record boundary, where every remaining record is still authentic.
    /// </summary>
    [Test]
    public async Task DecryptRefusesFileCutBetweenRecordsAsync()
    {
        var encrypted = await TestData.EncryptAsync(TestData.CreateBytes(70_000), _fixture.SecretKey, _fixture.RoomSalt);
        var length = ContentCipher.HeaderLength + ContentCipher.RecordSize;

        await Assert.That(() => ContentCipher.DecryptAsync(new MemoryStream(encrypted), length, _fixture.SecretKey, Stream.Null))
            .Throws<WormholeException>();
    }

    /// <summary>
    /// Refuses to encrypt a file whose length differs from the expected one.
    /// </summary>
    /// <param name="expectedLength">The expected length of a file of 10 bytes.</param>
    [Test]
    [Arguments(9)]
    [Arguments(11)]
    public async Task EncryptRefusesChangedLengthAsync(int expectedLength)
        => await Assert.That(async () =>
        {
            await foreach (var _ in ContentCipher.EncryptAsync(new MemoryStream(new byte[10]), expectedLength, _fixture.SecretKey, _fixture.RoomSalt))
            {
            }
        }).Throws<IOException>();
}
