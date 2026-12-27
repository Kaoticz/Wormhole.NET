namespace Wormhole.Rooms;

/// <summary>
/// Adds up the bytes of a transfer and reports them. It can be used from several threads.
/// </summary>
/// <param name="progress">Receives the progress, if anyone is interested.</param>
/// <param name="stage">The current step.</param>
/// <param name="totalBytes">The bytes to handle in this step.</param>
internal sealed class ProgressReporter(IProgress<WormholeTransferProgress>? progress, WormholeTransferStage stage, long totalBytes)
{
    private readonly Lock _lock = new();
    private readonly IProgress<WormholeTransferProgress>? _progress = progress;
    private readonly WormholeTransferStage _stage = stage;
    private readonly long _totalBytes = totalBytes;
    private long _completedBytes;

    /// <summary>
    /// Reports more finished bytes. Reports are sent one at a time, so they never go backwards.
    /// </summary>
    /// <param name="bytes">How many more bytes were handled.</param>
    internal void Add(int bytes)
    {
        lock (_lock)
        {
            _completedBytes += bytes;
            _progress?.Report(new WormholeTransferProgress(_stage, _completedBytes, _totalBytes));
        }
    }
}
