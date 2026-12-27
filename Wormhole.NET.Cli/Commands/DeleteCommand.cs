using System.CommandLine;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that deletes a room.
/// </summary>
internal static class DeleteCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var room = CommonOptions.CreateRoom();
        var yes = CommonOptions.CreateYes();
        var json = CommonOptions.CreateJson();
        var command = new Command("delete", "Delete a room for everyone. Any valid share link is enough.") { room, yes, json };

        command.SetAction((x, cancellationToken) => RunAsync(
            services,
            x.GetRequiredValue(room),
            x.GetValue(yes),
            x.GetValue(json),
            cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="room">The share link or ID of the room.</param>
    /// <param name="isConfirmed">Whether the user already agreed.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the room cannot be found, or there is no terminal to ask on.</exception>
    private static async Task<int> RunAsync(CliServices services, string room, bool isConfirmed, bool useJson, CancellationToken cancellationToken)
    {
        var link = await RoomFinder.FindLinkAsync(services.History, room, cancellationToken);

        if (!isConfirmed && !services.Console.Confirm($"Delete the room '{link.RoomId}' for everyone?"))
            return ExitCode.Success;

        await services.Client.DeleteAsync(link, cancellationToken);

        if (useJson)
            services.Console.WriteJson(new DeletedJson(link.RoomId, true), CliJsonContext.Default.DeletedJson);
        else
            services.Console.WriteLine($"The room '{link.RoomId}' was deleted.");

        await services.History.RemoveAsync(link.RoomId, cancellationToken);
        return ExitCode.Success;
    }
}
