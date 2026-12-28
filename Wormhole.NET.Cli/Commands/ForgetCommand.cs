using System.CommandLine;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that removes rooms from the upload history without deleting them from Wormhole.
/// </summary>
internal static class ForgetCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var room = CommonOptions.CreateRoom();
        room.Arity = ArgumentArity.ZeroOrOne;
        var all = new Option<bool>("--all") { Description = "Forget every room in the upload history." };
        var yes = CommonOptions.CreateYes();
        var json = CommonOptions.CreateJson();
        var command = new Command("forget", "Remove rooms from the upload history. By default, the rooms stay on Wormhole until they expire.") { room, all, yes, json };

        command.Validators.Add(x =>
        {
            var hasRoom = x.GetResult(room) is { Tokens.Count: > 0 };

            if (hasRoom == x.GetValue(all))
                x.AddError("Use either a room or --all.");
        });

        command.SetAction((x, cancellationToken) => RunAsync(
            services,
            x.GetValue(all) ? null : x.GetValue(room),
            x.GetValue(yes),
            x.GetValue(json),
            cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="roomText">The share link or ID of the room, or <see langword="null"/> to forget every room.</param>
    /// <param name="isConfirmed">Whether the user already agreed.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the room is not in the history, or there is no terminal to ask on.</exception>
    private static async Task<int> RunAsync(CliServices services, string? roomText, bool isConfirmed, bool useJson, CancellationToken cancellationToken)
    {
        var rooms = roomText is null
            ? await services.History.ListAsync(cancellationToken)
            : [await RoomFinder.FindOwnedRoomAsync(services.History, roomText, cancellationToken)];
        var description = roomText is null ? $"{rooms.Count} room(s)" : $"the room '{rooms[0].Link.RoomId}'";

        if (rooms.Count > 0
            && !isConfirmed
            && !services.Console.Confirm($"Forget {description}? The share link and the ability to change the expiry are lost, but nothing is deleted from Wormhole."))
        {
            return ExitCode.Success;
        }

        foreach (var room in rooms)
            await services.History.RemoveAsync(room.Link.RoomId, cancellationToken);

        if (useJson)
        {
            var roomIds = rooms
                .Select(x => x.Link.RoomId)
                .ToArray();
            services.Console.WriteJson(new ForgottenJson(roomIds), CliJsonContext.Default.ForgottenJson);
        }
        else
        {
            services.Console.WriteLine(rooms.Count is 0 ? "The upload history is already empty." : $"Removed {description} from the upload history.");
        }

        return ExitCode.Success;
    }
}
