using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed record AuthenticatedUser(string Id, string Role, string Name);

public sealed class AuthSessionService(IOptions<AppSecurityOptions> options, IWebHostEnvironment environment)
{
    public const string HttpContextItemKey = "TeaHealth.AuthUser";

    private const string DefaultDevelopmentSigningKey = "tea-health-local-development-signing-key-change-before-production-2026";
    private readonly AuthSecurityOptions _options = options.Value.Auth;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public AuthenticatedUser SignIn(HttpContext context, object user)
    {
        var authUser = ToAuthenticatedUser(user);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(Math.Max(1, _options.SessionHours));
        var token = CreateToken(authUser, expiresAt);

        context.Response.Cookies.Append(GetCookieName(), token, BuildCookieOptions(expiresAt, context.Request.IsHttps));
        context.Items[HttpContextItemKey] = authUser;
        return authUser;
    }

    public void SignOut(HttpContext context)
    {
        context.Response.Cookies.Delete(GetCookieName(), BuildCookieOptions(DateTimeOffset.UtcNow.AddDays(-1), context.Request.IsHttps));
        context.Items.Remove(HttpContextItemKey);
    }

    public bool TryAuthenticate(HttpContext context, out AuthenticatedUser user)
    {
        user = default!;
        if (!context.Request.Cookies.TryGetValue(GetCookieName(), out var token) || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        if (!TryValidateToken(token, out user))
        {
            return false;
        }

        context.Items[HttpContextItemKey] = user;
        return true;
    }

    public static object ToClientUser(object user)
    {
        return user switch
        {
            Member member => new
            {
                member.Id,
                member.Name,
                member.Phone,
                member.Gender,
                member.Birthday,
                member.LevelKey,
                member.PromotionRole,
                member.PromotionStatus,
                member.ProvinceCode,
                member.ProvinceName,
                member.CityCode,
                member.CityName,
                member.DistrictCode,
                member.DistrictName,
                member.AddressDetail,
                member.InviteCode,
                member.ReferrerMemberId,
                member.CityAgentMemberId,
                member.WechatNickname,
                member.WechatAvatarUrl,
                member.WechatBoundAt,
                member.CreatedAt,
                member.Role
            },
            Consultant consultant => new
            {
                consultant.Id,
                consultant.Name,
                consultant.Account,
                consultant.Role,
                consultant.Status
            },
            AdminUser admin => new
            {
                admin.Id,
                admin.Name,
                admin.Account,
                admin.Role
            },
            _ => user
        };
    }

    private string CreateToken(AuthenticatedUser user, DateTimeOffset expiresAt)
    {
        var payload = JsonSerializer.Serialize(new AuthSessionPayload(
            user.Id,
            user.Role,
            user.Name,
            expiresAt.ToUnixTimeSeconds()), _jsonOptions);
        var encodedPayload = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
        var signature = Sign(encodedPayload);
        return $"{encodedPayload}.{signature}";
    }

    private bool TryValidateToken(string token, out AuthenticatedUser user)
    {
        user = default!;
        var parts = token.Split('.', 2);
        if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return false;
        }

        var expectedSignature = Sign(parts[0]);
        if (!FixedTimeEquals(parts[1], expectedSignature))
        {
            return false;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<AuthSessionPayload>(
                Encoding.UTF8.GetString(Base64UrlDecode(parts[0])), _jsonOptions);
            if (payload is null || payload.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                return false;
            }

            user = new AuthenticatedUser(payload.Id, payload.Role, payload.Name);
            return !string.IsNullOrWhiteSpace(user.Id) && !string.IsNullOrWhiteSpace(user.Role);
        }
        catch
        {
            return false;
        }
    }

    private CookieOptions BuildCookieOptions(DateTimeOffset expiresAt, bool requestIsHttps)
    {
        var sameSite = ParseSameSite(_options.CookieSameSite);
        var secure = ParseSecurePolicy(_options.CookieSecurePolicy, requestIsHttps);
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            SameSite = sameSite,
            Secure = secure,
            Expires = expiresAt,
            MaxAge = expiresAt > DateTimeOffset.UtcNow ? expiresAt - DateTimeOffset.UtcNow : TimeSpan.Zero,
            Path = "/"
        };

        if (!string.IsNullOrWhiteSpace(_options.CookieDomain))
        {
            cookieOptions.Domain = _options.CookieDomain.Trim();
        }

        return cookieOptions;
    }

    private string Sign(string encodedPayload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(GetSigningKey()));
        return Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(encodedPayload)));
    }

    private string GetSigningKey()
    {
        if (!string.IsNullOrWhiteSpace(_options.SigningKey))
        {
            return _options.SigningKey;
        }

        if (environment.IsDevelopment())
        {
            return DefaultDevelopmentSigningKey;
        }

        throw new InvalidOperationException("Security:Auth:SigningKey 未配置，生产环境必须配置高强度会话签名密钥。");
    }

    private string GetCookieName()
    {
        return string.IsNullOrWhiteSpace(_options.CookieName) ? "tea_auth" : _options.CookieName.Trim();
    }

    private static AuthenticatedUser ToAuthenticatedUser(object user)
    {
        return user switch
        {
            Member member => new AuthenticatedUser(member.Id, member.Role, member.Name),
            Consultant consultant => new AuthenticatedUser(consultant.Id, consultant.Role, consultant.Name),
            AdminUser admin => new AuthenticatedUser(admin.Id, admin.Role, admin.Name),
            _ => throw new InvalidOperationException("不支持的登录身份。")
        };
    }

    private static SameSiteMode ParseSameSite(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "none" => SameSiteMode.None,
            "strict" => SameSiteMode.Strict,
            _ => SameSiteMode.Lax
        };
    }

    private static bool ParseSecurePolicy(string? value, bool requestIsHttps)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "always" or "true" => true,
            "never" or "false" => false,
            _ => requestIsHttps
        };
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length &&
               CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }

    private sealed record AuthSessionPayload(string Id, string Role, string Name, long ExpiresAt);
}
