using System.Security.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace Wormhole.Cryptography;

/// <summary>
/// Encrypts and decrypts the file list of a room, stored as IV, ciphertext and tag.
/// </summary>
internal static class FileListCipher
{
    // The built-in AesGcm only accepts 12 bytes, which is why BouncyCastle is used here.
    private const int _ivLength = 16;
    private const int _tagLength = 16;
    private const int _bitsPerByte = 8;

    /// <summary>
    /// Encrypts a file list with a fresh IV.
    /// </summary>
    /// <param name="fileList">The file list.</param>
    /// <param name="key">The file list key.</param>
    /// <returns>The encrypted file list.</returns>
    internal static byte[] Encrypt(byte[] fileList, byte[] key)
    {
        var iv = RandomNumberGenerator.GetBytes(_ivLength);
        var encrypted = Process(true, key, iv, fileList);

        return [.. iv, .. encrypted];
    }

    /// <summary>
    /// Decrypts a file list.
    /// </summary>
    /// <param name="encryptedFileList">The encrypted file list.</param>
    /// <param name="key">The file list key.</param>
    /// <returns>The file list.</returns>
    /// <exception cref="WormholeProtocolException">Thrown when the data is too short or was altered.</exception>
    internal static byte[] Decrypt(byte[] encryptedFileList, byte[] key)
    {
        if (encryptedFileList.Length < _ivLength + _tagLength)
            throw new WormholeProtocolException("The room's file list is too short.");

        try
        {
            return Process(false, key, encryptedFileList[.._ivLength], encryptedFileList[_ivLength..]);
        }
        catch (InvalidCipherTextException ex)
        {
            throw new WormholeProtocolException("The room's file list could not be decrypted.", ex);
        }
    }

    /// <summary>
    /// Runs AES-128-GCM over a buffer.
    /// </summary>
    /// <param name="encrypt">Whether to encrypt rather than decrypt.</param>
    /// <param name="key">The key.</param>
    /// <param name="iv">The initialization vector.</param>
    /// <param name="input">The data to process.</param>
    /// <returns>The processed data.</returns>
    /// <exception cref="InvalidCipherTextException">Thrown when the tag does not match.</exception>
    private static byte[] Process(bool encrypt, byte[] key, byte[] iv, byte[] input)
    {
        var cipher = new GcmBlockCipher(new AesEngine());
        cipher.Init(encrypt, new AeadParameters(new KeyParameter(key), _tagLength * _bitsPerByte, iv));

        var output = new byte[cipher.GetOutputSize(input.Length)];
        var written = cipher.ProcessBytes(input, 0, input.Length, output, 0);
        cipher.DoFinal(output, written);

        return output;
    }
}
