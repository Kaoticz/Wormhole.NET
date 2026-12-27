using System.Globalization;
using System.Text.RegularExpressions;

namespace Wormhole.Cli.Output;

/// <summary>
/// Prepares text for a terminal.
/// </summary>
internal static partial class SafeText
{
    private const char Replacement = '\uFFFD';
    private const double UnitSize = 1000;

    private static readonly string[] _units = ["B", "kB", "MB", "GB", "TB"];

    /// <summary>
    /// Replaces the invisible characters of a file name. Names come from someone else, who could use them to control
    /// the terminal or to hide the real extension.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The safe text.</returns>
    internal static string Clean(string text)
        => string.Concat(text.Select(x => IsHidden(x) ? Replacement : x));

    /// <summary>
    /// Prepares an error message. It may repeat what the user typed, so secret keys are left out.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The safe message.</returns>
    internal static string CleanError(string message)
        => Clean(SecretKeyPattern().Replace(message, "#..."));

    /// <summary>
    /// Writes a size the way the website does, with powers of 1000.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The size with its unit.</returns>
    internal static string FormatSize(long bytes)
    {
        var size = (double)bytes;
        var unit = 0;

        while (size >= UnitSize && unit < _units.Length - 1)
        {
            size /= UnitSize;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{size:0.##} {_units[unit]}");
    }

    /// <summary>
    /// Writes a moment in the time zone of the user.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The date and time.</returns>
    internal static string FormatTime(DateTimeOffset moment)
        => moment
            .ToLocalTime()
            .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// Matches the part of a share link that holds the secret key, even when it is incomplete.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("#[A-Za-z0-9_-]+")]
    private static partial Regex SecretKeyPattern();

    /// <summary>
    /// Checks for control and formatting characters.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> when the character has no visible form.</returns>
    private static bool IsHidden(char character)
        => char.GetUnicodeCategory(character)
            is UnicodeCategory.Control
            or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator;
}
