using System.CommandLine;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that recovers a share link from the upload history.
/// </summary>
internal static class LinkCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var roomId = new Argument<string>("room-id") { Description = "The ID of a room in the upload history." };
        var json = CommonOptions.CreateJson();
        var command = new Command("link", "Print the share link of a room in the upload history, if the room still exists.") { roomId, json };

        command.SetAction((x, cancellationToken) => RunAsync(services, x.GetRequiredValue(roomId), x.GetValue(json), cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="roomId">The ID of the room.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the room is not in the history, or no longer exists.</exception>
    private static async Task<int> RunAsync(CliServices services, string roomId, bool useJson, CancellationToken cancellationToken)
    {
        var room = await RoomFinder.FindOwnedRoomAsync(services.History, roomId, cancellationToken);

        if (!await services.Client.ExistsAsync(room.Link, cancellationToken))
            throw new CliException(ExitCode.RoomGone, $"The room '{room.Link.RoomId}' no longer exists.");

        if (useJson)
            services.Console.WriteJson(new LinkJson(room.Link.RoomId, room.Link.ToString()), CliJsonContext.Default.LinkJson);
        else
            services.Console.WriteLine(room.Link.ToString());

        return ExitCode.Success;
    }
}
