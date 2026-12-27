namespace Wormhole;

/// <summary>
/// An unexpected response from Wormhole. Its internal API may have changed.
/// </summary>
public sealed class WormholeProtocolException : WormholeException
{
    /// <summary>
    /// Initializes the exception.
    /// </summary>
    /// <param name="message">The error message. It must not hold keys, tokens or share links.</param>
    /// <param name="innerException">The original failure, if there is one.</param>
    internal WormholeProtocolException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}
