namespace Wormhole;

/// <summary>
/// How far an upload or download has got.
/// </summary>
/// <param name="Stage">The current step.</param>
/// <param name="CompletedBytes">The encrypted bytes handled so far in this step.</param>
/// <param name="TotalBytes">The encrypted bytes to handle in this step.</param>
public sealed record WormholeTransferProgress(WormholeTransferStage Stage, long CompletedBytes, long TotalBytes);
