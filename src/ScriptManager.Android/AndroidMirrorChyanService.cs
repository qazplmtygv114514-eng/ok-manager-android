using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScriptManager.Android;

/// <summary>
/// Resolves MirrorChyan download URLs using the same source fields as the
/// original OK-Manager manifests. CDKs are supplied by the UI at call time.
/// </summary>
public sealed class AndroidMirrorChyanService : IDisposable
{
    private const string ApiBaseUrl = "https://mirrorchyan.com/api/resources";
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public AndroidMirrorChyanService(HttpClient? httpClient = null)
    {
        _ownsClient = httpClient is null;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task<AndroidReleaseAsset> FindAssetAsync(
        JsonElement source,
        string cdk,
        string? projectHomepage = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cdk))
            throw new InvalidOperationException("请先输入 Mirror酱 CDK。");

        var resourceId = ReadString(source, "resourceId");
        if (string.IsNullOrWhiteSpace(resourceId))
            throw new InvalidDataException("Mirror酱 下载源缺少 resourceId。");

        var query = new List<string>
        {
            "cdk=" + Uri.EscapeDataString(cdk.Trim()),
            "user_agent=" + Uri.EscapeDataString("OK-Manager-Android")
        };
        AddQuery(query, "channel", ReadString(source, "channel"));
        AddQuery(query, "os", ReadString(source, "os"));
        AddQuery(query, "arch", ReadString(source, "arch"));

        var endpoint = $"{ApiBaseUrl}/{Uri.EscapeDataString(resourceId)}/latest?{string.Join("&", query)}";
        using var response = await _http.GetAsync(endpoint, cancellationToken).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        MirrorResponse? result;
        try
        {
            result = JsonSerializer.Deserialize<MirrorResponse>(json);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException($"Mirror酱 返回无法识别的数据（HTTP {(int)response.StatusCode}）。", ex);
        }

        if (result is null)
            throw new HttpRequestException($"Mirror酱 返回空数据（HTTP {(int)response.StatusCode}）。");
        if (result.Code != 0)
            throw new InvalidOperationException(DescribeError(result.Code, result.Message));

        var data = result.Data ?? throw new InvalidDataException("Mirror酱 响应缺少 data。");
        if (!Uri.TryCreate(data.Url, UriKind.Absolute, out var downloadUri) ||
            downloadUri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("Mirror酱 没有返回有效的 HTTPS 下载地址。");

        var extension = ReadString(source, "packageExtension");
        if (!extension.StartsWith('.'))
            extension = "." + extension;
        var fileName = $"{SafeFilePart(resourceId)}-{SafeFilePart(data.VersionName)}{extension}";

        return new AndroidReleaseAsset(
            data.VersionName,
            data.VersionName,
            fileName,
            downloadUri,
            data.FileSize,
            string.IsNullOrWhiteSpace(data.Sha256) ? null : data.Sha256,
            Uri.TryCreate(projectHomepage, UriKind.Absolute, out var page)
                ? page
                : new Uri("https://mirrorchyan.com"));
    }

    private static void AddQuery(List<string> query, string name, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            query.Add(name + "=" + Uri.EscapeDataString(value.Trim()));
    }

    private static string DescribeError(int code, string? message) => code switch
    {
        1001 => $"Mirror酱 请求参数错误：{message}",
        7001 => "Mirror酱 CDK 已过期。",
        7002 => "Mirror酱 CDK 无效。",
        7003 => "Mirror酱 今日下载次数已达上限。",
        7004 => "Mirror酱 CDK 类型与该资源不匹配。",
        7005 => "Mirror酱 CDK 已被封禁。",
        8001 => "Mirror酱 未找到该资源，请检查系统、架构和资源 ID。",
        8002 => "Mirror酱 系统参数无效。",
        8003 => "Mirror酱 架构参数无效。",
        8004 => "Mirror酱 更新通道参数无效。",
        _ => $"Mirror酱 返回错误 {code}：{message}"
    };

    private static string SafeFilePart(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private static string ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }

    private sealed class MirrorResponse
    {
        [JsonPropertyName("code")] public int Code { get; set; }
        [JsonPropertyName("msg")] public string? Message { get; set; }
        [JsonPropertyName("data")] public MirrorData? Data { get; set; }
    }

    private sealed class MirrorData
    {
        [JsonPropertyName("version_name")] public string VersionName { get; set; } = string.Empty;
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
        [JsonPropertyName("filesize")] public long FileSize { get; set; }
    }
}
