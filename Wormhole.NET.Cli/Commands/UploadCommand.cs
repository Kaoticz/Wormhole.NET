using System.CommandLine;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that uploads files to a new room.
/// </summary>
internal static class UploadCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var paths = new Argument<string[]>("path") { Description = "The files and folders to upload.", Arity = ArgumentArity.OneOrMore };
        var lifetime = CommonOptions.CreateLifetime("How long the room lasts. Defaults to 24h.");
        var downloadLimit = CommonOptions.CreateDownloadLimit("How many downloads the room allows. Defaults to 100.");
        var noHistory = new Option<bool>("--no-history")
        {
            Description = "Do not keep the room in the upload history. Its link cannot be looked up and its expiry cannot be changed later."
        };
        var json = CommonOptions.CreateJson();
        var command = new Command("upload", "Upload files and print the share link.") { paths, lifetime, downloadLimit, noHistory, json };

        command.SetAction((x, cancellationToken) => RunAsync(
            services,
            x.GetRequiredValue(paths),
            CommonOptions.Lifetimes[x.GetValue(lifetime) ?? "24h"],
            CommonOptions.DownloadLimits[x.GetValue(downloadLimit) ?? "100"],
            !x.GetValue(noHistory),
            x.GetValue(json),
            cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="paths">The local files and folders.</param>
    /// <param name="lifetime">The lifetime.</param>
    /// <param name="downloadLimit">The download limit.</param>
    /// <param name="useHistory">Whether to keep the room in the upload history.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the paths cannot be uploaded together.</exception>
    private static async Task<int> RunAsync(
        CliServices services,
        IReadOnlyList<string> paths,
        WormholeRoomLifetime lifetime,
        WormholeDownloadLimit downloadLimit,
        bool useHistory,
        bool useJson,
        CancellationToken cancellationToken)
    {
        var files = SelectFiles(paths);
        var room = await services.Console.RunWithProgressAsync(
            x => services.Client.UploadAsync(files, lifetime, downloadLimit, x, cancellationToken));

        if (useHistory)
            await SaveAsync(services, room);

        if (useJson)
        {
            var result = new RoomJson(room.Link.RoomId, room.Link.ToString(), room.ExpiresAt, (int)room.DownloadLimit, room.Files);
            services.Console.WriteJson(result, CliJsonContext.Default.RoomJson);
        }
        else
        {
            services.Console.WriteNote($"Expires on {SafeText.FormatTime(room.ExpiresAt)} or after {room.DownloadLimit:D} downloads.");
            services.Console.WriteLine(room.Link.ToString());
        }

        return ExitCode.Success;
    }

    /// <summary>
    /// Collects the files to upload.
    /// </summary>
    /// <param name="paths">The local files and folders.</param>
    /// <returns>The files.</returns>
    /// <exception cref="CliException">Thrown when a path does not exist, there are no files, or two would have the same name.</exception>
    private static WormholeFile[] SelectFiles(IReadOnlyList<string> paths)
    {
        var missingPath = paths.FirstOrDefault(x => !Path.Exists(x));

        if (missingPath is not null)
            throw new CliException(ExitCode.InvalidArguments, $"The path '{missingPath}' does not exist.");

        var files = paths
            .SelectMany(x => Directory.Exists(x) ? WormholeFile.FromDirectory(x) : [WormholeFile.FromPath(x)])
            .ToArray();

        if (files.Length is 0)
            throw new CliException(ExitCode.InvalidArguments, "There are no files to upload.");

        var repeated = files
            .GroupBy(x => x.RoomPath)
            .FirstOrDefault(x => x.Count() > 1);

        return repeated is null
            ? files
            : throw new CliException(ExitCode.InvalidArguments, $"Two files would be named '{repeated.Key}' in the room.");
    }

    /// <summary>
    /// Keeps the room in the upload history. A failure is only a warning, because the share link must still be printed.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="room">The new room.</param>
    private static async Task SaveAsync(CliServices services, WormholeRoom room)
    {
        try
        {
            await services.History.SaveAsync(room, CancellationToken.None);
        }
        catch (Exception ex)
        {
            services.Console.WriteNote($"Warning: the room was not saved in the upload history. {SafeText.CleanError(ex.Message)}");
        }
    }
}
