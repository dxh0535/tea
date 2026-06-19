using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class WechatIntegrationService(
    IHttpClientFactory httpClientFactory,
    IOptions<WechatOptions> wechatOptions,
    IOptions<PublicEndpointsOptions> publicEndpointsOptions,
    IWebHostEnvironment environment,
    StateStore store,
    WellnessClassroomService classroomService,
    RealtimeNotifier realtimeNotifier,
    ILogger<WechatIntegrationService> logger,
    AppFileLogger fileLogger)
{
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string BuildOAuthAuthorizeUrl(string memberId, string? returnUrl)
    {
        var options = wechatOptions.Value;
        if (string.IsNullOrWhiteSpace(options.OfficialAccount.AppId))
        {
            throw new InvalidOperationException("微信公众账号 AppId 未配置。");
        }

        var callbackUrl = BuildApiUrl(options.OfficialAccount.OAuthCallbackPath);
        var state = EncodeState(new WechatOAuthState
        {
            MemberId = memberId,
            ReturnUrl = NormalizeReturnUrl(returnUrl),
            CreatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });

        var query = new Dictionary<string, string?>
        {
            ["appid"] = options.OfficialAccount.AppId,
            ["redirect_uri"] = callbackUrl,
            ["response_type"] = "code",
            ["scope"] = string.IsNullOrWhiteSpace(options.OfficialAccount.OAuthScope) ? "snsapi_userinfo" : options.OfficialAccount.OAuthScope,
            ["state"] = state
        };

        return "https://open.weixin.qq.com/connect/oauth2/authorize?" + BuildQueryString(query) + "#wechat_redirect";
    }

    public async Task<string> CompleteOAuthCallbackAsync(string? code, string? state)
    {
        var parsedState = DecodeState(state);
        var returnUrl = NormalizeReturnUrl(parsedState.ReturnUrl);
        if (string.IsNullOrWhiteSpace(code))
        {
            return AddResultToReturnUrl(returnUrl, false, "missing_code");
        }

        try
        {
            var profile = await FetchWechatUserProfileAsync(code);
            await store.BindWechatProfileAsync(parsedState.MemberId, profile);
            await realtimeNotifier.NotifyMemberDashboardChangedAsync(parsedState.MemberId, string.Empty);
            return AddResultToReturnUrl(returnUrl, true, "");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "微信网页授权绑定失败。");
            return AddResultToReturnUrl(returnUrl, false, "wechat_bind_failed");
        }
    }

    public async Task<object> CreateJsapiPaymentAsync(string paymentId, WechatJsapiPaymentRequestDto request)
    {
        await fileLogger.InfoAsync("payment", "开始创建微信 JSAPI 支付", new Dictionary<string, object?>
        {
            ["paymentId"] = paymentId,
            ["memberId"] = request.MemberId,
            ["useWalletBalance"] = request.UseWalletBalance
        });

        var state = await store.LoadAsync();
        var useWalletBalance = state.PaymentSettings.WalletPaymentEnabled && request.UseWalletBalance;
        var preparedPayment = await store.PrepareWechatPaymentAsync(paymentId, request.MemberId, useWalletBalance);
        if (preparedPayment.ExternalPayAmount <= 0)
        {
            var paid = await store.PayDirectAsync(preparedPayment.Id, preparedPayment.MemberId, preparedPayment.WalletPaymentSelected);
            await NotifyPaymentChangedAsync(paid.Payment);
            await fileLogger.InfoAsync("payment", "钱包余额完成支付，无需微信下单", new Dictionary<string, object?>
            {
                ["paymentId"] = paid.Payment.Id,
                ["sessionId"] = paid.Payment.SessionId,
                ["memberId"] = paid.Payment.MemberId,
                ["walletUsedAmount"] = paid.Payment.WalletUsedAmount,
                ["externalPayAmount"] = paid.Payment.ExternalPayAmount
            });
            return new
            {
                NeedWechatPay = false,
                CompletedByWallet = true,
                Payment = paid.Payment,
                Fulfillment = paid.Fulfillment,
                WalletUsedAmount = paid.Payment.WalletUsedAmount,
                ExternalPayAmount = paid.Payment.ExternalPayAmount
            };
        }

        var member = state.Members.FirstOrDefault(item => item.Id == preparedPayment.MemberId)
            ?? throw new InvalidOperationException("会员不存在。");
        if (string.IsNullOrWhiteSpace(member.WechatOpenId))
        {
            throw new InvalidOperationException("请先完成微信授权绑定。");
        }

        var prepay = await CreateWechatPrepayAsync(preparedPayment, member.WechatOpenId);
        var payment = await store.AttachWechatPrepayAsync(preparedPayment.Id, prepay.PrepayId);
        await fileLogger.InfoAsync("payment", "微信 JSAPI 预支付单创建成功", new Dictionary<string, object?>
        {
            ["paymentId"] = payment.Id,
            ["sessionId"] = payment.SessionId,
            ["memberId"] = payment.MemberId,
            ["outTradeNo"] = payment.WechatOutTradeNo,
            ["prepayId"] = payment.WechatPrepayId,
            ["walletUsedAmount"] = payment.WalletUsedAmount,
            ["externalPayAmount"] = payment.ExternalPayAmount
        });

        return new
        {
            NeedWechatPay = true,
            CompletedByWallet = false,
            Payment = payment,
            WalletUsedAmount = payment.WalletUsedAmount,
            ExternalPayAmount = payment.ExternalPayAmount,
            JsapiPayParams = prepay.PayParameters
        };
    }

    public async Task<object> CreateClassroomJsapiPaymentAsync(string orderId, WechatJsapiPaymentRequestDto request)
    {
        await fileLogger.InfoAsync("payment", "开始创建养生课堂微信 JSAPI 支付", new Dictionary<string, object?>
        {
            ["orderId"] = orderId,
            ["memberId"] = request.MemberId
        });

        var order = await classroomService.PrepareWechatPurchaseAsync(orderId, request.MemberId);
        if (string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) || order.PayAmount <= 0)
        {
            await realtimeNotifier.NotifyMemberDashboardChangedAsync(order.MemberId, string.Empty);
            return new
            {
                NeedWechatPay = false,
                CompletedByWallet = false,
                Order = order,
                Payment = order,
                ExternalPayAmount = order.PayAmount
            };
        }

        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => item.Id == order.MemberId)
            ?? throw new InvalidOperationException("会员不存在。");
        if (string.IsNullOrWhiteSpace(member.WechatOpenId))
        {
            throw new InvalidOperationException("请先完成微信授权绑定。");
        }

        var prepay = await CreateWechatPrepayAsync(
            order.WechatOutTradeNo,
            order.PayAmount,
            $"养生课堂订单 {order.Id}",
            member.WechatOpenId);
        order = await classroomService.AttachWechatPrepayAsync(order.Id, prepay.PrepayId);

        await fileLogger.InfoAsync("payment", "养生课堂微信 JSAPI 预支付单创建成功", new Dictionary<string, object?>
        {
            ["orderId"] = order.Id,
            ["orderType"] = order.OrderType,
            ["memberId"] = order.MemberId,
            ["outTradeNo"] = order.WechatOutTradeNo,
            ["prepayId"] = order.WechatPrepayId,
            ["payAmount"] = order.PayAmount
        });

        return new
        {
            NeedWechatPay = true,
            CompletedByWallet = false,
            Order = order,
            Payment = order,
            ExternalPayAmount = order.PayAmount,
            JsapiPayParams = prepay.PayParameters
        };
    }

    public async Task<object> HandlePayNotifyAsync(HttpRequest request)
    {
        var body = await new StreamReader(request.Body, Encoding.UTF8).ReadToEndAsync();
        await fileLogger.InfoAsync("payment", "收到微信支付回调", new Dictionary<string, object?>
        {
            ["requestId"] = request.HttpContext.TraceIdentifier,
            ["bodyLength"] = body.Length,
            ["wechatpaySerial"] = request.Headers["Wechatpay-Serial"].FirstOrDefault(),
            ["wechatpayTimestamp"] = request.Headers["Wechatpay-Timestamp"].FirstOrDefault()
        });

        var notify = await ParseWechatPayNotifyAsync(request.Headers, body);
        if (!string.Equals(notify.TradeState, "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            await fileLogger.WarningAsync("payment", "忽略非成功微信支付回调", new Dictionary<string, object?>
            {
                ["outTradeNo"] = notify.OutTradeNo,
                ["transactionId"] = notify.TransactionId,
                ["tradeState"] = notify.TradeState
            });
            return new { code = "SUCCESS", message = "忽略非成功支付通知" };
        }

        var payment = await store.FindPaymentByWechatOutTradeNoAsync(notify.OutTradeNo);
        if (payment is null)
        {
            var classroomOrder = await classroomService.FindPurchaseByWechatOutTradeNoAsync(notify.OutTradeNo)
                ?? throw new InvalidOperationException("微信支付通知对应的支付单不存在。");
            if (string.Equals(classroomOrder.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                await fileLogger.InfoAsync("payment", "微信支付回调重复通知，课堂订单已处理", new Dictionary<string, object?>
                {
                    ["orderId"] = classroomOrder.Id,
                    ["outTradeNo"] = notify.OutTradeNo,
                    ["transactionId"] = notify.TransactionId
                });
                return new { code = "SUCCESS", message = "已处理" };
            }

            var paidClassroomOrder = await classroomService.MarkWechatPurchaseSucceededAsync(classroomOrder.Id, notify.TransactionId);
            await realtimeNotifier.NotifyMemberDashboardChangedAsync(paidClassroomOrder.MemberId, string.Empty);
            await fileLogger.InfoAsync("payment", "养生课堂微信支付回调处理完成", new Dictionary<string, object?>
            {
                ["orderId"] = paidClassroomOrder.Id,
                ["orderType"] = paidClassroomOrder.OrderType,
                ["memberId"] = paidClassroomOrder.MemberId,
                ["outTradeNo"] = notify.OutTradeNo,
                ["transactionId"] = notify.TransactionId,
                ["payAmount"] = paidClassroomOrder.PayAmount
            });
            return new { code = "SUCCESS", message = "成功" };
        }
        if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
        {
            await fileLogger.InfoAsync("payment", "微信支付回调重复通知，支付单已处理", new Dictionary<string, object?>
            {
                ["paymentId"] = payment.Id,
                ["outTradeNo"] = notify.OutTradeNo,
                ["transactionId"] = notify.TransactionId
            });
            return new { code = "SUCCESS", message = "已处理" };
        }

        await store.MarkWechatPaymentSucceededAsync(payment.Id, notify.TransactionId);
        var paid = await store.PayDirectAsync(payment.Id, payment.MemberId, payment.WalletPaymentSelected);
        await NotifyPaymentChangedAsync(paid.Payment);
        await fileLogger.InfoAsync("payment", "微信支付回调处理完成", new Dictionary<string, object?>
        {
            ["paymentId"] = paid.Payment.Id,
            ["sessionId"] = paid.Payment.SessionId,
            ["memberId"] = paid.Payment.MemberId,
            ["outTradeNo"] = notify.OutTradeNo,
            ["transactionId"] = notify.TransactionId,
            ["amount"] = paid.Payment.Amount,
            ["walletUsedAmount"] = paid.Payment.WalletUsedAmount,
            ["externalPayAmount"] = paid.Payment.ExternalPayAmount
        });
        return new { code = "SUCCESS", message = "成功" };
    }

    private async Task<WechatUserProfile> FetchWechatUserProfileAsync(string code)
    {
        var options = wechatOptions.Value.OfficialAccount;
        if (string.IsNullOrWhiteSpace(options.AppId) || string.IsNullOrWhiteSpace(options.AppSecret))
        {
            throw new InvalidOperationException("微信公众账号 AppId/AppSecret 未配置。");
        }

        var client = httpClientFactory.CreateClient();
        var tokenUrl = "https://api.weixin.qq.com/sns/oauth2/access_token?" + BuildQueryString(new Dictionary<string, string?>
        {
            ["appid"] = options.AppId,
            ["secret"] = options.AppSecret,
            ["code"] = code,
            ["grant_type"] = "authorization_code"
        });

        using var tokenResponse = await client.GetAsync(tokenUrl);
        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
        tokenResponse.EnsureSuccessStatusCode();
        var token = JsonSerializer.Deserialize<WechatOAuthTokenResponse>(tokenJson, _jsonOptions)
            ?? throw new InvalidOperationException("微信授权返回为空。");
        if (!string.IsNullOrWhiteSpace(token.ErrorMessage))
        {
            throw new InvalidOperationException($"微信授权失败：{token.ErrorMessage}");
        }

        if (!string.Equals(options.OAuthScope, "snsapi_userinfo", StringComparison.OrdinalIgnoreCase))
        {
            return new WechatUserProfile
            {
                OpenId = token.OpenId,
                UnionId = token.UnionId
            };
        }

        var userUrl = "https://api.weixin.qq.com/sns/userinfo?" + BuildQueryString(new Dictionary<string, string?>
        {
            ["access_token"] = token.AccessToken,
            ["openid"] = token.OpenId,
            ["lang"] = "zh_CN"
        });
        using var userResponse = await client.GetAsync(userUrl);
        var userJson = await userResponse.Content.ReadAsStringAsync();
        userResponse.EnsureSuccessStatusCode();
        var user = JsonSerializer.Deserialize<WechatOAuthUserInfoResponse>(userJson, _jsonOptions)
            ?? throw new InvalidOperationException("微信用户资料返回为空。");
        if (!string.IsNullOrWhiteSpace(user.ErrorMessage))
        {
            throw new InvalidOperationException($"微信用户资料获取失败：{user.ErrorMessage}");
        }

        return new WechatUserProfile
        {
            OpenId = user.OpenId,
            UnionId = user.UnionId,
            Nickname = user.Nickname,
            AvatarUrl = user.HeadImageUrl
        };
    }

    private Task<WechatPrepayResult> CreateWechatPrepayAsync(PaymentOrder payment, string openId)
        => CreateWechatPrepayAsync(
            payment.WechatOutTradeNo,
            payment.ExternalPayAmount,
            $"食疗养生订单 {payment.Id}",
            openId);

    private async Task<WechatPrepayResult> CreateWechatPrepayAsync(string outTradeNo, decimal amount, string description, string openId)
    {
        var payOptions = wechatOptions.Value.Pay;
        var appId = string.IsNullOrWhiteSpace(payOptions.Jsapi.AppId)
            ? wechatOptions.Value.OfficialAccount.AppId
            : payOptions.Jsapi.AppId;
        if (!payOptions.Enabled)
        {
            throw new InvalidOperationException("微信支付未启用。");
        }

        if (string.IsNullOrWhiteSpace(appId) ||
            string.IsNullOrWhiteSpace(payOptions.MchId) ||
            string.IsNullOrWhiteSpace(payOptions.MerchantSerialNumber) ||
            string.IsNullOrWhiteSpace(payOptions.ApiV3Key))
        {
            throw new InvalidOperationException("微信支付 AppId、商户号、证书序列号或 API v3 密钥未配置。");
        }

        var privateKey = await LoadMerchantPrivateKeyAsync();
        var path = "/v3/pay/transactions/jsapi";
        var body = JsonSerializer.Serialize(new
        {
            appid = appId,
            mchid = payOptions.MchId,
            description,
            out_trade_no = outTradeNo,
            notify_url = BuildApiUrl(payOptions.NotifyPath),
            amount = new
            {
                total = ToWechatFen(amount),
                currency = "CNY"
            },
            payer = new
            {
                openid = openId
            }
        }, _jsonOptions);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://api.mch.weixin.qq.com" + path);
        httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
        httpRequest.Headers.TryAddWithoutValidation("Authorization", BuildWechatPayAuthorization("POST", path, body, privateKey));
        httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");

        var client = httpClientFactory.CreateClient();
        using var response = await client.SendAsync(httpRequest);
        var responseJson = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"微信 JSAPI 下单失败：{responseJson}");
        }

        var prepay = JsonSerializer.Deserialize<WechatPrepayResponse>(responseJson, _jsonOptions)
            ?? throw new InvalidOperationException("微信 JSAPI 下单返回为空。");
        if (string.IsNullOrWhiteSpace(prepay.PrepayId))
        {
            throw new InvalidOperationException("微信 JSAPI 下单未返回 prepay_id。");
        }

        return new WechatPrepayResult(prepay.PrepayId, BuildJsapiPayParameters(appId, prepay.PrepayId, privateKey));
    }

    private async Task<WechatPaymentNotifyResource> ParseWechatPayNotifyAsync(IHeaderDictionary headers, string body)
    {
        var payOptions = wechatOptions.Value.Pay;
        if (payOptions.RequireNotifySignatureValidation)
        {
            VerifyNotifySignature(headers, body);
        }

        var notify = JsonSerializer.Deserialize<WechatPayNotifyEnvelope>(body, _jsonOptions)
            ?? throw new InvalidOperationException("微信支付通知内容为空。");
        if (notify.Resource is null)
        {
            throw new InvalidOperationException("微信支付通知缺少 resource。");
        }

        var plainText = DecryptResource(notify.Resource, payOptions.ApiV3Key);
        return JsonSerializer.Deserialize<WechatPaymentNotifyResource>(plainText, _jsonOptions)
            ?? throw new InvalidOperationException("微信支付通知 resource 解密失败。");
    }

    private void VerifyNotifySignature(IHeaderDictionary headers, string body)
    {
        var publicKeyPath = ResolvePath(wechatOptions.Value.Pay.NotifyPublicKeyPath);
        if (string.IsNullOrWhiteSpace(publicKeyPath) || !File.Exists(publicKeyPath))
        {
            throw new InvalidOperationException("微信支付通知验签公钥未配置。");
        }

        var timestamp = headers["Wechatpay-Timestamp"].FirstOrDefault() ?? "";
        var nonce = headers["Wechatpay-Nonce"].FirstOrDefault() ?? "";
        var signature = headers["Wechatpay-Signature"].FirstOrDefault() ?? "";
        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(nonce) || string.IsNullOrWhiteSpace(signature))
        {
            throw new InvalidOperationException("微信支付通知缺少验签头。");
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(publicKeyPath));
        var message = Encoding.UTF8.GetBytes($"{timestamp}\n{nonce}\n{body}\n");
        var isValid = rsa.VerifyData(message, Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (!isValid)
        {
            throw new InvalidOperationException("微信支付通知验签失败。");
        }
    }

    private string BuildWechatPayAuthorization(string method, string pathAndQuery, string body, RSA privateKey)
    {
        var payOptions = wechatOptions.Value.Pay;
        var nonce = Guid.NewGuid().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var message = $"{method}\n{pathAndQuery}\n{timestamp}\n{nonce}\n{body}\n";
        var signature = Convert.ToBase64String(privateKey.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        return "WECHATPAY2-SHA256-RSA2048 " +
            $"mchid=\"{payOptions.MchId}\",nonce_str=\"{nonce}\",signature=\"{signature}\",timestamp=\"{timestamp}\",serial_no=\"{payOptions.MerchantSerialNumber}\"";
    }

    private WechatJsapiPayParameters BuildJsapiPayParameters(string appId, string prepayId, RSA privateKey)
    {
        var timeStamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var nonceStr = Guid.NewGuid().ToString("N");
        var package = $"prepay_id={prepayId}";
        var message = $"{appId}\n{timeStamp}\n{nonceStr}\n{package}\n";
        var paySign = Convert.ToBase64String(privateKey.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        return new WechatJsapiPayParameters(appId, timeStamp, nonceStr, package, "RSA", paySign);
    }

    private async Task<RSA> LoadMerchantPrivateKeyAsync()
    {
        var privateKeyPath = ResolvePath(wechatOptions.Value.Pay.PrivateKeyPath);
        if (string.IsNullOrWhiteSpace(privateKeyPath) || !File.Exists(privateKeyPath))
        {
            throw new InvalidOperationException("微信支付商户私钥文件不存在。");
        }

        var pem = await File.ReadAllTextAsync(privateKeyPath);
        var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        return rsa;
    }

    private string BuildApiUrl(string path)
        => CombineUrl(publicEndpointsOptions.Value.Api.BaseUrl, path);

    private string NormalizeReturnUrl(string? returnUrl)
    {
        var memberBaseUrl = publicEndpointsOptions.Value.MemberApp.BaseUrl;
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return CombineUrl(memberBaseUrl, "/profile");
        }

        if (Uri.TryCreate(returnUrl, UriKind.Absolute, out var absolute))
        {
            return absolute.ToString().StartsWith(memberBaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                ? absolute.ToString()
                : CombineUrl(memberBaseUrl, "/profile");
        }

        return CombineUrl(memberBaseUrl, returnUrl);
    }

    private string ResolvePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        return Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(environment.ContentRootPath, path));
    }

    private async Task NotifyPaymentChangedAsync(PaymentOrder payment)
    {
        await realtimeNotifier.NotifyMemberDashboardChangedAsync(payment.MemberId, payment.SessionId);
        await realtimeNotifier.NotifyConsultantSessionChangedAsync(payment.SessionId, payment.MemberId);
        await realtimeNotifier.NotifyConsultantQueueChangedAsync(payment.SessionId, payment.MemberId);
    }

    private static int ToWechatFen(decimal amount)
        => (int)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

    private static string CombineUrl(string baseUrl, string path)
        => $"{baseUrl.TrimEnd('/')}/{(path ?? string.Empty).TrimStart('/')}";

    private static string BuildQueryString(IReadOnlyDictionary<string, string?> values)
        => string.Join("&", values
            .Where(item => item.Value is not null)
            .Select(item => $"{WebUtility.UrlEncode(item.Key)}={WebUtility.UrlEncode(item.Value)}"));

    private string EncodeState(WechatOAuthState state)
    {
        var json = JsonSerializer.Serialize(state, _jsonOptions);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(json));
    }

    private WechatOAuthState DecodeState(string? state)
    {
        if (string.IsNullOrWhiteSpace(state))
        {
            throw new InvalidOperationException("微信授权 state 不能为空。");
        }

        var json = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(state));
        return JsonSerializer.Deserialize<WechatOAuthState>(json, _jsonOptions)
            ?? throw new InvalidOperationException("微信授权 state 无效。");
    }

    private static string AddResultToReturnUrl(string returnUrl, bool success, string error)
    {
        var separator = returnUrl.Contains('?') ? "&" : "?";
        return success
            ? $"{returnUrl}{separator}wechatBound=1"
            : $"{returnUrl}{separator}wechatBound=0&error={WebUtility.UrlEncode(error)}";
    }

    private static string DecryptResource(WechatPayNotifyEncryptedResource resource, string apiV3Key)
    {
        if (string.IsNullOrWhiteSpace(apiV3Key) || Encoding.UTF8.GetByteCount(apiV3Key) != 32)
        {
            throw new InvalidOperationException("微信支付 API v3 密钥必须为 32 字节。");
        }

        var cipherBytes = Convert.FromBase64String(resource.Ciphertext);
        var tag = cipherBytes[^16..];
        var ciphertext = cipherBytes[..^16];
        var plaintext = new byte[ciphertext.Length];
        using var aesGcm = new AesGcm(Encoding.UTF8.GetBytes(apiV3Key), 16);
        aesGcm.Decrypt(
            Encoding.UTF8.GetBytes(resource.Nonce),
            ciphertext,
            tag,
            plaintext,
            string.IsNullOrWhiteSpace(resource.AssociatedData) ? null : Encoding.UTF8.GetBytes(resource.AssociatedData));
        return Encoding.UTF8.GetString(plaintext);
    }
}

