using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class QiniuStorageService(IOptions<QiniuStorageOptions> options, IHttpClientFactory httpClientFactory)
{
    private readonly QiniuStorageOptions _options = options.Value;
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;

    public bool Enabled => _options.Enabled;

    public object GetClientConfig() => new
    {
        Enabled = _options.Enabled,
        Domain = NormalizeDomain(_options.Domain),
        UploadHost = _options.UploadHost,
        Bucket = _options.Bucket,
        Folder = _options.Folder
    };

    public object CreateUploadToken(string? sessionId, string? type, string? extension)
    {
        EnsureEnabled();
        var objectKey = BuildObjectKey(sessionId ?? "common", type ?? "image", extension ?? "png");
        return new
        {
            UploadHost = _options.UploadHost,
            Domain = NormalizeDomain(_options.Domain),
            Bucket = _options.Bucket,
            Folder = _options.Folder,
            Key = objectKey,
            Token = CreateUploadTokenForKey(objectKey),
            PublicUrl = BuildPublicUrl(objectKey)
        };
    }

    public async Task<string> UploadAsync(byte[] bytes, string objectKey, string contentType)
    {
        EnsureEnabled();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(objectKey), "key");
        form.Add(new StringContent(CreateUploadTokenForKey(objectKey)), "token");

        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", Path.GetFileName(objectKey));

        var client = _httpClientFactory.CreateClient("qiniu");
        using var response = await client.PostAsync(_options.UploadHost, form);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            if (body.Contains("BadToken", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("bad token", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("七牛云上传失败：上传凭证无效，请检查 AccessKey、SecretKey、Bucket 是否属于同一个七牛账号和空间。");
            }

            throw new InvalidOperationException($"七牛云上传失败：{body}");
        }

        return BuildPublicUrl(objectKey);
    }

    public string BuildObjectKey(string sessionId, string type, string extension)
    {
        var prefix = string.IsNullOrWhiteSpace(_options.Folder) ? "" : $"{_options.Folder.Trim('/')}/";
        var safeType = string.IsNullOrWhiteSpace(type) ? "image" : type.Trim().ToLowerInvariant();
        var safeExt = string.IsNullOrWhiteSpace(extension) ? "png" : extension.Trim('.').ToLowerInvariant();
        return $"{prefix}{sessionId}/{safeType}/{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.{safeExt}";
    }

    private void EnsureEnabled()
    {
        if (!_options.Enabled)
        {
            throw new InvalidOperationException("七牛云存储未启用。");
        }

        if (string.IsNullOrWhiteSpace(_options.AccessKey) ||
            string.IsNullOrWhiteSpace(_options.SecretKey) ||
            string.IsNullOrWhiteSpace(_options.Bucket))
        {
            throw new InvalidOperationException("七牛云配置不完整，请检查 AccessKey、SecretKey、Bucket。");
        }
    }

    private string CreateUploadTokenForKey(string objectKey)
    {
        var deadline = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
        var putPolicy = JsonSerializer.Serialize(new
        {
            scope = $"{_options.Bucket}:{objectKey}",
            deadline
        });

        var encodedPolicy = UrlSafeBase64(Encoding.UTF8.GetBytes(putPolicy));
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(_options.SecretKey));
        var digest = hmac.ComputeHash(Encoding.UTF8.GetBytes(encodedPolicy));
        var encodedSign = UrlSafeBase64(digest);
        return $"{_options.AccessKey}:{encodedSign}:{encodedPolicy}";
    }

    private string BuildPublicUrl(string objectKey)
    {
        return $"{NormalizeDomain(_options.Domain).TrimEnd('/')}/{objectKey}";
    }

    private static string NormalizeDomain(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return "";
        }

        return domain.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? domain
            : $"https://{domain}";
    }

    private static string UrlSafeBase64(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
