namespace Wormhole;

/// <summary>
/// A failure while working with a room on Wormhole.
/// </summary>
public class WormholeException : Exception
{
    /// <summary>
    /// Initializes the exception.
    /// </summary>
    /// <param name="message">The error message. It must not hold keys, tokens or share links.</param>
    /// <param name="innerException">The original failure, if there is one.</param>
    internal WormholeException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}
