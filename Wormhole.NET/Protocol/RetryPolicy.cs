using System.Net;

namespace Wormhole.Protocol;

/// <summary>
/// Repeats requests that fail for reasons that often go away by themselves.
/// </summary>
/// <param name="firstDelay">How long to wait before the first repeat. The wait doubles each time.</param>
internal sealed class RetryPolicy(TimeSpan firstDelay)
{
    /// <summary>
    /// How many times a request is tried in total.
    /// </summary>
    internal const int MaxAttempts = 5;

    private readonly TimeSpan _firstDelay = firstDelay;

    /// <summary>
    /// Runs an action, repeating it after transient failures.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="action">The action to run. It must be safe to repeat.</param>
    /// <param name="cancellationToken">Cancels the action and the waits.</param>
    /// <returns>The result of the action.</returns>
    /// <exception cref="WormholeException">Thrown when the last attempt also fails.</exception>
    internal async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt < MaxAttempts; attempt++)
        {
            try
            {
                return await action(cancellationToken);
            }
            catch (Exception ex) when (IsTransient(ex, cancellationToken))
            {
                await Task.Delay(_firstDelay * (1 << (attempt - 1)), cancellationToken);
            }
        }

        return await RunOnceAsync(action, cancellationToken);
    }

    /// <summary>
    /// Runs an action that must not be repeated.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="action">The action to run.</param>
    /// <param name="cancellationToken">Cancels the action.</param>
    /// <returns>The result of the action.</returns>
    /// <exception cref="WormholeException">Thrown when the service cannot be reached or is failing.</exception>
    internal static async Task<T> RunOnceAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action(cancellationToken);
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            throw ex is HttpRequestException { StatusCode: { } statusCode }
                ? new WormholeException($"Wormhole is not working right now (status {(int)statusCode}).", ex)
                : new WormholeException("The connection to Wormhole failed.", ex);
        }
    }

    /// <summary>
    /// Checks whether a failure is worth another attempt.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="cancellationToken">The token of the caller, which tells its cancellation apart from a timeout.</param>
    /// <returns><see langword="true"/> for network errors, timeouts and server errors.</returns>
    private static bool IsTransient(Exception exception, CancellationToken cancellationToken)
        => exception switch
        {
            HttpRequestException { StatusCode: { } statusCode } =>
                statusCode is >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests,
            HttpRequestException or IOException => true,
            OperationCanceledException => !cancellationToken.IsCancellationRequested,
            _ => false
        };
}
