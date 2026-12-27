using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Wormhole.Cryptography;

/// <summary>
/// Encrypts and decrypts file contents with the RFC 8188 <c>aes128gcm</c> encoding.
/// </summary>
internal sealed class ContentCipher : IDisposable
{
    /// <summary>
    /// The length in bytes of a file's salt.
    /// </summary>
    internal const int SaltLength = 16;

    /// <summary>
    /// The size in bytes of a full encrypted record.
    /// </summary>
    internal const int RecordSize = 64 * 1024;

    /// <summary>
    /// The length in bytes of the header that starts every encrypted file: salt, record size and key ID length.
    /// </summary>
    internal const int HeaderLength = SaltLength + sizeof(uint) + 1;

    private const int _tagLength = 16;
    private const int _nonceLength = 12;

    // The authentication tag and the padding delimiter.
    private const int _recordOverhead = _tagLength + 1;
    private const byte _middleRecordDelimiter = 1;
    private const byte _lastRecordDelimiter = 2;

    private readonly AesGcm _aes;
    private readonly byte[] _nonceBase = new byte[_nonceLength];

    /// <summary>
    /// Derives the content key and nonce of one file.
    /// </summary>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="salt">The salt of the file.</param>
    private ContentCipher(byte[] secretKey, ReadOnlySpan<byte> salt)
    {
        Span<byte> key = stackalloc byte[RoomKeys.KeyLength];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secretKey, key, salt, "Content-Encoding: aes128gcm\0"u8);
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secretKey, _nonceBase, salt, "Content-Encoding: nonce\0"u8);

        _aes = new AesGcm(key, _tagLength);
    }

    /// <summary>
    /// Releases the key.
    /// </summary>
    public void Dispose()
        => _aes.Dispose();

    /// <summary>
    /// Calculates how large a file is once encrypted. An empty file becomes a header with no records.
    /// </summary>
    /// <param name="size">The size of the original file.</param>
    /// <returns>The size of the encrypted file.</returns>
    /// <exception cref="OverflowException">Thrown when the size is too large to represent.</exception>
    internal static long GetEncryptedSize(long size)
        => checked(HeaderLength + size + (_recordOverhead * CountRecords(size, RecordSize - _recordOverhead)));

    /// <summary>
    /// Calculates how large an encrypted file is once decrypted.
    /// </summary>
    /// <param name="encryptedSize">The size of the encrypted file.</param>
    /// <returns>The size of the original file, or a negative number when no file encrypts to that size.</returns>
    internal static long GetDecryptedSize(long encryptedSize)
    {
        var recordBytes = encryptedSize - HeaderLength;
        return recordBytes < 0 ? -1 : recordBytes - (_recordOverhead * CountRecords(recordBytes, RecordSize));
    }

    /// <summary>
    /// Encrypts a file, yielding its header and then one record at a time.
    /// </summary>
    /// <param name="source">The contents of the file.</param>
    /// <param name="length">The expected length of the file.</param>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="salt">The salt of the file.</param>
    /// <param name="recordSize">The size of a full encrypted record.</param>
    /// <param name="cancellationToken">Cancels the encryption.</param>
    /// <returns>The encrypted chunks. Each one is only valid until the next is requested.</returns>
    /// <exception cref="IOException">Thrown when the file is shorter or longer than expected.</exception>
    internal static async IAsyncEnumerable<ReadOnlyMemory<byte>> EncryptAsync(
        Stream source,
        long length,
        byte[] secretKey,
        byte[] salt,
        int recordSize = RecordSize,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var cipher = new ContentCipher(secretKey, salt);
        var record = new byte[recordSize - _tagLength];
        var encrypted = new byte[recordSize];
        var remaining = length;

        yield return CreateHeader(salt, recordSize);

        for (var sequence = 0L; remaining > 0; sequence++)
        {
            var count = (int)Math.Min(remaining, recordSize - _recordOverhead);

            if (await source.ReadAtLeastAsync(record.AsMemory(0, count), count, false, cancellationToken) != count)
                throw CreateFileChangedException();

            remaining -= count;
            record[count] = remaining is 0 ? _lastRecordDelimiter : _middleRecordDelimiter;

            var encryptedLength = count + _recordOverhead;
            cipher.EncryptRecord(record.AsSpan(0, count + 1), sequence, encrypted.AsSpan(0, encryptedLength));

            yield return encrypted.AsMemory(0, encryptedLength);
        }

        if (await source.ReadAsync(record.AsMemory(0, 1), cancellationToken) is not 0)
            throw CreateFileChangedException();
    }

    /// <summary>
    /// Decrypts a file.
    /// </summary>
    /// <param name="source">The stream positioned at the start of the encrypted file. It may hold more data after it.</param>
    /// <param name="encryptedLength">The length of the encrypted file.</param>
    /// <param name="secretKey">The secret key of the room.</param>
    /// <param name="destination">The stream that receives the original contents.</param>
    /// <param name="onRead">Receives the number of encrypted bytes handled at each step.</param>
    /// <param name="cancellationToken">Cancels the decryption.</param>
    /// <exception cref="EndOfStreamException">Thrown when the source ends too early.</exception>
    /// <exception cref="WormholeException">Thrown when the contents are malformed or were altered.</exception>
    internal static async Task DecryptAsync(
        Stream source,
        long encryptedLength,
        byte[] secretKey,
        Stream destination,
        Action<int>? onRead = null,
        CancellationToken cancellationToken = default)
    {
        if (encryptedLength < HeaderLength)
            throw CreateCorruptException();

        var header = new byte[HeaderLength];
        await source.ReadExactlyAsync(header, cancellationToken);

        var recordSize = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(SaltLength));
        var keyId = new byte[header[^1]];
        var remaining = encryptedLength - HeaderLength - keyId.Length;

        if (recordSize is <= _recordOverhead or > RecordSize || remaining < 0)
            throw CreateCorruptException();

        await source.ReadExactlyAsync(keyId, cancellationToken);
        onRead?.Invoke(header.Length + keyId.Length);

        using var cipher = new ContentCipher(secretKey, header.AsSpan(0, SaltLength));
        var encrypted = new byte[recordSize];
        var record = new byte[recordSize - _tagLength];

        for (var sequence = 0L; remaining > 0; sequence++)
        {
            var count = (int)Math.Min(remaining, recordSize);

            if (count < _recordOverhead)
                throw CreateCorruptException();

            await source.ReadExactlyAsync(encrypted.AsMemory(0, count), cancellationToken);
            remaining -= count;

            var length = cipher.DecryptRecord(encrypted.AsSpan(0, count), sequence, remaining is 0, record);
            await destination.WriteAsync(record.AsMemory(0, length), cancellationToken);
            onRead?.Invoke(count);
        }
    }

    /// <summary>
    /// Counts the records needed to hold some data.
    /// </summary>
    /// <param name="size">The size of the data.</param>
    /// <param name="capacity">The data that fits in one record.</param>
    /// <returns>The number of records.</returns>
    private static long CountRecords(long size, int capacity)
        => (size / capacity) + (size % capacity is 0 ? 0 : 1);

    /// <summary>
    /// Builds the header of an encrypted file.
    /// </summary>
    /// <param name="salt">The salt of the file.</param>
    /// <param name="recordSize">The size of a full encrypted record.</param>
    /// <returns>The header.</returns>
    private static byte[] CreateHeader(byte[] salt, int recordSize)
    {
        var header = new byte[HeaderLength];
        salt.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(SaltLength), (uint)recordSize);

        return header;
    }

    /// <summary>
    /// Creates the error for a local file that no longer has the length it had at first.
    /// </summary>
    /// <returns>The exception.</returns>
    private static IOException CreateFileChangedException()
        => new("A file changed while it was being uploaded.");

    /// <summary>
    /// Creates the error for contents that cannot be decrypted.
    /// </summary>
    /// <param name="innerException">The original failure, if there is one.</param>
    /// <returns>The exception.</returns>
    private static WormholeException CreateCorruptException(Exception? innerException = null)
        => new("The contents of a file are damaged or were altered.", innerException);

    /// <summary>
    /// Encrypts one record.
    /// </summary>
    /// <param name="record">The data followed by its delimiter.</param>
    /// <param name="sequence">The position of the record in the file.</param>
    /// <param name="destination">Receives the ciphertext followed by its tag.</param>
    private void EncryptRecord(ReadOnlySpan<byte> record, long sequence, Span<byte> destination)
    {
        Span<byte> nonce = stackalloc byte[_nonceLength];
        WriteNonce(sequence, nonce);
        _aes.Encrypt(nonce, record, destination[..^_tagLength], destination[^_tagLength..]);
    }

    /// <summary>
    /// Decrypts one record and removes its padding.
    /// </summary>
    /// <param name="encrypted">The ciphertext followed by its tag.</param>
    /// <param name="sequence">The position of the record in the file.</param>
    /// <param name="isLast">Whether the file must end with this record.</param>
    /// <param name="destination">Receives the data.</param>
    /// <returns>The length of the data.</returns>
    /// <exception cref="WormholeException">Thrown when the record is malformed or was altered.</exception>
    private int DecryptRecord(ReadOnlySpan<byte> encrypted, long sequence, bool isLast, Span<byte> destination)
    {
        Span<byte> nonce = stackalloc byte[_nonceLength];
        WriteNonce(sequence, nonce);
        var record = destination[..(encrypted.Length - _tagLength)];

        try
        {
            _aes.Decrypt(nonce, encrypted[..^_tagLength], encrypted[^_tagLength..], record);
        }
        catch (CryptographicException ex)
        {
            throw CreateCorruptException(ex);
        }

        var length = record.LastIndexOfAnyExcept((byte)0);

        return length >= 0 && record[length] == (isLast ? _lastRecordDelimiter : _middleRecordDelimiter)
            ? length
            : throw CreateCorruptException();
    }

    /// <summary>
    /// Builds the nonce of a record, which is unique within the file.
    /// </summary>
    /// <param name="sequence">The position of the record in the file.</param>
    /// <param name="nonce">Receives the nonce.</param>
    private void WriteNonce(long sequence, Span<byte> nonce)
    {
        _nonceBase.CopyTo(nonce);
        var counter = nonce[^sizeof(long)..];
        BinaryPrimitives.WriteInt64BigEndian(counter, BinaryPrimitives.ReadInt64BigEndian(counter) ^ sequence);
    }
}
