namespace TeaHealth.Api.Models;

public sealed class DatabaseOptions
{
    public SqlServerOptions SqlServer { get; set; } = new();
}

public sealed class SqlServerOptions
{
    public string ConnectionString { get; set; } = "";
}

public sealed class LocalStorageOptions
{
    public string Root { get; set; } = "storage";
}

public sealed class StorageOptions
{
    public LocalStorageOptions Local { get; set; } = new();
    public QiniuStorageOptions Qiniu { get; set; } = new();
}

public sealed class MemberHomeOptions
{
    public int HideUnpaidPlanAfterHours { get; set; } = 24;
}

public sealed class SessionPresenceOptions
{
    public int QueuedHeartbeatTimeoutSeconds { get; set; } = 20;
    public int CleanupIntervalSeconds { get; set; } = 5;
}

public sealed class PublicEndpointsOptions
{
    public PublicEndpointItemOptions MemberApp { get; set; } = new();
    public PublicEndpointItemOptions Api { get; set; } = new();
}

public sealed class PublicEndpointItemOptions
{
    public string Label { get; set; } = "";
    public string BaseUrl { get; set; } = "";
}

public sealed class AppSecurityOptions
{
    public CorsSecurityOptions Cors { get; set; } = new();
    public AuthSecurityOptions Auth { get; set; } = new();
}

public sealed class CorsSecurityOptions
{
    public string[] AllowedOrigins { get; set; } = [];
}

public sealed class AuthSecurityOptions
{
    public string CookieName { get; set; } = "tea_auth";
    public string CookieDomain { get; set; } = "";
    public string CookieSameSite { get; set; } = "Lax";
    public string CookieSecurePolicy { get; set; } = "SameAsRequest";
    public int SessionHours { get; set; } = 12;
    public string SigningKey { get; set; } = "";
}

public sealed class WechatOptions
{
    public WechatOfficialAccountOptions OfficialAccount { get; set; } = new();
    public WechatPayOptions Pay { get; set; } = new();
}

public sealed class WechatOfficialAccountOptions
{
    public string AppId { get; set; } = "";
    public string AppSecret { get; set; } = "";
    public string OAuthScope { get; set; } = "snsapi_userinfo";
    public string OAuthCallbackPath { get; set; } = "/api/wechat/oauth/callback";
}

public sealed class WechatPayOptions
{
    public bool Enabled { get; set; }
    public string MchId { get; set; } = "";
    public string ApiV2Key { get; set; } = "";
    public string ApiV3Key { get; set; } = "";
    public string MerchantSerialNumber { get; set; } = "";
    public string PrivateKeyPath { get; set; } = "storage/wechat/apiclient_key.pem";
    public string NotifyPath { get; set; } = "/api/wechat-pay/notify";
    public string PublicKeyId { get; set; } = "";
    public string NotifyPublicKeyPath { get; set; } = "";
    public bool RequireNotifySignatureValidation { get; set; } = true;
    public WechatPaySceneOptions Jsapi { get; set; } = new();
    public WechatPaySceneOptions AppPay { get; set; } = new();
}

public sealed class WechatPaySceneOptions
{
    public bool Enabled { get; set; } = true;
    public string AppId { get; set; } = "";
}
