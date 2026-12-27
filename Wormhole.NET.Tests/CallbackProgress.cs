namespace Wormhole.Tests;

/// <summary>
/// Runs an action at every progress report.
/// </summary>
/// <param name="callback">The action.</param>
internal sealed class CallbackProgress(Action callback) : IProgress<WormholeTransferProgress>
{
    /// <summary>
    /// Runs the action.
    /// </summary>
    /// <param name="value">The report, which is ignored.</param>
    public void Report(WormholeTransferProgress value)
        => callback();
}
