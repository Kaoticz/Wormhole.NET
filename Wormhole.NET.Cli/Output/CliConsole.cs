using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Wormhole.Cli.Output;

/// <summary>
/// Sends results to the standard output, and progress, questions and errors to the standard error.
/// </summary>
internal sealed class CliConsole
{
    // Wide enough to keep a table row on one line when the output goes to a file or another program.
    private const int _redirectedWidth = 1000;

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly IAnsiConsole _richOutput;
    private readonly IAnsiConsole _richError;
    private readonly bool _canAsk;
    private readonly bool _showsProgress;

    /// <summary>
    /// Initializes the console.
    /// </summary>
    /// <param name="input">Where answers are read from.</param>
    /// <param name="output">The standard output.</param>
    /// <param name="error">The standard error.</param>
    /// <param name="canAsk">Whether a person can answer questions.</param>
    /// <param name="showsProgress">Whether progress bars can be shown.</param>
    /// <param name="isOutputRedirected">Whether the output goes somewhere other than a terminal.</param>
    internal CliConsole(TextReader input, TextWriter output, TextWriter error, bool canAsk, bool showsProgress, bool isOutputRedirected)
    {
        _input = input;
        _output = output;
        _error = error;
        _canAsk = canAsk;
        _showsProgress = showsProgress;
        _richOutput = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(output) });
        _richError = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(error) });

        if (isOutputRedirected)
            _richOutput.Profile.Width = _redirectedWidth;
    }

    /// <summary>
    /// Creates the console of the current process.
    /// </summary>
    /// <returns>The console.</returns>
    internal static CliConsole CreateDefault()
        => new(Console.In, Console.Out, Console.Error, !Console.IsInputRedirected, !Console.IsErrorRedirected, Console.IsOutputRedirected);

    /// <summary>
    /// Writes a line of the result. It is never wrapped or colored, so links can be copied and piped.
    /// </summary>
    /// <param name="text">The text.</param>
    internal void WriteLine(string text)
        => _output.WriteLine(text);

    /// <summary>
    /// Writes a formatted part of the result.
    /// </summary>
    /// <param name="content">The content.</param>
    internal void Write(IRenderable content)
        => _richOutput.Write(content);

    /// <summary>
    /// Writes the result as JSON.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="value">The result.</param>
    /// <param name="typeInfo">How the result is written.</param>
    internal void WriteJson<T>(T value, JsonTypeInfo<T> typeInfo)
        => _output.WriteLine(JsonSerializer.Serialize(value, typeInfo));

    /// <summary>
    /// Writes a note that is not part of the result.
    /// </summary>
    /// <param name="text">The text.</param>
    internal void WriteNote(string text)
        => _error.WriteLine(text);

    /// <summary>
    /// Asks a question whose default answer is no.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true"/> when the answer is yes.</returns>
    /// <exception cref="CliException">Thrown when there is no terminal to ask on.</exception>
    internal bool Confirm(string question)
    {
        if (!_canAsk)
            throw new CliException(ExitCode.InvalidArguments, $"{question} There is no terminal to ask on. Use --yes to confirm.");

        _error.Write($"{question} [y/N] ");
        var answer = _input
            .ReadLine()?
            .Trim();

        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
            || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runs a transfer while showing its progress, when there is a terminal to show it on.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="transfer">The transfer.</param>
    /// <returns>The result of the transfer.</returns>
    internal async Task<T> RunWithProgressAsync<T>(Func<IProgress<WormholeTransferProgress>?, Task<T>> transfer)
    {
        if (!_showsProgress)
            return await transfer(null);

        return await _richError
            .Progress()
            .AutoClear(true)
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new TransferSpeedColumn(),
                new RemainingTimeColumn())
            .StartAsync(x => transfer(new SpectreTransferProgress(x)));
    }
}
