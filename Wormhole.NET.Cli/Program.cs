using Wormhole;
using Wormhole.Cli;
using Wormhole.Cli.Output;

// Long enough to send one piece of about 5 MB over a slow connection.
using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

return await CliApplication.RunAsync(args, new CliServices(
    new WormholeClient(httpClient),
    new WormholeUploadHistory(HistoryLocation.GetFilePath()),
    CliConsole.CreateDefault()));
