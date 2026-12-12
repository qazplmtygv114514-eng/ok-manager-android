using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScriptManager.Android;

public sealed record AndroidReleaseAsset(
    string Version,
    string ReleaseName,
    string AssetName,
    Uri DownloadUri,
    long SizeBytes,
    string? Sha256,
    Uri ReleasePage);

/// <summary>
/// Resolves public GitHub release assets from the existing script catalog schema.
/// This service only discovers files; it does not execute or install them.
/// </summary>
public sealed class AndroidGitHubReleaseService : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public AndroidGitHubReleaseService(HttpClient? httpClient = null)
    {
        _ownsClient = httpClient is null;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OK-Manager-Android", "0.1"));
        if (!_http.DefaultRequestHeaders.Accept.Any(x => x.MediaType == "application/vnd.github+json"))
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public async Task<IReadOnlyList<AndroidReleaseAsset>> FindAssetsAsync(
        JsonElement manifest,
        int sourceIndex = 0,
        CancellationToken cancellationToken = default)
    {
        if (manifest.ValueKind != JsonValueKind.Object ||
            !manifest.TryGetProperty("sources", out var sources) ||
            sources.ValueKind != JsonValueKind.Array ||
            sourceIndex < 0 || sourceIndex >= sources.GetArrayLength())
            throw new InvalidOperationException("该项目没有可用的下载源配置。");

        var source = sources[sourceIndex];
        var type = ReadString(source, "type");
        if (!type.Equals("GitHubRelease", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("当前下载解析器暂时只支持 GitHub Releases。");

        var repo = ReadString(source, "repo").Trim();
        if (!Regex.IsMatch(repo, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
            throw new InvalidDataException("GitHub 仓库地址格式无效。");

        var includePrereleases = ReadBoolean(source, "includePrereleases");
        var releaseUrl = includePrereleases
            ? $"https://api.github.com/repos/{repo}/releases?per_page=20"
            : $"https://api.github.com/repos/{repo}/releases/latest";

        using var response = await _http.GetAsync(releaseUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("GitHub 仓库不存在或没有公开 Release。");
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) &&
            remaining.FirstOrDefault() == "0")
            throw new HttpRequestException("GitHub API 匿名请求额度已用尽，请稍后重试。");
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var releases = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray().ToArray()
            : new[] { document.RootElement };

        var pattern = ReadString(source, "assetPattern");
        var patterns = pattern.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var results = new List<AndroidReleaseAsset>();

        foreach (var release in releases)
        {
            if (ReadBoolean(release, "draft") || (!includePrereleases && ReadBoolean(release, "prerelease")))
                continue;
            if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var asset in assets.EnumerateArray())
            {
                var name = ReadString(asset, "name");
                if (name.Length == 0 || (patterns.Length > 0 && !patterns.Any(p => GlobMatches(name, p))))
                    continue;

                var download = ReadString(asset, "browser_download_url");
                if (!Uri.TryCreate(download, UriKind.Absolute, out var downloadUri) ||
                    downloadUri.Scheme != Uri.UriSchemeHttps)
                    continue;

                var tag = ReadString(release, "tag_name");
                var releasePage = ReadString(release, "html_url");
                var digest = ReadString(asset, "digest");
                var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? digest[7..]
                    : null;

                results.Add(new AndroidReleaseAsset(
                    tag,
                    string.IsNullOrWhiteSpace(ReadString(release, "name")) ? tag : ReadString(release, "name"),
                    name,
                    downloadUri,
                    ReadInt64(asset, "size"),
                    sha,
                    Uri.TryCreate(releasePage, UriKind.Absolute, out var page) ? page : new Uri($"https://github.com/{repo}/releases")));
            }

            if (results.Count > 0)
                break;
        }

        if (results.Count == 0)
            throw new InvalidOperationException("最新 Release 中没有符合项目 assetPattern 的文件。");

        return results;
    }

    private static bool GlobMatches(string value, string pattern)
    {
        var expression = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(value, expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool ReadBoolean(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.True;

    private static long ReadInt64(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.TryGetInt64(out var result) ? result : 0;

    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }
}
