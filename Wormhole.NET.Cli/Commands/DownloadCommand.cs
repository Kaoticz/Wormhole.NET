using System.CommandLine;
using System.IO.Enumeration;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that downloads files from a room.
/// </summary>
internal static class DownloadCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var room = CommonOptions.CreateRoom();
        var patterns = new Option<string[]>("--file", "-f")
        {
            Description = "Only download files that match, such as '*.pdf' or 'photos/*'. A pattern without '/' is compared with the file name alone. Can be repeated."
        };
        var output = new Option<string>("--output", "-o")
        {
            Description = "The folder that receives the files.",
            DefaultValueFactory = _ => "."
        };
        var overwrite = new Option<bool>("--overwrite") { Description = "Replace files that already exist." };
        var json = CommonOptions.CreateJson();
        var command = new Command("download", "Download files from a room. This uses up one download, however many files are chosen.")
        {
            room, patterns, output, overwrite, json
        };

        command.SetAction((x, cancellationToken) => RunAsync(
            services,
            x.GetRequiredValue(room),
            x.GetValue(patterns) ?? Array.Empty<string>(),
            x.GetRequiredValue(output),
            x.GetValue(overwrite),
            x.GetValue(json),
            cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="room">The share link or ID of the room.</param>
    /// <param name="patterns">The patterns that select files, or none to select them all.</param>
    /// <param name="directory">The destination folder.</param>
    /// <param name="overwrite">Whether to replace existing files.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the folder is empty text, or no file matches.</exception>
    private static async Task<int> RunAsync(
        CliServices services,
        string room,
        IReadOnlyList<string> patterns,
        string directory,
        bool overwrite,
        bool useJson,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new CliException(ExitCode.InvalidArguments, "The output folder is empty.");

        var link = await RoomFinder.FindLinkAsync(services.History, room, cancellationToken);
        var files = await services.Console.RunWithProgressAsync(x => services.Client.DownloadAsync(
            link,
            directory,
            file => patterns.Count is 0 || patterns.Any(pattern => Matches(pattern, file.Path)),
            overwrite,
            x,
            cancellationToken));

        if (files.Count is 0)
            throw new CliException(ExitCode.InvalidArguments, "No file in the room matches. No download was used.");

        if (useJson)
        {
            var result = files
                .Select(x => new DownloadedFileJson(x.File.Path, x.File.Size, x.LocalPath))
                .ToArray();
            services.Console.WriteJson(result, CliJsonContext.Default.IReadOnlyListDownloadedFileJson);

            return ExitCode.Success;
        }

        foreach (var file in files)
            services.Console.WriteLine(SafeText.Clean(file.LocalPath));

        return ExitCode.Success;
    }

    /// <summary>
    /// Checks a file against a pattern, where <c>*</c> stands for any text and <c>?</c> for any character.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="path">The path of the file in the room.</param>
    /// <returns><see langword="true"/> when the file matches.</returns>
    private static bool Matches(string pattern, string path)
    {
        var name = pattern.Contains('/') ? path : path[(path.LastIndexOf('/') + 1)..];
        return FileSystemName.MatchesSimpleExpression(pattern, name, false);
    }
}
