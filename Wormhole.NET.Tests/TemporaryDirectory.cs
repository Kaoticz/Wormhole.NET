namespace Wormhole.Tests;

/// <summary>
/// A folder that is deleted at the end of a test.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    /// <summary>
    /// Gets the full path of the folder.
    /// </summary>
    internal string FullPath { get; } = Directory.CreateTempSubdirectory("wormhole-net-tests-").FullName;

    /// <summary>
    /// Deletes the folder.
    /// </summary>
    public void Dispose()
        => Directory.Delete(FullPath, true);

    /// <summary>
    /// Builds the path of a file in the folder.
    /// </summary>
    /// <param name="relativePath">The path within the folder, separated by <c>/</c>.</param>
    /// <returns>The full path.</returns>
    internal string GetPath(string relativePath)
        => Path.GetFullPath(Path.Join(FullPath, relativePath));

    /// <summary>
    /// Writes a file in the folder.
    /// </summary>
    /// <param name="relativePath">The path within the folder, separated by <c>/</c>.</param>
    /// <param name="data">The contents.</param>
    /// <returns>The full path of the file.</returns>
    internal string WriteFile(string relativePath, byte[] data)
    {
        var path = GetPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? FullPath);
        File.WriteAllBytes(path, data);

        return path;
    }

    /// <summary>
    /// Lists every file in the folder.
    /// </summary>
    /// <returns>The paths within the folder, sorted and separated by <c>/</c>.</returns>
    internal IReadOnlyList<string> ListFiles()
        => Directory
            .EnumerateFiles(FullPath, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            .Select(x => Path.GetRelativePath(FullPath, x).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();
}
