namespace Wormhole;

/// <summary>
/// How long a room lasts, in seconds from its creation.
/// </summary>
public enum WormholeRoomLifetime
{
    /// <summary>
    /// One hour.
    /// </summary>
    OneHour = 3600,

    /// <summary>
    /// Two hours.
    /// </summary>
    TwoHours = 7200,

    /// <summary>
    /// Six hours.
    /// </summary>
    SixHours = 21600,

    /// <summary>
    /// Twelve hours.
    /// </summary>
    TwelveHours = 43200,

    /// <summary>
    /// One day.
    /// </summary>
    OneDay = 86400
}
