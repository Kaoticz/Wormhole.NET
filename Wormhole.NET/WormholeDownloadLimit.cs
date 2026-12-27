namespace Wormhole;

/// <summary>
/// How many downloads a room allows in total.
/// </summary>
public enum WormholeDownloadLimit
{
    /// <summary>
    /// One download.
    /// </summary>
    One = 1,

    /// <summary>
    /// Five downloads.
    /// </summary>
    Five = 5,

    /// <summary>
    /// Ten downloads.
    /// </summary>
    Ten = 10,

    /// <summary>
    /// Twenty downloads.
    /// </summary>
    Twenty = 20,

    /// <summary>
    /// Fifty downloads.
    /// </summary>
    Fifty = 50,

    /// <summary>
    /// One hundred downloads.
    /// </summary>
    Hundred = 100
}
