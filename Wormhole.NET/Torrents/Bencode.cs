using System.Globalization;
using System.Text;

namespace Wormhole.Torrents;

/// <summary>
/// Reads and writes the format of torrent files. Values are <see cref="long"/>, byte arrays, lists and
/// dictionaries; text is also accepted when writing.
/// </summary>
internal static class Bencode
{
    // Torrents nest a handful of levels. The limit stops hostile data from overflowing the stack.
    private const int _maxDepth = 32;

    /// <summary>
    /// Writes a value.
    /// </summary>
    /// <param name="value">The value to write.</param>
    /// <returns>The encoded value.</returns>
    /// <exception cref="ArgumentException">Thrown when a value has an unsupported type.</exception>
    internal static byte[] Encode(object value)
    {
        using var output = new MemoryStream();
        Write(output, value);

        return output.ToArray();
    }

    /// <summary>
    /// Reads a dictionary.
    /// </summary>
    /// <param name="data">The encoded dictionary.</param>
    /// <returns>The values by key.</returns>
    /// <exception cref="FormatException">Thrown when the data is malformed.</exception>
    internal static IReadOnlyDictionary<string, object> DecodeDictionary(ReadOnlySpan<byte> data)
    {
        var position = 0;
        var value = Read(data, ref position, 0);

        return position == data.Length && value is Dictionary<string, object> dictionary
            ? dictionary
            : throw CreateFormatException();
    }

    /// <summary>
    /// Writes a value to a stream.
    /// </summary>
    /// <param name="output">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <exception cref="ArgumentException">Thrown when a value has an unsupported type.</exception>
    private static void Write(Stream output, object value)
    {
        switch (value)
        {
            case long number:
                WriteAscii(output, string.Create(CultureInfo.InvariantCulture, $"i{number}e"));
                break;
            case byte[] bytes:
                WriteAscii(output, string.Create(CultureInfo.InvariantCulture, $"{bytes.Length}:"));
                output.Write(bytes);
                break;
            case string text:
                Write(output, Encoding.UTF8.GetBytes(text));
                break;
            case IReadOnlyList<object> list:
                output.WriteByte((byte)'l');

                foreach (var item in list)
                    Write(output, item);

                output.WriteByte((byte)'e');
                break;
            case IReadOnlyDictionary<string, object> dictionary:
                output.WriteByte((byte)'d');

                foreach (var (key, item) in dictionary.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    Write(output, key);
                    Write(output, item);
                }

                output.WriteByte((byte)'e');
                break;
            default:
                throw new ArgumentException("The value has an unsupported type.", nameof(value));
        }
    }

    /// <summary>
    /// Writes ASCII text to a stream.
    /// </summary>
    /// <param name="output">The stream to write to.</param>
    /// <param name="text">The text to write.</param>
    private static void WriteAscii(Stream output, string text)
        => output.Write(Encoding.ASCII.GetBytes(text));

    /// <summary>
    /// Reads the value at a position.
    /// </summary>
    /// <param name="data">The encoded data.</param>
    /// <param name="position">The position of the value, moved past it.</param>
    /// <param name="depth">How many lists and dictionaries contain the value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="FormatException">Thrown when the data is malformed.</exception>
    private static object Read(ReadOnlySpan<byte> data, ref int position, int depth)
    {
        if (depth > _maxDepth)
            throw CreateFormatException();

        switch (Peek(data, position))
        {
            case (byte)'i':
                position++;
                return ReadNumber(data, ref position, (byte)'e');
            case (byte)'l':
                position++;
                var list = new List<object>();

                while (Peek(data, position) != 'e')
                    list.Add(Read(data, ref position, depth + 1));

                position++;
                return list;
            case (byte)'d':
                position++;
                var dictionary = new Dictionary<string, object>();

                while (Peek(data, position) != 'e')
                {
                    var key = Encoding.UTF8.GetString(ReadBytes(data, ref position));
                    dictionary[key] = Read(data, ref position, depth + 1);
                }

                position++;
                return dictionary;
            default:
                return ReadBytes(data, ref position);
        }
    }

    /// <summary>
    /// Reads the byte string at a position.
    /// </summary>
    /// <param name="data">The encoded data.</param>
    /// <param name="position">The position of the byte string, moved past it.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="FormatException">Thrown when the data is malformed.</exception>
    private static byte[] ReadBytes(ReadOnlySpan<byte> data, ref int position)
    {
        var length = ReadNumber(data, ref position, (byte)':');

        if (length < 0 || length > data.Length - position)
            throw CreateFormatException();

        var bytes = data.Slice(position, (int)length).ToArray();
        position += bytes.Length;

        return bytes;
    }

    /// <summary>
    /// Reads the number at a position.
    /// </summary>
    /// <param name="data">The encoded data.</param>
    /// <param name="position">The position of the number, moved past its terminator.</param>
    /// <param name="terminator">The byte that ends the number.</param>
    /// <returns>The number.</returns>
    /// <exception cref="FormatException">Thrown when the data is malformed.</exception>
    private static long ReadNumber(ReadOnlySpan<byte> data, ref int position, byte terminator)
    {
        var length = data[position..].IndexOf(terminator);

        if (length < 0
            || !long.TryParse(data.Slice(position, length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            throw CreateFormatException();
        }

        position += length + 1;
        return number;
    }

    /// <summary>
    /// Gets the byte at a position without moving past it.
    /// </summary>
    /// <param name="data">The encoded data.</param>
    /// <param name="position">The position of the byte.</param>
    /// <returns>The byte.</returns>
    /// <exception cref="FormatException">Thrown when the data ends before the position.</exception>
    private static byte Peek(ReadOnlySpan<byte> data, int position)
        => position < data.Length ? data[position] : throw CreateFormatException();

    /// <summary>
    /// Creates the error for malformed data.
    /// </summary>
    /// <returns>The exception.</returns>
    private static FormatException CreateFormatException()
        => new("The torrent file is malformed.");
}
