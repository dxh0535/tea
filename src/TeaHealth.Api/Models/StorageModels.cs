namespace TeaHealth.Api.Models;

public sealed class QiniuStorageOptions
{
    public bool Enabled { get; set; }
    public string Domain { get; set; } = "";
    public string UploadHost { get; set; } = "https://upload.qiniup.com";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string Bucket { get; set; } = "";
    public string Folder { get; set; } = "";
}

public sealed record QiniuUploadTokenRequest(string? SessionId, string? Type, string? Extension);
