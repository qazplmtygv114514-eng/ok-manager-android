using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace ScriptManager.Android;

/// <summary>
/// Persistent Android-side state. The catalog remains embedded and read-only;
/// this store contains only user-owned installation and preference metadata.
/// </summary>
public sealed class AndroidProjectStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _statePath;

    public AndroidProjectStore(string? rootDirectory = null)
    {
        var root = rootDirectory ?? Path.Combine(
            global::Android.App.Application.Context.FilesDir?.AbsolutePath
                ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OKManager");
        Directory.CreateDirectory(root);
        _statePath = Path.Combine(root, "android-projects.json");
    }

    public async Task<IReadOnlyList<AndroidInstalledProject>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_statePath))
                return Array.Empty<AndroidInstalledProject>();

            await using var stream = File.OpenRead(_statePath);
            var entries = await JsonSerializer.DeserializeAsync<List<AndroidInstalledProject>>(
                stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return entries ?? new List<AndroidInstalledProject>();
        }
        catch (JsonException)
        {
            // Preserve a corrupt state file for diagnostics instead of overwriting it.
            return Array.Empty<AndroidInstalledProject>();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        AndroidInstalledProject project,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(project.ProjectId))
            throw new ArgumentException("Project ID is required.", nameof(project));

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = new List<AndroidInstalledProject>();
            if (File.Exists(_statePath))
            {
                await using var input = File.OpenRead(_statePath);
                entries = await JsonSerializer.DeserializeAsync<List<AndroidInstalledProject>>(
                    input, JsonOptions, cancellationToken).ConfigureAwait(false) ?? new();
            }

            entries.RemoveAll(x => string.Equals(x.ProjectId, project.ProjectId, StringComparison.OrdinalIgnoreCase));
            entries.Add(project);

            var temporaryPath = _statePath + ".tmp";
            await using (var output = new FileStream(
                temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None,
                16 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(output, entries, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, _statePath, true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(string projectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_statePath))
                return;

            await using var input = File.OpenRead(_statePath);
            var entries = await JsonSerializer.DeserializeAsync<List<AndroidInstalledProject>>(
                input, JsonOptions, cancellationToken).ConfigureAwait(false) ?? new();
            entries.RemoveAll(x => string.Equals(x.ProjectId, projectId, StringComparison.OrdinalIgnoreCase));

            var temporaryPath = _statePath + ".tmp";
            await using (var output = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(output, entries, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, _statePath, true);
        }
        finally
        {
            _gate.Release();
        }
    }
}

public sealed record AndroidInstalledProject(
    string ProjectId,
    string DisplayName,
    string Version,
    string PackagePath,
    string Sha256,
    DateTimeOffset InstalledAt);

public enum AndroidDownloadState
{
    Queued,
    Downloading,
    Verifying,
    Completed,
    Failed,
    Cancelled
}

public sealed record AndroidDownloadRequest(
    string ProjectId,
    string DisplayName,
    Uri DownloadUri,
    string DestinationFileName,
    string? ExpectedSha256 = null);

public sealed record AndroidDownloadProgress(
    string ProjectId,
    AndroidDownloadState State,
    long BytesReceived,
    long? TotalBytes,
    string? Error = null);

/// <summary>
/// A single-consumer download queue. Files are written to a temporary path,
/// optionally SHA-256 verified, and atomically moved into the package folder.
/// This service never silently installs APKs or executes downloaded content.
/// </summary>
public sealed class AndroidDownloadQueue : IAsyncDisposable
{
    private readonly Channel<WorkItem> _queue = Channel.CreateUnbounded<WorkItem>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly HttpClient _httpClient;
    private readonly string _downloadDirectory;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _active = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task _worker;
    private readonly bool _ownsHttpClient;
    private volatile bool _disposed;

    public event Action<AndroidDownloadProgress>? ProgressChanged;

    public AndroidDownloadQueue(string downloadDirectory, HttpClient? httpClient = null)
    {
        _downloadDirectory = Path.GetFullPath(downloadDirectory);
        Directory.CreateDirectory(_downloadDirectory);
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _worker = Task.Run(ProcessQueueAsync);
    }

