using Spectre.Console;

namespace Wormhole.Cli.Output;

/// <summary>
/// Shows the progress of a transfer as one bar per step.
/// </summary>
/// <param name="context">The live display.</param>
internal sealed class SpectreTransferProgress(ProgressContext context) : IProgress<WormholeTransferProgress>
{
    private readonly ProgressContext _context = context;
    private readonly Dictionary<WormholeTransferStage, ProgressTask> _tasks = [];

    /// <summary>
    /// Updates the bar of the current step. The library sends one report at a time.
    /// </summary>
    /// <param name="value">The progress.</param>
    public void Report(WormholeTransferProgress value)
    {
        if (!_tasks.TryGetValue(value.Stage, out var task))
        {
            task = _context.AddTask(value.Stage.ToString(), maxValue: value.TotalBytes);
            _tasks[value.Stage] = task;
        }

        task.Value = value.CompletedBytes;
    }
}
