using System.CommandLine;
using System.Globalization;
using Spectre.Console;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that lists owned rooms.
/// </summary>
internal static class ListCommand
{
    private const int CheckConcurrency = 5;

    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var all = new Option<bool>("--all") { Description = "Do not ask Wormhole which rooms still exist." };
        var json = CommonOptions.CreateJson();
        var command = new Command("list", "List the rooms in the upload history that still exist.") { all, json };

        command.SetAction((x, cancellationToken) => RunAsync(services, x.GetValue(all), x.GetValue(json), cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="includeAll">Whether to skip the check against the server.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunAsync(CliServices services, bool includeAll, bool useJson, CancellationToken cancellationToken)
    {
        var rooms = await services.History.ListAsync(cancellationToken);

        if (!includeAll)
            rooms = await SelectExistingAsync(services.Client, rooms, cancellationToken);

        if (useJson)
        {
            var result = rooms
                .Select(x => new RoomJson(x.Link.RoomId, null, x.ExpiresAt, (int)x.DownloadLimit, x.Files))
                .ToArray();
            services.Console.WriteJson(result, CliJsonContext.Default.IReadOnlyListRoomJson);

            return ExitCode.Success;
        }

        if (rooms.Count is 0)
        {
            services.Console.WriteNote("There are no rooms.");
            return ExitCode.Success;
        }

        var table = new Table()
            .AddColumns("Room", "Files", "Size", "Expires", "Download limit");

        foreach (var room in rooms)
        {
            table.AddRow(
                new Text(room.Link.RoomId),
                new Text(DescribeFiles(room.Files)),
                new Text(SafeText.FormatSize(room.Files.Sum(x => x.Size))),
                new Text(SafeText.FormatTime(room.ExpiresAt)),
                new Text(room.DownloadLimit.ToString("D")));
        }

        services.Console.Write(table);
        return ExitCode.Success;
    }

    /// <summary>
    /// Keeps the rooms that still exist.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="rooms">The rooms.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The existing rooms, in the same order.</returns>
    private static async Task<IReadOnlyList<WormholeRoom>> SelectExistingAsync(
        IWormholeClient client,
        IReadOnlyList<WormholeRoom> rooms,
        CancellationToken cancellationToken)
    {
        var exists = new bool[rooms.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = CheckConcurrency, CancellationToken = cancellationToken };

        await Parallel.ForAsync(0, rooms.Count, options, async (index, checkToken) =>
            exists[index] = await client.ExistsAsync(rooms[index].Link, checkToken));

        return rooms
            .Where((_, index) => exists[index])
            .ToArray();
    }

    /// <summary>
    /// Names the first file of a room and counts the others.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>The description.</returns>
    private static string DescribeFiles(IReadOnlyList<WormholeRoomFile> files)
        => files switch
        {
            [] => "",
            [var file] => SafeText.Clean(file.Path),
            [var file, ..] => string.Create(CultureInfo.InvariantCulture, $"{SafeText.Clean(file.Path)} and {files.Count - 1} more")
        };
}