    public async Task EnqueueAsync(AndroidDownloadRequest request, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateRequest(request);

        var transferCancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        if (!_active.TryAdd(request.ProjectId, transferCancellation))
        {
            transferCancellation.Dispose();
            throw new InvalidOperationException("该项目已有排队或下载任务。");
        }

        try
        {
            await _queue.Writer.WriteAsync(
                new WorkItem(request, transferCancellation), cancellationToken).ConfigureAwait(false);
            Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Queued, 0, null));
        }
        catch
        {
            _active.TryRemove(request.ProjectId, out _);
            transferCancellation.Dispose();
            throw;
        }
    }

    /// <summary>Cancels either a queued transfer or the currently active transfer for this project.</summary>
    public bool Cancel(string projectId)
    {
        if (!_active.TryGetValue(projectId, out var cancellation))
            return false;

        cancellation.Cancel();
        return true;
    }

    private async Task ProcessQueueAsync()
    {
        try
        {
            await foreach (var item in _queue.Reader.ReadAllAsync(_shutdown.Token).ConfigureAwait(false))
            {
                var request = item.Request;
                var cancellation = item.Cancellation;
                try
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    await DownloadOneAsync(request, cancellation.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Cancelled, 0, null));
                }
                catch (Exception ex)
                {
                    Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Failed, 0, null, ex.Message));
                }
                finally
                {
                    _active.TryRemove(request.ProjectId, out _);
                    cancellation.Dispose();
                }
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // Application shutdown cancels the active transfer and leaves queued work unstarted.
        }
    }

    private async Task DownloadOneAsync(AndroidDownloadRequest request, CancellationToken cancellationToken)
    {
        var destination = Path.Combine(_downloadDirectory, request.DestinationFileName);
        var temporary = destination + ".download";

        try
        {
        using var response = await _httpClient.GetAsync(
            request.DownloadUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("下载重定向到非 HTTPS 地址，已拒绝该文件。");

        var total = response.Content.Headers.ContentLength;
        Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Downloading, 0, total));

        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var target = new FileStream(
            temporary, FileMode.Create, FileAccess.Write, FileShare.None,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buffer = new byte[64 * 1024];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;
                Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Downloading, received, total));
            }

            await target.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Verifying, total ?? 0, total));

        var hash = await ComputeSha256Async(temporary, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.ExpectedSha256) &&
            !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(hash), Convert.FromHexString(request.ExpectedSha256)))
        {
            File.Delete(temporary);
            throw new InvalidDataException("SHA-256 校验失败，下载文件已丢弃。");
        }

        File.Move(temporary, destination, true);
        var fileLength = new FileInfo(destination).Length;
        Publish(new AndroidDownloadProgress(request.ProjectId, AndroidDownloadState.Completed, fileLength, fileLength));
        }
        catch
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch
            {
                // Best-effort cleanup; the library hides temporary download files.
            }
            throw;
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private static void ValidateRequest(AndroidDownloadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ProjectId))
            throw new ArgumentException("Project ID is required.");
        if (request.DownloadUri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("仅允许 HTTPS 下载地址。");
        if (string.IsNullOrWhiteSpace(request.DestinationFileName) ||
            request.DestinationFileName != Path.GetFileName(request.DestinationFileName) ||
            request.DestinationFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("下载文件名无效。");
        if (!string.IsNullOrWhiteSpace(request.ExpectedSha256) &&
            (request.ExpectedSha256.Length != 64 || !request.ExpectedSha256.All(Uri.IsHexDigit)))
            throw new ArgumentException("SHA-256 格式无效。");
    }

    private void Publish(AndroidDownloadProgress progress) =>
        ProgressChanged?.Invoke(progress);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        _queue.Writer.TryComplete();
        _shutdown.Cancel();
        foreach (var cancellation in _active.Values)
            cancellation.Cancel();
        await _worker.ConfigureAwait(false);
        foreach (var cancellation in _active.Values)
            cancellation.Dispose();
        _active.Clear();
        if (_ownsHttpClient)
            _httpClient.Dispose();
        _shutdown.Dispose();
    }

    private sealed record WorkItem(AndroidDownloadRequest Request, CancellationTokenSource Cancellation);
}
