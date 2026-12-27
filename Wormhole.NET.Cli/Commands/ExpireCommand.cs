using System.CommandLine;
using Wormhole.Cli.Output;

namespace Wormhole.Cli.Commands;

/// <summary>
/// The command that changes the expiry of an owned room.
/// </summary>
internal static class ExpireCommand
{
    /// <summary>
    /// Creates the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <returns>The command.</returns>
    internal static Command Create(CliServices services)
    {
        var room = CommonOptions.CreateRoom();
        var lifetime = CommonOptions.CreateLifetime("The new lifetime, counted from the room's creation.");
        var downloadLimit = CommonOptions.CreateDownloadLimit("The new download limit, including downloads already used.");
        var yes = CommonOptions.CreateYes();
        var json = CommonOptions.CreateJson();
        var command = new Command("expire", "Change the expiry of a room in the upload history.") { room, lifetime, downloadLimit, yes, json };

        command.Validators.Add(x =>
        {
            if (x.GetResult(lifetime) is null && x.GetResult(downloadLimit) is null)
                x.AddError("Use --expires, --downloads or both.");
        });

        command.SetAction((x, cancellationToken) => RunAsync(
            services,
            x.GetRequiredValue(room),
            x.GetValue(lifetime) is { } lifetimeText ? CommonOptions.Lifetimes[lifetimeText] : null,
            x.GetValue(downloadLimit) is { } limitText ? CommonOptions.DownloadLimits[limitText] : null,
            x.GetValue(yes),
            x.GetValue(json),
            cancellationToken));

        return command;
    }

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">What the command works with.</param>
    /// <param name="roomText">The share link or ID of the room.</param>
    /// <param name="lifetime">The new lifetime, if it changes.</param>
    /// <param name="downloadLimit">The new download limit, if it changes.</param>
    /// <param name="isConfirmed">Whether the user already agreed to end the room.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="CliException">Thrown when the room is not in the history, or there is no terminal to ask on.</exception>
    private static async Task<int> RunAsync(
        CliServices services,
        string roomText,
        WormholeRoomLifetime? lifetime,
        WormholeDownloadLimit? downloadLimit,
        bool isConfirmed,
        bool useJson,
        CancellationToken cancellationToken)
    {
        var room = await RoomFinder.FindOwnedRoomAsync(services.History, roomText, cancellationToken);
        var info = await services.Client.GetRoomInfoAsync(room.Link, cancellationToken);
        var endsRoom = EndsRoom(room, info, lifetime, downloadLimit);

        if (endsRoom && !isConfirmed && !services.Console.Confirm("This expiry has already been reached, so the room ends now. Continue?"))
            return ExitCode.Success;

        try
        {
            room = await services.Client.UpdateExpiryAsync(room, lifetime, downloadLimit, cancellationToken);
        }
        catch (WormholeRoomGoneException) when (endsRoom)
        {
            await services.History.RemoveAsync(room.Link.RoomId, cancellationToken);
            WriteResult(services.Console, new ExpiryJson(room.Link.RoomId, true, null, null), "The room has ended.", useJson);

            return ExitCode.Success;
        }

        await services.History.SaveAsync(room, cancellationToken);
        WriteResult(
            services.Console,
            new ExpiryJson(room.Link.RoomId, false, room.ExpiresAt, (int)room.DownloadLimit),
            $"The room expires on {SafeText.FormatTime(room.ExpiresAt)} or after {room.DownloadLimit:D} downloads.",
            useJson);

        return ExitCode.Success;
    }

    /// <summary>
    /// Checks whether a new expiry was already reached.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="info">The current state of the room.</param>
    /// <param name="lifetime">The new lifetime, if it changes.</param>
    /// <param name="downloadLimit">The new download limit, if it changes.</param>
    /// <returns><see langword="true"/> when the change ends the room.</returns>
    private static bool EndsRoom(WormholeRoom room, WormholeRoomInfo info, WormholeRoomLifetime? lifetime, WormholeDownloadLimit? downloadLimit)
    {
        var usedDownloads = info.DownloadLimit - info.RemainingDownloads;

        return (lifetime is { } lifetimeValue && room.CreatedAt.AddSeconds((int)lifetimeValue) <= DateTimeOffset.UtcNow)
            || (downloadLimit is { } limitValue && (int)limitValue <= usedDownloads);
    }

    /// <summary>
    /// Writes the result.
    /// </summary>
    /// <param name="console">Where the result goes.</param>
    /// <param name="result">The result as JSON.</param>
    /// <param name="text">The result as text.</param>
    /// <param name="useJson">Whether to write JSON.</param>
    private static void WriteResult(CliConsole console, ExpiryJson result, string text, bool useJson)
    {
        if (useJson)
            console.WriteJson(result, CliJsonContext.Default.ExpiryJson);
        else
            console.WriteLine(text);
    }
}
