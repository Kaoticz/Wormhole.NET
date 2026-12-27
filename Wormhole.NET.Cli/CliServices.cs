using Wormhole.Cli.Output;

namespace Wormhole.Cli;

/// <summary>
/// What the commands work with.
/// </summary>
/// <param name="Client">The client.</param>
/// <param name="History">The upload history.</param>
/// <param name="Console">Where results, progress and errors go.</param>
internal sealed record CliServices(IWormholeClient Client, IWormholeUploadHistory History, CliConsole Console);
