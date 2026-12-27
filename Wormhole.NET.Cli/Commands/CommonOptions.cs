using System.CommandLine;

namespace Wormhole.Cli.Commands;

/// <summary>
/// Arguments and options shared by several commands.
/// </summary>
internal static class CommonOptions
{
    /// <summary>
    /// The lifetimes that can be chosen, as typed by the user.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, WormholeRoomLifetime> Lifetimes = new Dictionary<string, WormholeRoomLifetime>
    {
        ["1h"] = WormholeRoomLifetime.OneHour,
        ["2h"] = WormholeRoomLifetime.TwoHours,
        ["6h"] = WormholeRoomLifetime.SixHours,
        ["12h"] = WormholeRoomLifetime.TwelveHours,
        ["24h"] = WormholeRoomLifetime.OneDay
    };

    /// <summary>
    /// The download limits that can be chosen, as typed by the user.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, WormholeDownloadLimit> DownloadLimits = Enum
        .GetValues<WormholeDownloadLimit>()
        .ToDictionary(x => x.ToString("D"));

    /// <summary>
    /// Creates the option that writes the result as JSON.
    /// </summary>
    /// <returns>The option.</returns>
    internal static Option<bool> CreateJson()
        => new("--json") { Description = "Write the result as JSON." };

    /// <summary>
    /// Creates the option that skips confirmation.
    /// </summary>
    /// <returns>The option.</returns>
    internal static Option<bool> CreateYes()
        => new("--yes", "-y") { Description = "Do not ask for confirmation." };

    /// <summary>
    /// Creates the argument that names a room.
    /// </summary>
    /// <returns>The argument.</returns>
    internal static Argument<string> CreateRoom()
        => new("room") { Description = "The share link, in quotes, or the ID of a room in the upload history." };

    /// <summary>
    /// Creates the option that sets the lifetime.
    /// </summary>
    /// <param name="description">The description of the option.</param>
    /// <returns>The option.</returns>
    internal static Option<string> CreateLifetime(string description)
        => CreateChoice("--expires", description, Lifetimes.Keys);

    /// <summary>
    /// Creates the option that sets the download limit.
    /// </summary>
    /// <param name="description">The description of the option.</param>
    /// <returns>The option.</returns>
    internal static Option<string> CreateDownloadLimit(string description)
        => CreateChoice("--downloads", description, DownloadLimits.Keys);

    /// <summary>
    /// Creates an option that only accepts some values.
    /// </summary>
    /// <param name="name">The name of the option.</param>
    /// <param name="description">The description of the option.</param>
    /// <param name="values">The accepted values.</param>
    /// <returns>The option.</returns>
    private static Option<string> CreateChoice(string name, string description, IEnumerable<string> values)
    {
        var option = new Option<string>(name) { Description = description, HelpName = string.Join('|', values) };
        option.AcceptOnlyFromAmong(values.ToArray());

        return option;
    }
}
