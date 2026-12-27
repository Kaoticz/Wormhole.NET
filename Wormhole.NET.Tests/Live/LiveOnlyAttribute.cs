namespace Wormhole.Tests.Live;

/// <summary>
/// Skips tests that contact the real service unless they are asked for.
/// </summary>
internal sealed class LiveOnlyAttribute() : SkipAttribute($"Set {_variableName}=1 to contact the real service.")
{
    private const string _variableName = "WORMHOLE_LIVE_TESTS";

    /// <summary>
    /// Decides whether to skip a test.
    /// </summary>
    /// <param name="context">The test.</param>
    /// <returns><see langword="true"/> to skip it.</returns>
    public override Task<bool> ShouldSkip(TestRegisteredContext context)
        => Task.FromResult(Environment.GetEnvironmentVariable(_variableName) is not "1");
}
