namespace Wormhole.Tests.Library;

/// <summary>
/// Checks that the test runner works.
/// </summary>
public sealed class SetupTests
{
    /// <summary>
    /// Runs one trivial assertion.
    /// </summary>
    [Test]
    public async Task TestRunnerWorks()
        => await Assert.That(Environment.Version.Major).IsGreaterThanOrEqualTo(10);
}