public sealed record WechatJsapiPayParameters(
    string AppId,
    string TimeStamp,
    string NonceStr,
    string Package,
    string SignType,
    string PaySign);

internal sealed record WechatPrepayResult(string PrepayId, WechatJsapiPayParameters PayParameters);

internal sealed class WechatOAuthTokenResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = "";

    [JsonPropertyName("openid")]
    public string OpenId { get; set; } = "";

    [JsonPropertyName("unionid")]
    public string UnionId { get; set; } = "";

    [JsonPropertyName("errmsg")]
    public string ErrorMessage { get; set; } = "";
}

internal sealed class WechatOAuthUserInfoResponse
{
    [JsonPropertyName("openid")]
    public string OpenId { get; set; } = "";

    [JsonPropertyName("unionid")]
    public string UnionId { get; set; } = "";

    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = "";

    [JsonPropertyName("headimgurl")]
    public string HeadImageUrl { get; set; } = "";

    [JsonPropertyName("errmsg")]
    public string ErrorMessage { get; set; } = "";
}

internal sealed class WechatPrepayResponse
{
    [JsonPropertyName("prepay_id")]
    public string PrepayId { get; set; } = "";
}

internal sealed class WechatPayNotifyEnvelope
{
    [JsonPropertyName("resource")]
    public WechatPayNotifyEncryptedResource? Resource { get; set; }
}

internal sealed class WechatPayNotifyEncryptedResource
{
    [JsonPropertyName("associated_data")]
    public string AssociatedData { get; set; } = "";

    [JsonPropertyName("nonce")]
    public string Nonce { get; set; } = "";

    [JsonPropertyName("ciphertext")]
    public string Ciphertext { get; set; } = "";
}

internal sealed class WechatPaymentNotifyResource
{
    [JsonPropertyName("out_trade_no")]
    public string OutTradeNo { get; set; } = "";

    [JsonPropertyName("transaction_id")]
    public string TransactionId { get; set; } = "";

    [JsonPropertyName("trade_state")]
    public string TradeState { get; set; } = "";
}
