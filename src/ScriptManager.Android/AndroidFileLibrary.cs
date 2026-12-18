namespace ScriptManager.Android;

public sealed record AndroidLibraryFile(
    string FileName,
    string FullPath,
    long SizeBytes,
    DateTimeOffset ModifiedAt);

/// <summary>
/// Lists and removes files in the app-private download library.
/// No file outside the managed directory can be deleted through this API.
/// </summary>
public sealed class AndroidFileLibrary
{
    private readonly string _root;

    public AndroidFileLibrary(string rootDirectory)
    {
        _root = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(_root);
    }

    public Task<IReadOnlyList<AndroidLibraryFile>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var items = Directory.EnumerateFiles(_root, "*", SearchOption.TopDirectoryOnly)
            .Where(path => !path.EndsWith(".download", StringComparison.OrdinalIgnoreCase) &&
                           !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            .Select(path =>
            {
                var info = new FileInfo(path);
                return new AndroidLibraryFile(info.Name, info.FullName, info.Length, info.LastWriteTimeUtc);
            })
            .OrderByDescending(item => item.ModifiedAt)
            .ToArray();
        return Task.FromResult<IReadOnlyList<AndroidLibraryFile>>(items);
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(fileName) ||
            !string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal))
            throw new ArgumentException("文件名无效。", nameof(fileName));

        var path = Path.GetFullPath(Path.Combine(_root, fileName));
        var prefix = _root.EndsWith(Path.DirectorySeparatorChar)
            ? _root
            : _root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("拒绝访问下载目录之外的文件。");

        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }
}
