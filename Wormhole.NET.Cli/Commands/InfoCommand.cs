using System.CommandLine;
using System.Globalization;
using Spectre.Console;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that shows the files and expiry of a room.
/// </summary>
internal static class InfoCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var room = CommonOptions.CreateRoom();
        var json = CommonOptions.CreateJson();
        var command = new Command("info", "Show the files and expiry of a room, without using up a download.") { room, json };

        command.SetAction((x, cancellationToken) => RunAsync(services, x.GetRequiredValue(room), x.GetValue(json), cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="room">The share link or ID of the room.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunAsync(CliServices services, string room, bool useJson, CancellationToken cancellationToken)
    {
        var link = await RoomFinder.FindLinkAsync(services.History, room, cancellationToken);
        var info = await services.Client.GetRoomInfoAsync(link, cancellationToken);

        if (useJson)
        {
            services.Console.WriteJson(info, CliJsonContext.Default.WormholeRoomInfo);
            return ExitCode.Success;
        }

        services.Console.WriteLine($"Room:      {info.RoomId}");
        services.Console.WriteLine($"Expires:   {SafeText.FormatTime(info.ExpiresAt)}");
        services.Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Downloads: {info.RemainingDownloads} of {info.DownloadLimit} left"));

        if (info.UploadState is not WormholeUploadState.Uploaded)
            services.Console.WriteLine($"Upload:    {DescribeState(info.UploadState)}");

        var table = new Table()
            .AddColumns("File", "Size");

        foreach (var file in info.Files)
            table.AddRow(new Text(SafeText.Clean(file.Path)), new Text(SafeText.FormatSize(file.Size)));

        if (info.Files.Count > 0)
            services.Console.Write(table);

        return ExitCode.Success;
    }

    /// <summary>
    /// Describes an upload whose files cannot be downloaded.
    /// </summary>
    /// <param name="state">The upload state.</param>
    /// <returns>The description.</returns>
    private static string DescribeState(WormholeUploadState state)
        => state switch
        {
            WormholeUploadState.NotStarted => "not started",
            WormholeUploadState.Uploading => "in progress",
            WormholeUploadState.SenderLeft => "the uploader went offline",
            _ => "the files are not stored on Wormhole"
        };
}
