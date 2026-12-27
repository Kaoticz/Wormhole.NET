namespace Wormhole.Tests;

/// <summary>
/// Records progress as it is reported.
/// </summary>
internal sealed class ProgressRecorder : IProgress<WormholeTransferProgress>
{
    /// <summary>
    /// Gets the reports so far.
    /// </summary>
    internal List<WormholeTransferProgress> Reports { get; } = [];

    /// <summary>
    /// Records a report.
    /// </summary>
    /// <param name="value">The report.</param>
    public void Report(WormholeTransferProgress value)
        => Reports.Add(value);
}
