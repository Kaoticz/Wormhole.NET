using System.CommandLine;
using System.CommandLine.Invocation;
using Wormhole.Cli.Commands;
using Wormhole.Cli.Output;

namespace Wormhole.Cli;

/// <summary>
/// The <c>wormhole</c> command.
/// </summary>
internal static class CliApplication
{
    /// <summary>
    /// Runs a command line.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <param name="services">What the commands work with.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> RunAsync(IReadOnlyList<string> args, CliServices services, CancellationToken cancellationToken = default)
    {
        var root = new RootCommand("Share files through wormhole.app, encrypted end to end. This is an unofficial client.")
        {
            UploadCommand.Create(services),
            ListCommand.Create(services),
            LinkCommand.Create(services),
            InfoCommand.Create(services),
            ExpireCommand.Create(services),
            DownloadCommand.Create(services),
            DeleteCommand.Create(services),
            ForgetCommand.Create(services)
        };

        // By default an argument that starts with '@' is replaced by the contents of that file.
        var result = root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });

        if (result.Action is ParseErrorAction)
        {
            foreach (var error in result.Errors)
                services.Console.WriteNote($"Error: {SafeText.CleanError(error.Message)}");

            services.Console.WriteNote("Use --help to see how the command works.");
            return ExitCode.InvalidArguments;
        }

        try
        {
            return await result.InvokeAsync(new InvocationConfiguration { EnableDefaultExceptionHandler = false }, cancellationToken);
        }
        catch (Exception ex)
        {
            services.Console.WriteNote($"Error: {(ex is OperationCanceledException ? "The command was cancelled." : SafeText.CleanError(ex.Message))}");
            return GetExitCode(ex);
        }
    }

    /// <summary>
    /// Picks the exit code that describes a failure.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The exit code.</returns>
    private static int GetExitCode(Exception exception)
        => exception switch
        {
            CliException ex => ex.ExitCode,
            WormholeRoomGoneException => ExitCode.RoomGone,
            WormholeInvalidKeyException => ExitCode.NotPermitted,
            WormholeUploadTooLargeException or WormholeRoomNotReadyException => ExitCode.NeedsDirectTransfer,
            _ => ExitCode.Failure
        };
}
