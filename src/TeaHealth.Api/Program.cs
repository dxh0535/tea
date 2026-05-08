using System.Text.Json;
using System.Diagnostics;
using Microsoft.OpenApi.Models;
using TeaHealth.Api.Models;
using TeaHealth.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddPolicy("dev", policy => policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin());
});

builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "食疗养生平台接口文档",
        Version = "v1",
        Description = "食疗养生平台后台、会员端、顾问端统一接口文档。",
        Contact = new OpenApiContact
        {
            Name = "食疗养生平台"
        }
    });

    var xmlPath = Path.Combine(AppContext.BaseDirectory, "TeaHealth.Api.xml");
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }

    options.SchemaFilter<SwaggerSchemaDescriptionFilter>();
    options.OperationFilter<SwaggerOperationExamplesFilter>();
    options.SupportNonNullableReferenceTypes();
});

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection("Database"));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.Configure<QiniuStorageOptions>(builder.Configuration.GetSection("Storage:Qiniu"));
builder.Services.Configure<RtcOptions>(builder.Configuration.GetSection("Realtime:Rtc"));
builder.Services.Configure<MemberHomeOptions>(builder.Configuration.GetSection("MemberHome"));
builder.Services.Configure<SessionPresenceOptions>(builder.Configuration.GetSection("SessionPresence"));
builder.Services.Configure<PublicEndpointsOptions>(builder.Configuration.GetSection("PublicEndpoints"));
builder.Services.Configure<WechatOptions>(builder.Configuration.GetSection("Wechat"));
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("qiniu")
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseProxy = false
    });
builder.Services.AddSingleton<StateStore>();
builder.Services.AddSingleton<QiniuStorageService>();
builder.Services.AddSingleton<RealtimeNotifier>();
builder.Services.AddSingleton<TeaService>();
builder.Services.AddSingleton<WechatIntegrationService>();
builder.Services.AddSingleton<AppFileLogger>();
builder.Services.AddHostedService<StartupWarmupService>();
builder.Services.AddHostedService<QueuedSessionCleanupService>();

var app = builder.Build();

var localStorageRoot = builder.Configuration["Storage:Local:Root"] ?? "storage";
var storageRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", localStorageRoot));
var publicRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "public"));
Directory.CreateDirectory(storageRoot);
Directory.CreateDirectory(publicRoot);

app.UseCors("dev");
app.Use(async (context, next) =>
{
    var fileLogger = context.RequestServices.GetRequiredService<AppFileLogger>();
    var stopwatch = Stopwatch.StartNew();
    var requestId = context.TraceIdentifier;
    var path = context.Request.Path.Value ?? "";
    var shouldLogAccess = !path.StartsWith("/storage", StringComparison.OrdinalIgnoreCase);

    try
    {
        await next();
    }
    catch (Exception ex)
    {
        await fileLogger.ErrorAsync("error", "API 未处理异常", new Dictionary<string, object?>
        {
            ["requestId"] = requestId,
            ["method"] = context.Request.Method,
            ["path"] = path,
            ["queryString"] = context.Request.QueryString.Value,
            ["statusCode"] = StatusCodes.Status500InternalServerError,
            ["remoteIp"] = context.Connection.RemoteIpAddress?.ToString()
        }, ex);
        throw;
    }
    finally
    {
        stopwatch.Stop();
        if (shouldLogAccess)
        {
            await fileLogger.InfoAsync("access", "HTTP 请求完成", new Dictionary<string, object?>
            {
                ["requestId"] = requestId,
                ["method"] = context.Request.Method,
                ["path"] = path,
                ["queryString"] = context.Request.QueryString.Value,
                ["statusCode"] = context.Response.StatusCode,
                ["elapsedMs"] = stopwatch.ElapsedMilliseconds,
                ["remoteIp"] = context.Connection.RemoteIpAddress?.ToString(),
                ["userAgent"] = context.Request.Headers.UserAgent.ToString()
            });
        }
    }
});
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.DocumentTitle = "TeaHealth API Docs";
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "TeaHealth API v1");
    options.RoutePrefix = "swagger";
    options.DisplayRequestDuration();
});

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
        storageRoot),
    RequestPath = "/storage"
});

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
        publicRoot),
    RequestPath = ""
});

app.MapHub<RealtimeHub>("/hubs/realtime");

app.MapGet("/", () => Results.Redirect("/swagger"))
    .ExcludeFromDescription();

var bootstrapGroup = app.MapGroup("/api")
    .WithTags("Bootstrap");

bootstrapGroup.MapGet("/bootstrap", async (TeaService service) => Results.Ok(await service.GetBootstrapAsync()))
    .WithName("GetBootstrap")
    .WithSummary("获取前端启动基础数据")
    .WithDescription("返回会员端、顾问端和后台初始化所需的基础配置、分类、产品统计和首页配置。")
    .Produces(StatusCodes.Status200OK);

var regionsGroup = app.MapGroup("/api/regions")
    .WithTags("Regions");

regionsGroup.MapGet("/provinces", async (TeaService service) => Results.Ok(await service.GetProvincesAsync()))
    .WithName("GetRegionProvinces")
    .WithSummary("获取启用省份列表")
    .WithDescription("返回会员端和后台省市区选择器使用的启用省级行政区划。")
    .Produces(StatusCodes.Status200OK);

regionsGroup.MapGet("/cities", async (string provinceCode, TeaService service) => Results.Ok(await service.GetCitiesAsync(provinceCode)))
    .WithName("GetRegionCities")
    .WithSummary("按省份获取城市列表")
    .WithDescription("根据 provinceCode 返回启用城市列表。")
    .Produces(StatusCodes.Status200OK);

regionsGroup.MapGet("/districts", async (string cityCode, TeaService service) => Results.Ok(await service.GetDistrictsAsync(cityCode)))
    .WithName("GetRegionDistricts")
    .WithSummary("按城市获取区县列表")
    .WithDescription("根据 cityCode 返回启用区县列表。区县在会员资料中可为空。")
    .Produces(StatusCodes.Status200OK);

var realtimeGroup = app.MapGroup("/api/realtime")
    .WithTags("Realtime");

realtimeGroup.MapGet("/rtc-config", (Microsoft.Extensions.Options.IOptions<RtcOptions> options) =>
{
    var configuredIceServers = options.Value.IceServers
        .Where(item => !string.IsNullOrWhiteSpace(item.Urls))
        .Select(item => new
        {
            urls = new[] { item.Urls },
            username = string.IsNullOrWhiteSpace(item.Username) ? null : item.Username,
            credential = string.IsNullOrWhiteSpace(item.Credential) ? null : item.Credential
        })
        .ToList();

    var stunIceServers = options.Value.StunServers
        .Where(item => !string.IsNullOrWhiteSpace(item))
        .Select(item => new
        {
            urls = new[] { item },
            username = (string?)null,
            credential = (string?)null
        });

    var turnIceServers = options.Value.TurnServers
        .Where(item => !string.IsNullOrWhiteSpace(item.Urls))
        .Select(item => new
        {
            urls = new[] { item.Urls },
            username = string.IsNullOrWhiteSpace(item.Username) ? null : item.Username,
            credential = string.IsNullOrWhiteSpace(item.Credential) ? null : item.Credential
        });

    var iceServers = configuredIceServers
        .Concat(stunIceServers)
        .Concat(turnIceServers)
        .DistinctBy(item => string.Join("|", item.urls) + "|" + item.username + "|" + item.credential)
        .ToList();

    var iceCandidatePoolSize = Math.Clamp(options.Value.IceCandidatePoolSize, 0, 10);

    return Results.Ok(new
    {
        iceServers,
        iceCandidatePoolSize,
        lanOptimized = options.Value.LanOptimized
    });
})
    .WithName("GetRtcConfig")
    .WithSummary("获取实时音视频配置")
    .WithDescription("返回 WebRTC 使用的 ICE 配置，包括 STUN、TURN 和其他音视频连接参数。")
    .Produces(StatusCodes.Status200OK);

var authGroup = app.MapGroup("/api/auth")
    .WithTags("Auth");

authGroup.MapPost("/register", async (MemberRegisterRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/auth/register", new { Member = await service.RegisterAsync(request) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("RegisterMember")
    .WithSummary("会员注册")
    .WithDescription("会员端注册接口，用于创建新的会员账号。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

authGroup.MapPost("/login", async (LoginRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { User = await service.LoginAsync(request) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("Login")
    .WithSummary("统一登录")
    .WithDescription("会员、顾问、管理员统一登录接口，根据角色类型返回对应身份信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

authGroup.MapGet("/invite-preview/{inviteCode}", async (string inviteCode, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetInvitePreviewAsync(inviteCode));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetInvitePreview")
    .WithSummary("预览健康邀请码")
    .WithDescription("根据健康邀请码预览邀请信息，供注册页判断是否展示邀请绑定提示。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

var memberGroup = app.MapGroup("/api/member")
    .WithTags("Member");

memberGroup.MapGet("/search", async (string? query, int page, int pageSize, TeaService service) =>
{
    return Results.Ok(await service.SearchMemberDiseasesAsync(query, page, pageSize));
})
    .WithName("SearchMemberDiseases")
    .WithSummary("会员端病症搜索")
    .WithDescription("搜索启用的调理大类、二级分类、常见症状和附加症状，并按大类与二级分类聚合返回相关调理方案。")
    .Produces(StatusCodes.Status200OK);

memberGroup.MapGet("/search-hot-keywords", async (TeaService service) => Results.Ok(await service.GetMemberSearchHotKeywordsAsync()))
    .WithName("GetMemberSearchHotKeywords")
    .WithSummary("获取会员端搜索热门词")
    .WithDescription("返回后台系统设置中启用的会员端搜索热门词，用于搜索页快捷入口。")
    .Produces(StatusCodes.Status200OK);

memberGroup.MapGet("/customer-feedbacks", async (string? primaryCategoryId, string? secondaryCategoryId, int limit, TeaService service) =>
        Results.Ok(await service.GetMemberCustomerFeedbacksAsync(primaryCategoryId, secondaryCategoryId, limit)))
    .WithName("GetMemberCustomerFeedbacks")
    .WithSummary("获取会员端客户反馈精选")
    .WithDescription("按调理大类和二级分类获取已启用且精选的脱敏客户反馈，优先展示同二级分类内容，不足时展示同调理大类内容。")
    .Produces(StatusCodes.Status200OK);

memberGroup.MapGet("/customer-feedbacks/{feedbackId}", async (string feedbackId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberCustomerFeedbackDetailAsync(feedbackId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { Message = "未找到可展示的客户反馈。" });
    }
})
    .WithName("GetMemberCustomerFeedbackDetail")
    .WithSummary("获取会员端客户反馈详情")
    .WithDescription("返回一条已脱敏、已启用且已精选的客户反馈详情，用于搜索详情页跳转查看。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/home-products", async (int limit, TeaService service) =>
        Results.Ok(await service.GetMemberHomeProductsAsync(limit)))
    .WithName("GetMemberHomeProducts")
    .WithSummary("获取会员端首页推荐产品")
    .WithDescription("返回后台产品管理中配置为首页推荐且已启用的产品，按首页推荐排序展示。")
    .Produces(StatusCodes.Status200OK);

memberGroup.MapGet("/products/{productId}", async (string productId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberProductDetailAsync(productId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberProductDetail")
    .WithSummary("获取会员端产品详情")
    .WithDescription("返回产品详情、媒体、关联病症和购买所需的计费类型。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapPost("/product-orders", async (ProductOrderCreateRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/member/product-orders", await service.CreateMemberProductOrderAsync(request));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateMemberProductOrder")
    .WithSummary("创建会员端产品直购订单")
    .WithDescription("会员从首页推荐或产品详情直接购买产品，茶饮按天计费，其他商品按件计费，并生成可支付订单。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/{memberId}/dashboard", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberDashboardAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberDashboard")
    .WithSummary("获取会员首页数据")
    .WithDescription("返回会员首页、视频页和调理记录所需的当前会话、健康评估、推荐订单等数据。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapPost("/{memberId}/region", async (string memberId, MemberRegionUpdateDto request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Member = await service.UpdateMemberRegionAsync(memberId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateMemberRegion")
    .WithSummary("更新会员省市区资料")
    .WithDescription("会员在个人中心维护省、市、区县归属，后端按编码反查名称保存，避免前端传错地区名称。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapGet("/{memberId}/online-chat/messages", async (string memberId, int page, int pageSize, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberOnlineChatMessagesAsync(memberId, page, pageSize));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberOnlineChatMessages")
    .WithSummary("分页获取会员在线客服历史消息")
    .WithDescription("按会员汇总返回所有在线客服会话中的历史消息，避免跨天或多次进入在线客服后只看到最新空会话。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/plan-payment/{sessionId}", async (string sessionId, string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberPlanPaymentAsync(sessionId, memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("GetMemberPlanPayment")
    .WithSummary("获取会员方案支付详情")
    .WithDescription("按会话编号获取会员可查看的调理方案、支付单和钱包摘要，用于在线客服方案卡片跳转后的支付确认页。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/promotion/dashboard/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberPromotionDashboardAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberPromotionDashboard")
    .WithSummary("获取会员推广中心数据")
    .WithDescription("返回会员推广中心概览所需的身份、审核状态、所属城市、邀请人数、邀请码、注册链接和结算记录等数据。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapPost("/promotion/apply-promoter", async (PromotionApplicationRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Application = await service.ApplyPromoterAsync(request.MemberId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ApplyPromoter")
    .WithSummary("申请成为推广员")
    .WithDescription("普通会员提交推广员申请，进入后台人工审核流程。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapPost("/promotion/apply-city-agent", async (PromotionApplicationRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Application = await service.ApplyCityAgentAsync(request.MemberId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ApplyCityAgent")
    .WithSummary("申请成为城市代理")
    .WithDescription("会员提交城市代理申请，进入后台人工审核流程。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapGet("/promotion/points/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberPointRecordsAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberPromotionPoints")
    .WithSummary("获取会员积分记录")
    .WithDescription("返回指定会员的积分统计汇总和积分明细记录。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/promotion/commissions/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberCommissionRecordsAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberPromotionCommissions")
    .WithSummary("获取会员佣金记录")
    .WithDescription("返回指定会员的红包统计汇总和红包明细记录。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/wallet/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberWalletAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberWallet")
    .WithSummary("获取会员钱包概览")
    .WithDescription("返回会员钱包余额、可转入钱包的结算单以及最近钱包流水。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapPost("/wallet/transfer-settlement", async (WalletTransferCreateDto request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.TransferSettlementToWalletAsync(request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("TransferSettlementToWallet")
    .WithSummary("将结算单整单转入钱包")
    .WithDescription("把一张已完成结算且尚未转入的钱包结算单整单转入会员钱包。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapGet("/wallet/transactions/{memberId}", async (
    string memberId,
    string? keyword,
    string? type,
    DateTime? startTime,
    DateTime? endTime,
    int page,
    int pageSize,
    TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberWalletTransactionsAsync(memberId, keyword, type, startTime, endTime, page, pageSize));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberWalletTransactions")
    .WithSummary("获取会员钱包流水")
    .WithDescription("返回会员钱包流水列表，支持关键字、类型、时间范围和分页筛选。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

memberGroup.MapGet("/therapy-diary/{memberId}", async (
    string memberId,
    string? sessionId,
    int page,
    int pageSize,
    TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberTherapyDiaryAsync(memberId, sessionId, page, pageSize));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("GetMemberTherapyDiary")
    .WithSummary("获取会员调理日记")
    .WithDescription("分页返回会员本人调理日记动态、可跟进调理记录、附件和顾问回复。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapPost("/therapy-diary", async (TherapyDiaryPostRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/member/therapy-diary", await service.CreateMemberTherapyDiaryPostAsync(request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateMemberTherapyDiaryPost")
    .WithSummary("发布调理日记")
    .WithDescription("会员把文字、图片、视频或语音发布到指定调理会话下，内容仅本人、接诊顾问和管理员可见。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapPost("/therapy-diary/{postId}/comments", async (string postId, TherapyDiaryCommentRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/member/therapy-diary/{postId}/comments", await service.AddTherapyDiaryCommentAsync(postId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateMemberTherapyDiaryComment")
    .WithSummary("会员回复调理日记")
    .WithDescription("会员在自己的调理日记下继续追加文字回复。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

memberGroup.MapDelete("/therapy-diary/{postId}", async (string postId, string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.DeleteMemberTherapyDiaryPostAsync(postId, memberId));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteMemberTherapyDiaryPost")
    .WithSummary("删除会员调理日记")
    .WithDescription("会员软删除自己的调理日记，历史数据保留但列表不再展示。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

var consultantGroup = app.MapGroup("/api/consultant")
    .WithTags("Consultant");

consultantGroup.MapGet("/therapy-diary", async (
    string consultantId,
    string? query,
    bool unrepliedOnly,
    int page,
    int pageSize,
    TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetConsultantTherapyDiaryAsync(consultantId, query, unrepliedOnly, page, pageSize));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("GetConsultantTherapyDiary")
    .WithSummary("获取顾问随访动态")
    .WithDescription("分页返回当前顾问接诊会员的调理日记，支持会员/会话关键字和未回复筛选。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

consultantGroup.MapPost("/therapy-diary/{postId}/comments", async (string postId, TherapyDiaryCommentRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/consultant/therapy-diary/{postId}/comments", await service.AddTherapyDiaryCommentAsync(postId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateConsultantTherapyDiaryComment")
    .WithSummary("顾问回复调理日记")
    .WithDescription("接诊顾问在会员调理日记下回复随访建议。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

var sessionsGroup = app.MapGroup("/api/sessions")
    .WithTags("Sessions");

sessionsGroup.MapGet("/queue", async (TeaService service) => Results.Ok(await service.GetQueueAsync()))
    .WithName("GetSessionQueue")
    .WithSummary("获取接诊队列")
    .WithDescription("返回当前待接诊和接诊中的会话队列，供顾问端实时展示。")
    .Produces(StatusCodes.Status200OK);

sessionsGroup.MapPost("/apply", async (MemberOnlyRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/sessions/apply", new { Session = await service.ApplyAsync(request.MemberId) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ApplySession")
    .WithSummary("发起视频接诊")
    .WithDescription("会员发起实时视频接诊申请，生成一条进入接诊队列的会话。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/upload-intake", async (UploadedSessionRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/sessions/upload-intake", new { Session = await service.CreateUploadedSessionAsync(request) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateUploadedSession")
    .WithSummary("提交图视接诊资料")
    .WithDescription("会员提交图片、视频、语音或文字资料，生成图视类接诊会话。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/chat/apply", async (MemberOnlyRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/sessions/chat/apply", new { Session = await service.ApplyOnlineChatAsync(request.MemberId) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ApplyOnlineChatSession")
    .WithSummary("发起在线客服")
    .WithDescription("会员发起文字、语音消息、图片和小视频在线客服会话。同一会员同一时间只保留一条进行中的在线客服会话。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapGet("/{sessionId}", async (string sessionId, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Session = await service.GetSessionAsync(sessionId) });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetSession")
    .WithSummary("获取会话详情")
    .WithDescription("返回指定会话的完整详情，包括辨证、方案、支付和媒体信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

sessionsGroup.MapPost("/{sessionId}/heartbeat", async (string sessionId, MemberOnlyRequest request, TeaService service) =>
{
    try
    {
        await service.TouchWaitingHeartbeatAsync(sessionId, request.MemberId);
        return Results.Ok(new { Message = "心跳已更新。" });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("TouchSessionHeartbeat")
    .WithSummary("更新排队会话心跳")
    .WithDescription("会员在等待接线期间定时上报在线心跳，超时未上报的待接诊会话会自动从接诊队列中清除。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

sessionsGroup.MapPost("/{sessionId}/accept", async (string sessionId, AcceptRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Session = await service.AcceptAsync(sessionId, request.ConsultantId) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("AcceptSession")
    .WithSummary("顾问接诊")
    .WithDescription("顾问接入指定会话，开始进入视频或图视接诊流程。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/end", async (string sessionId, AcceptRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Session = await service.EndAsync(sessionId, request.ConsultantId) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("EndSession")
    .WithSummary("结束接诊")
    .WithDescription("顾问结束当前接诊，会写入结束时间并更新会话状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/member-end", async (string sessionId, MemberOnlyRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Session = await service.EndByMemberAsync(sessionId, request.MemberId) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("MemberEndSession")
    .WithSummary("会员挂断当前视频会话")
    .WithDescription("会员在等待接线或视频连线过程中主动挂断，会结束当前视频会话并将顾问恢复为空闲状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/diagnosis", async (string sessionId, DiagnosisRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Diagnosis = await service.SaveDiagnosisAsync(sessionId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SaveDiagnosis")
    .WithSummary("保存辨证录入")
    .WithDescription("保存顾问录入的调理大类、二级症候、附加症状和综合补充信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/plan", async (string sessionId, PlanRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.SubmitPlanAsync(sessionId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SubmitPlan")
    .WithSummary("提交食疗方案")
    .WithDescription("提交顾问推荐的食疗方案、产品明细、天数、价格和注意事项，并生成支付单。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapGet("/{sessionId}/assets", async (string sessionId, TeaService service) => Results.Ok(await service.GetAssetsAsync(sessionId)))
    .WithName("GetSessionAssets")
    .WithSummary("获取会话媒体资料")
    .WithDescription("返回指定会话下的录制文件、截图、会员上传资料和语音说明等媒体资源。")
    .Produces(StatusCodes.Status200OK);

sessionsGroup.MapPost("/{sessionId}/assets", async (string sessionId, MediaRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/sessions/{sessionId}/assets", new { MediaAsset = await service.SaveAssetAsync(sessionId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SaveSessionAsset")
    .WithSummary("保存会话媒体资源")
    .WithDescription("保存会话中的录制文件、截图等媒体资源到存储并登记到会话。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/assets/external", async (string sessionId, ExternalMediaRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/sessions/{sessionId}/assets/external", new { MediaAsset = await service.SaveExternalAssetAsync(sessionId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SaveExternalSessionAsset")
    .WithSummary("登记外部媒体资源")
    .WithDescription("登记已经上传到外部存储的媒体资源，例如七牛云中的截图、录音或录制文件。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapGet("/{sessionId}/chat/messages", async (string sessionId, int page, int pageSize, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetSessionChatMessagesAsync(sessionId, page, pageSize));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetSessionChatMessages")
    .WithSummary("分页获取在线客服聊天消息")
    .WithDescription("分页返回指定在线客服会话的文字、语音消息、图片和小视频消息，默认 page=1、pageSize=30。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

sessionsGroup.MapPost("/{sessionId}/chat/messages", async (string sessionId, ChatMessageCreateRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/sessions/{sessionId}/chat/messages", new { Message = await service.AddSessionChatMessageAsync(sessionId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SendSessionChatMessage")
    .WithSummary("发送在线客服聊天消息")
    .WithDescription("在在线客服会话中发送文字、语音消息、图片或小视频。媒体消息需先上传文件，再提交附件元数据。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/chat/read", async (string sessionId, ChatReadRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.MarkSessionChatReadAsync(sessionId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("MarkSessionChatRead")
    .WithSummary("标记在线客服消息已读")
    .WithDescription("会员或顾问进入在线客服聊天窗口后，标记对方消息为已读，并通过 SignalR 推送已读状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/chat/upload-token", (string sessionId, QiniuUploadTokenRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(service.GetSessionChatUploadToken(sessionId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("GetSessionChatUploadToken")
    .WithSummary("获取在线客服媒体上传令牌")
    .WithDescription("返回在线客服图片、语音消息和小视频上传所需的七牛上传令牌；未启用七牛时返回本地配置兜底信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

sessionsGroup.MapPost("/{sessionId}/signaling", async (string sessionId, JsonElement body, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/sessions/{sessionId}/signaling", await service.AddSignalAsync(sessionId, body));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("AddSessionSignal")
    .WithSummary("写入会话信令消息")
    .WithDescription("保存 WebRTC 或实时通话相关的会话信令消息。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status404NotFound);

sessionsGroup.MapGet("/{sessionId}/signaling", async (string sessionId, string role, int afterSeq, TeaService service) =>
        Results.Ok(await service.GetSignalsAsync(sessionId, role, afterSeq)))
    .WithName("GetSessionSignals")
    .WithSummary("获取会话信令消息")
    .WithDescription("按序号拉取指定会话的信令消息，供实时音视频通话使用。")
    .Produces(StatusCodes.Status200OK);

var productsGroup = app.MapGroup("/api/products")
    .WithTags("Products");

productsGroup.MapGet("/", async (
        string? query,
        string? line,
        string? tag,
        string? memberId,
        string? sessionId,
        string? primaryCategoryId,
        string? secondaryCategoryId,
        string? extraSymptomIds,
        bool? applyDiagnosisFilter,
        TeaService service) =>
        Results.Ok(await service.SearchProductsAsync(query, line, tag, memberId, sessionId, primaryCategoryId, secondaryCategoryId, extraSymptomIds, applyDiagnosisFilter ?? true)))
    .WithName("SearchProducts")
    .WithSummary("搜索与推荐产品")
    .WithDescription("根据关键词、产品线、会员等级、病症分类和附加症状查询或推荐产品。默认按病症规则推荐；传入 applyDiagnosisFilter=false 时可全库搜索商品。")
    .Produces(StatusCodes.Status200OK);

var storageGroup = app.MapGroup("/api/storage")
    .WithTags("Storage");

storageGroup.MapGet("/qiniu/config", (TeaService service) => Results.Ok(service.GetQiniuConfig()))
    .WithName("GetQiniuConfig")
    .WithSummary("获取七牛云上传配置")
    .WithDescription("返回七牛云上传所需的基础配置，用于前端直传媒体资源。")
    .Produces(StatusCodes.Status200OK);

storageGroup.MapPost("/qiniu/upload-token", (QiniuUploadTokenRequest request, TeaService service) =>
        Results.Ok(service.GetQiniuUploadToken(request)))
    .WithName("CreateQiniuUploadToken")
    .WithSummary("创建七牛云上传凭证")
    .WithDescription("根据会话和资源类型生成七牛云上传凭证，供前端直传使用。")
    .Produces(StatusCodes.Status200OK);

storageGroup.MapPost("/admin/image", async (HttpRequest request, QiniuStorageService qiniuStorage, AppFileLogger fileLogger) =>
        await UploadAdminImageToQiniuAsync(request, qiniuStorage, fileLogger, "admin-image", "图片"))
    .DisableAntiforgery()
    .WithName("UploadAdminImage")
    .WithSummary("上传后台图片到七牛云")
    .WithDescription("后台统一图片上传入口。七牛云启用时必须上传到七牛，失败会直接返回错误，不再回退到本地存储。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status500InternalServerError);

storageGroup.MapPost("/admin/logo", async (HttpRequest request, QiniuStorageService qiniuStorage, AppFileLogger fileLogger) =>
        await UploadAdminImageToQiniuAsync(request, qiniuStorage, fileLogger, "category-logo", "Logo"))
    .DisableAntiforgery()
    .WithName("UploadAdminCategoryLogo")
    .WithSummary("上传调理大类 Logo")
    .WithDescription("后台病症管理上传调理大类图片 Logo 到七牛云，返回可直接保存到调理大类 LogoImageUrl 的图片地址。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status500InternalServerError);

app.MapGet("/api/secondary-categories/{secondaryCategoryId}/extra-symptoms", async (string secondaryCategoryId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetSecondaryCategorySymptomOptionsAsync(secondaryCategoryId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithTags("Sessions")
    .WithName("GetSecondaryCategoryExtraSymptoms")
    .WithSummary("获取二级分类附加症状")
    .WithDescription("返回指定二级分类下可联动的常见症状和附加症状；常见症状仅供顾问端参考提示。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

var paymentsGroup = app.MapGroup("/api/payments")
    .WithTags("Payments");

var wechatGroup = app.MapGroup("/api/wechat")
    .WithTags("Wechat");

wechatGroup.MapGet("/oauth/authorize", (string memberId, string? returnUrl, WechatIntegrationService wechat) =>
{
    try
    {
        return Results.Redirect(wechat.BuildOAuthAuthorizeUrl(memberId, returnUrl));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("StartWechatOAuth")
    .WithSummary("发起微信网页授权")
    .WithDescription("已登录会员发起微信公众号网页授权，授权成功后回调接口会绑定微信 openid、unionid、头像和昵称。")
    .Produces(StatusCodes.Status302Found)
    .Produces(StatusCodes.Status400BadRequest);

wechatGroup.MapGet("/oauth/callback", async (string? code, string? state, WechatIntegrationService wechat) =>
{
    var redirectUrl = await wechat.CompleteOAuthCallbackAsync(code, state);
    return Results.Redirect(redirectUrl);
})
    .WithName("WechatOAuthCallback")
    .WithSummary("微信网页授权回调")
    .WithDescription("接收微信网页授权 code，换取微信用户资料后绑定到当前会员，再跳回会员端页面。")
    .Produces(StatusCodes.Status302Found);

paymentsGroup.MapPost("/{paymentId}/pay", async (string paymentId, WalletPaymentRequestDto request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.PayAsync(paymentId, request.MemberId, request.UseWalletBalance));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("PayOrder")
    .WithSummary("模拟支付订单")
    .WithDescription("会员对指定支付单执行支付，可主动勾选余额支付，余额不足时支持钱包与外部支付混合抵扣。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

paymentsGroup.MapPost("/{paymentId}/wechat-jsapi", async (string paymentId, WechatJsapiPaymentRequestDto request, WechatIntegrationService wechat) =>
{
    try
    {
        return Results.Ok(await wechat.CreateJsapiPaymentAsync(paymentId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateWechatJsapiPayment")
    .WithSummary("创建微信 JSAPI 支付")
    .WithDescription("会员发起微信公众号 JSAPI 支付。若余额足够则直接完成钱包支付；余额不足时返回前端 WeixinJSBridge 调起参数。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

app.MapPost("/api/wechat-pay/notify", async (HttpRequest request, WechatIntegrationService wechat, AppFileLogger fileLogger) =>
{
    try
    {
        return Results.Ok(await wechat.HandlePayNotifyAsync(request));
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "微信支付通知处理失败。");
        await fileLogger.ErrorAsync("payment", "微信支付通知处理失败", new Dictionary<string, object?>
        {
            ["requestId"] = request.HttpContext.TraceIdentifier,
            ["path"] = request.Path.Value
        }, ex);
        return Results.BadRequest(new { code = "FAIL", message = ex.Message });
    }
})
    .WithTags("Wechat")
    .WithName("WechatPayNotify")
    .WithSummary("微信支付结果通知")
    .WithDescription("接收微信支付 API v3 结果通知，完成验签、解密、幂等确认支付，并触发订单、履约、红包和积分后续处理。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

paymentsGroup.MapPost("/{paymentId}/refund", async (string paymentId, RefundPaymentRequestDto request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.RefundAsync(paymentId, request.Reason));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("RefundOrderToWallet")
    .WithSummary("订单退款退回钱包")
    .WithDescription("对已支付订单执行退款，可填写退款原因，整单金额统一退回会员钱包，并将未结算红包和积分标记为失效。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

var fulfillmentGroup = app.MapGroup("/api/fulfillment")
    .WithTags("Fulfillment");

fulfillmentGroup.MapPost("/{fulfillmentId}/ship", async (string fulfillmentId, ShipmentRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Fulfillment = await service.ShipAsync(fulfillmentId, request) });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("ShipFulfillment")
    .WithSummary("提交发货信息")
    .WithDescription("为履约单录入物流公司和运单号，并更新发货状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

fulfillmentGroup.MapPost("/{fulfillmentId}/deliver", async (string fulfillmentId, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Fulfillment = await service.DeliverAsync(fulfillmentId) });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeliverFulfillment")
    .WithSummary("标记订单签收")
    .WithDescription("为履约单标记签收，签收后红包自动转为待结算，积分自动转为已生效。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status404NotFound);

var adminGroup = app.MapGroup("/api/admin")
    .WithTags("Admin");

adminGroup.MapGet("/dashboard", async (string? query, TeaService service) => Results.Ok(await service.GetAdminDashboardAsync(query)))
    .WithName("GetAdminDashboard")
    .WithSummary("获取后台总览数据")
    .WithDescription("返回后台首页所需的总览统计、会员数据、会话数据、订单数据和运营信息。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/member-management", async (TeaService service, string? query, int page = 1, int pageSize = 20) => Results.Ok(await service.GetMemberManagementAsync(query, page, pageSize)))
    .WithName("GetMemberManagement")
    .WithSummary("获取会员管理数据")
    .WithDescription("返回会员管理页所需的会员列表、等级信息和钱包摘要，支持分页、关键字搜索。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/regions", async (string? level, string? parentCode, string? query, string? status, int page, int pageSize, TeaService service) =>
    Results.Ok(await service.GetAdminRegionsAsync(level, parentCode, query, status, page, pageSize)))
    .WithName("GetAdminRegions")
    .WithSummary("分页获取省市区基础数据")
    .WithDescription("后台查看省市区基础数据，支持 level、parentCode、query、status、page、pageSize。level 可选 province/city/district。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/regions/{level}/{code}/toggle", async (string level, string code, TogglePrimaryCategoryRequest request, TeaService service) =>
{
    try
    {
        await service.ToggleRegionAsync(level, code, request.Active);
        return Results.Ok(new { Message = request.Active ? "行政区划已启用" : "行政区划已停用" });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { Message = "行政区划不存在。" });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleAdminRegion")
    .WithSummary("启用或停用省市区")
    .WithDescription("省市区作为基础字典不做删除，只允许后台启用或停用。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapGet("/membership-levels", async (TeaService service) => Results.Ok(new
{
    MembershipLevels = await service.GetMembershipLevelsAsync()
}))
    .WithName("GetMembershipLevels")
    .WithSummary("获取等级折扣配置")
    .WithDescription("返回系统设置页所需的会员等级与品类折扣配置，不依赖会员管理分页列表。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/search-hot-keywords", async (TeaService service) => Results.Ok(new
{
    Keywords = await service.GetSearchHotKeywordsAsync()
}))
    .WithName("GetSearchHotKeywords")
    .WithSummary("获取搜索热门词配置")
    .WithDescription("返回系统设置页维护的会员端搜索热门词，包含排序和启用状态。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/extra-symptoms", async (string? query, string? primaryCategoryId, string? secondaryCategoryId, TeaService service)
        => Results.Ok(await service.GetExtraSymptomManagementAsync(query, primaryCategoryId, secondaryCategoryId)))
      .WithName("GetExtraSymptomManagement")
      .WithSummary("获取病症管理数据")
      .WithDescription("返回调理大类、二级分类、常见症状和附加症状的病症管理数据，可按关键字和分类筛选。")
      .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/products", async (string? query, string? line, string? primaryCategoryId, string? secondaryCategoryId, string? role, bool? homeRecommended, int page, int pageSize, TeaService service)
        => Results.Ok(await service.GetProductManagementAsync(query, line, primaryCategoryId, secondaryCategoryId, role, homeRecommended, page, pageSize)))
    .WithName("GetProductManagement")
    .WithSummary("获取产品管理数据")
    .WithDescription("返回产品列表以及与调理大类、二级分类、附加症状的关联配置，支持分页、关键字搜索、产品线和角色筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/customer-feedbacks", async (string? query, string? primaryCategoryId, string? secondaryCategoryId, bool? active, bool? featured, int page, int pageSize, TeaService service)
        => Results.Ok(await service.GetAdminCustomerFeedbacksAsync(query, primaryCategoryId, secondaryCategoryId, active, featured, page, pageSize)))
    .WithName("GetAdminCustomerFeedbacks")
    .WithSummary("分页获取客户反馈精选")
    .WithDescription("返回后台手工维护的脱敏客户反馈精选列表，支持分页、关键字搜索、调理大类、二级分类、启用状态和精选状态筛选。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/diagnosis-records", async (
    string? query,
    string? sessionStatus,
    string? serviceMode,
    DateTime? startTime,
    DateTime? endTime,
    int page,
    int pageSize,
    TeaService service) =>
        Results.Ok(await service.GetDiagnosisRecordManagementAsync(query, sessionStatus, serviceMode, startTime, endTime, page, pageSize)))
    .WithName("GetDiagnosisRecordManagement")
    .WithSummary("获取会员诊断记录列表")
    .WithDescription("返回诊断记录分页列表，支持关键字、会话状态、服务模式、时间范围筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/orders", async (
    string? query,
    string? paymentStatus,
    string? fulfillmentStatus,
    DateTime? startTime,
    DateTime? endTime,
    int page,
    int pageSize,
    TeaService service) =>
        Results.Ok(await service.GetAdminOrderManagementAsync(query, paymentStatus, fulfillmentStatus, startTime, endTime, page, pageSize)))
    .WithName("GetAdminOrderManagement")
    .WithSummary("获取订单管理列表")
    .WithDescription("返回订单分页列表，支持关键字、支付状态、履约状态、时间范围筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/primary-categories", async (PrimaryCategoryUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/admin/primary-categories", new { PrimaryCategory = await service.CreatePrimaryCategoryAsync(request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreatePrimaryCategory")
    .WithSummary("新增调理大类")
    .WithDescription("在病症管理中新增一个调理大类，支持名称、排序、一句话描述、启用状态和后台功能描述配置。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/primary-categories/{primaryCategoryId}", async (string primaryCategoryId, PrimaryCategoryUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { PrimaryCategory = await service.UpdatePrimaryCategoryAsync(primaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdatePrimaryCategory")
    .WithSummary("修改调理大类")
    .WithDescription("修改调理大类名称、排序、一句话描述、启用状态和后台功能描述配置。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/primary-categories/{primaryCategoryId}/toggle", async (string primaryCategoryId, TogglePrimaryCategoryRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { PrimaryCategory = await service.TogglePrimaryCategoryAsync(primaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("TogglePrimaryCategory")
    .WithSummary("启停调理大类")
    .WithDescription("启用或停用指定调理大类。停用后顾问端不再展示该大类。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/primary-categories/{primaryCategoryId}", async (string primaryCategoryId, TeaService service) =>
{
    try
    {
        await service.DeletePrimaryCategoryAsync(primaryCategoryId);
        return Results.Ok(new { Success = true });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeletePrimaryCategory")
    .WithSummary("删除调理大类")
    .WithDescription("删除未被历史诊断记录引用的调理大类；如存在历史引用则会阻止删除。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/primary-categories/{primaryCategoryId}/secondary-categories", async (string primaryCategoryId, SecondaryCategoryUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created($"/api/admin/primary-categories/{primaryCategoryId}/secondary-categories", new { SecondaryCategory = await service.CreateSecondaryCategoryAsync(primaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateSecondaryCategory")
    .WithSummary("新增二级分类")
    .WithDescription("在指定调理大类下新增二级分类，用于辨证录入和产品归属。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/secondary-categories/{secondaryCategoryId}", async (string secondaryCategoryId, SecondaryCategoryUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { SecondaryCategory = await service.UpdateSecondaryCategoryAsync(secondaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateSecondaryCategory")
    .WithSummary("修改二级分类")
    .WithDescription("修改二级分类名称、排序和备注等信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/secondary-categories/{secondaryCategoryId}/toggle", async (string secondaryCategoryId, ToggleSecondaryCategoryRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { SecondaryCategory = await service.ToggleSecondaryCategoryAsync(secondaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleSecondaryCategory")
    .WithSummary("启停二级分类")
    .WithDescription("启用或停用指定二级分类。停用后顾问端不再展示该分类。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/secondary-categories/{secondaryCategoryId}", async (string secondaryCategoryId, TeaService service) =>
{
    try
    {
        await service.DeleteSecondaryCategoryAsync(secondaryCategoryId);
        return Results.Ok(new { Success = true });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteSecondaryCategory")
    .WithSummary("删除二级分类")
    .WithDescription("删除未被历史诊断记录引用的二级分类；如存在历史引用则会阻止删除。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/secondary-categories/{secondaryCategoryId}/common-symptoms", async (string secondaryCategoryId, CommonSymptomUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/admin/common-symptoms", new { CommonSymptom = await service.CreateCommonSymptomAsync(secondaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateCommonSymptom")
    .WithSummary("新增常见症状")
    .WithDescription("在指定二级分类下新增常见症状，供顾问端辨证录入时作为参考提示。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/common-symptoms/{commonSymptomId}", async (string commonSymptomId, CommonSymptomUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { CommonSymptom = await service.UpdateCommonSymptomAsync(commonSymptomId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateCommonSymptom")
    .WithSummary("修改常见症状")
    .WithDescription("修改常见症状名称、排序、备注和状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/common-symptoms/{commonSymptomId}/toggle", async (string commonSymptomId, ToggleCommonSymptomRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { CommonSymptom = await service.ToggleCommonSymptomAsync(commonSymptomId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleCommonSymptom")
    .WithSummary("启停常见症状")
    .WithDescription("启用或停用指定常见症状。停用后顾问端不再展示该参考症状。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/common-symptoms/{commonSymptomId}", async (string commonSymptomId, TeaService service) =>
{
    try
    {
        await service.DeleteCommonSymptomAsync(commonSymptomId);
        return Results.Ok(new { Success = true });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteCommonSymptom")
    .WithSummary("删除常见症状")
    .WithDescription("删除指定常见症状。第一版常见症状不被诊断、产品和订单引用，可直接删除。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/secondary-categories/{secondaryCategoryId}/extra-symptoms", async (string secondaryCategoryId, ExtraSymptomUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/admin/extra-symptoms", new { ExtraSymptom = await service.CreateExtraSymptomAsync(secondaryCategoryId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateExtraSymptom")
    .WithSummary("新增附加症状")
    .WithDescription("在指定二级分类下新增附加症状，供顾问端随二级症候联动多选。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/extra-symptoms/{extraSymptomId}", async (string extraSymptomId, ExtraSymptomUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { ExtraSymptom = await service.UpdateExtraSymptomAsync(extraSymptomId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateExtraSymptom")
    .WithSummary("修改附加症状")
    .WithDescription("修改附加症状名称、排序、备注和状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/extra-symptoms/{extraSymptomId}/toggle", async (string extraSymptomId, ToggleExtraSymptomRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { ExtraSymptom = await service.ToggleExtraSymptomAsync(extraSymptomId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleExtraSymptom")
    .WithSummary("启停附加症状")
    .WithDescription("启用或停用指定附加症状。停用后顾问端不再展示该症状。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/extra-symptoms/{extraSymptomId}", async (string extraSymptomId, TeaService service) =>
{
    try
    {
        await service.DeleteExtraSymptomAsync(extraSymptomId);
        return Results.Ok(new { Success = true });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteExtraSymptom")
    .WithSummary("删除附加症状")
    .WithDescription("删除未被历史记录使用的附加症状；如已被历史数据使用则应优先停用。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/customer-feedbacks", async (CustomerFeedbackUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/admin/customer-feedbacks", new { Feedback = await service.CreateCustomerFeedbackAsync(request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateCustomerFeedback")
    .WithSummary("新增客户反馈精选")
    .WithDescription("新增一条后台手工整理并脱敏后的客户反馈精选，可关联调理大类、二级分类、常见症状和附加症状。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/customer-feedbacks/{feedbackId}", async (string feedbackId, CustomerFeedbackUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Feedback = await service.UpdateCustomerFeedbackAsync(feedbackId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateCustomerFeedback")
    .WithSummary("编辑客户反馈精选")
    .WithDescription("编辑一条客户反馈精选的脱敏文案、分类关联、媒体地址、排序、精选状态和启用状态。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/customer-feedbacks/{feedbackId}/toggle", async (string feedbackId, ToggleCustomerFeedbackRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Feedback = await service.ToggleCustomerFeedbackAsync(feedbackId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleCustomerFeedback")
    .WithSummary("启用或停用客户反馈精选")
    .WithDescription("切换客户反馈精选的启用状态，停用后会员端不再展示。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/customer-feedbacks/{feedbackId}", async (string feedbackId, TeaService service) =>
{
    try
    {
        await service.DeleteCustomerFeedbackAsync(feedbackId);
        return Results.NoContent();
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteCustomerFeedback")
    .WithSummary("删除客户反馈精选")
    .WithDescription("删除后台手工维护的客户反馈精选。第一版反馈不直接引用会员原始日记，可直接删除。")
    .Produces(StatusCodes.Status204NoContent)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/products", async (ProductUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Created("/api/admin/products", new { Product = await service.CreateProductAsync(request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("CreateProduct")
    .WithSummary("新增产品")
    .WithDescription("新增产品基础信息，并配置产品所属调理大类、二级分类以及可选附加症状。")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPut("/products/{productId}", async (string productId, ProductUpsertRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Product = await service.UpdateProductAsync(productId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateProduct")
    .WithSummary("修改产品")
    .WithDescription("修改产品基础信息、价格方式、产品角色以及病症归属配置。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/products/{productId}/toggle", async (string productId, ToggleProductRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Product = await service.ToggleProductAsync(productId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ToggleProduct")
    .WithSummary("启停产品")
    .WithDescription("启用或停用指定产品。停用后顾问端不再推荐该产品。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/products/{productId}", async (string productId, TeaService service) =>
{
    try
    {
        await service.DeleteProductAsync(productId);
        return Results.Ok(new { Success = true });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("DeleteProduct")
    .WithSummary("删除产品")
    .WithDescription("删除未被历史方案引用的产品；如已被历史方案使用，建议优先停用。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapGet("/products/{productId}/media", async (string productId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetProductMediaAsync(productId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetProductMedia")
    .WithSummary("获取产品图片与视频")
    .WithDescription("返回指定产品的主图、辅图和视频列表，供后台产品编辑弹窗展示和管理。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapPost("/products/{productId}/media", async (string productId, ProductMediaUploadRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Media = await service.UploadProductMediaAsync(productId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UploadProductMedia")
    .WithSummary("上传产品图片或视频")
    .WithDescription("为指定产品上传主图、辅图或视频。七牛云启用时必须上传到七牛，失败会返回明确错误。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapDelete("/product-media/{productMediaId}", async (string productMediaId, TeaService service) =>
{
    try
    {
        await service.DeleteProductMediaAsync(productMediaId);
        return Results.Ok(new { Success = true });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("DeleteProductMedia")
    .WithSummary("删除产品图片或视频")
    .WithDescription("删除指定产品媒体记录，不影响产品基础信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapPost("/product-media/{productMediaId}/set-cover", async (string productMediaId, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Media = await service.SetProductMediaCoverAsync(productMediaId) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SetProductMediaCover")
    .WithSummary("设置产品主图")
    .WithDescription("将某张产品图片设为主图，并自动取消同产品其他主图标记。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/products/{productId}/media/reorder", async (string productId, SortProductMediaRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.ReorderProductGalleryMediaAsync(productId, request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ReorderProductGalleryMedia")
    .WithSummary("调整产品辅图顺序")
    .WithDescription("按拖拽后的顺序重排指定产品的辅图，仅作用于辅图列表，不影响主图和视频。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/members/{memberId}/level", async (string memberId, UpdateMemberLevelRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Member = await service.UpdateMemberLevelAsync(memberId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdateMemberLevel")
    .WithSummary("修改会员等级")
    .WithDescription("为指定会员设置会员等级，并影响后续下单折扣计算。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/membership-levels", async (SaveMembershipLevelsRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { MembershipLevels = await service.SaveMembershipLevelsAsync(request) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SaveMembershipLevels")
    .WithSummary("保存等级折扣配置")
    .WithDescription("保存会员等级与各产品品类折扣配置，供订单价格计算使用。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapPost("/search-hot-keywords", async (SaveSearchHotKeywordsRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Keywords = await service.SaveSearchHotKeywordsAsync(request) });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SaveSearchHotKeywords")
    .WithSummary("保存搜索热门词配置")
    .WithDescription("保存会员端搜索页热门词，支持新增、编辑、排序、启用和停用。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapGet("/member-profile/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetMemberProfileAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetMemberProfile")
    .WithSummary("获取会员档案详情")
    .WithDescription("返回单个会员的完整档案，包括会话、诊断、方案、订单和履约信息。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapGet("/wallets", async (string? query, int page, int pageSize, TeaService service) =>
        Results.Ok(await service.GetAdminWalletsAsync(query, page, pageSize)))
    .WithName("GetWalletManagement")
    .WithSummary("获取钱包管理数据")
    .WithDescription("返回会员钱包账户列表、余额统计和分页数据，支持关键字搜索。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/wallets/{memberId}", async (string memberId, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.GetAdminWalletAsync(memberId));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetAdminWallet")
    .WithSummary("获取单会员钱包详情")
    .WithDescription("返回指定会员的钱包余额、结算单转入记录和最近钱包流水。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapGet("/wallets/{memberId}/transfer-records", async (string memberId, TeaService service, int page = 1, int pageSize = 20) =>
{
    try
    {
        return Results.Ok(await service.GetAdminWalletTransferRecordsAsync(memberId, page, pageSize));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
})
    .WithName("GetAdminWalletTransferRecords")
    .WithSummary("分页获取会员结算单转入记录")
    .WithDescription("分页获取指定会员的结算单转入记录，供会员管理页弹出层查看。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);

adminGroup.MapPost("/wallets/recharge", async (AdminWalletRechargeCreateDto request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.AdminRechargeWalletAsync(request));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("AdminRechargeWallet")
    .WithSummary("后台人工充值钱包")
    .WithDescription("管理员直接为指定会员钱包入账充值金额，并生成钱包流水。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapGet("/wallet-transactions", async (
    string? query,
    string? type,
    string? memberId,
    DateTime? startTime,
    DateTime? endTime,
    int page,
    int pageSize,
    TeaService service) =>
        Results.Ok(await service.GetAdminWalletTransactionsAsync(query, type, memberId, startTime, endTime, page, pageSize)))
    .WithName("GetWalletTransactions")
    .WithSummary("获取钱包流水管理数据")
    .WithDescription("返回后台钱包流水列表，支持关键字、会员、流水类型、时间范围和分页筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/promoters", async (
    string? query,
    int applicationPage,
    int applicationPageSize,
    int promoterPage,
    int promoterPageSize,
    TeaService service) => Results.Ok(await service.GetPromoterManagementAsync(query, applicationPage, applicationPageSize, promoterPage, promoterPageSize)))
    .WithName("GetPromoterManagement")
    .WithSummary("获取推广员管理数据")
    .WithDescription("返回推广员申请单和推广员成员列表，两个列表都支持独立分页和关键字搜索。默认 applicationPage=1、applicationPageSize=20、promoterPage=1、promoterPageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/city-agents", async (
    string? query,
    int applicationPage,
    int applicationPageSize,
    int cityAgentPage,
    int cityAgentPageSize,
    TeaService service) => Results.Ok(await service.GetCityAgentManagementAsync(query, applicationPage, applicationPageSize, cityAgentPage, cityAgentPageSize)))
    .WithName("GetCityAgentManagement")
    .WithSummary("获取城市代理管理数据")
    .WithDescription("返回城市代理申请单和城市代理成员列表，两个列表都支持独立分页和关键字搜索。默认 applicationPage=1、applicationPageSize=20、cityAgentPage=1、cityAgentPageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/commissions", async (string? query, string? status, int page, int pageSize, TeaService service) => Results.Ok(await service.GetCommissionManagementAsync(query, status, page, pageSize)))
    .WithName("GetCommissionManagement")
    .WithSummary("获取佣金管理数据")
    .WithDescription("返回佣金记录、结算状态、推广员佣金和城市代理佣金拆分数据，支持分页、关键字搜索和状态筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/commission-settlements", async (string? query, int page, int pageSize, TeaService service) => Results.Ok(await service.GetCommissionSettlementManagementAsync(query, page, pageSize)))
    .WithName("GetCommissionSettlementManagement")
    .WithSummary("获取佣金结算单列表")
    .WithDescription("返回已生成的佣金结算单分页列表及其关联佣金记录和支付单信息，支持关键字搜索。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/commissions/settle", async (SettleCommissionRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(await service.SettleCommissionAsync(request.BeneficiaryMemberId));
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("SettleCommission")
    .WithSummary("执行佣金结算")
    .WithDescription("按受益会员结算当前全部待结算佣金，并生成结算单。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapGet("/points", async (string? query, string? status, int page, int pageSize, TeaService service) => Results.Ok(await service.GetPointManagementAsync(query, status, page, pageSize)))
    .WithName("GetPointManagement")
    .WithSummary("获取积分管理数据")
    .WithDescription("返回推广积分记录、状态和会员积分统计，支持分页、关键字搜索和状态筛选。默认 page=1，pageSize=20。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapGet("/promotion-settings", async (TeaService service) => Results.Ok(new { Settings = await service.GetPromotionSettingsAsync() }))
    .WithName("GetPromotionSettings")
    .WithSummary("获取推广设置")
    .WithDescription("返回推广员、城市代理、佣金比例、积分奖励等系统配置。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/promotion-settings", async (PromotionSettingsRequest request, TeaService service) =>
{
    return Results.Ok(new { Settings = await service.SavePromotionSettingsAsync(request) });
})
    .WithName("SavePromotionSettings")
    .WithSummary("保存推广设置")
    .WithDescription("保存推广佣金比例、积分奖励、结算规则等推广体系配置。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/relation-bindings/{memberId}", async (string memberId, UpdatePromotionBindingRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Member = await service.UpdatePromotionBindingAsync(memberId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("UpdatePromotionBinding")
    .WithSummary("调整推广关系")
    .WithDescription("调整会员的直属推荐人、所属城市和上级城市代理归属关系。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

adminGroup.MapGet("/relation-bindings", async (string? query, TeaService service) =>
        Results.Ok(await service.GetPromotionRelationManagementAsync(query)))
    .WithName("GetPromotionRelationManagement")
    .WithSummary("获取推广关系调整数据")
    .WithDescription("返回推广关系调整页所需的会员、推荐人、城市代理和城市归属数据。")
    .Produces(StatusCodes.Status200OK);

adminGroup.MapPost("/promotion-applications/{applicationId}/review", async (string applicationId, ReviewPromotionApplicationRequest request, TeaService service) =>
{
    try
    {
        return Results.Ok(new { Application = await service.ReviewPromotionApplicationAsync(applicationId, request) });
    }
    catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
    .WithName("ReviewPromotionApplication")
    .WithSummary("审核推广申请")
    .WithDescription("审核普通用户提交的推广员申请或城市代理申请，并写入审核结果。")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest);

static async Task<IResult> UploadAdminImageToQiniuAsync(
    HttpRequest request,
    QiniuStorageService qiniuStorage,
    AppFileLogger fileLogger,
    string defaultType,
    string displayName)
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { message = "请使用表单上传图片文件。" });
    }

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length <= 0)
    {
        return Results.BadRequest(new { message = $"请选择要上传的{displayName}图片。" });
    }

    if (!file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { message = $"{displayName}仅支持图片格式。" });
    }

    const long maxImageBytes = 5 * 1024 * 1024;
    if (file.Length > maxImageBytes)
    {
        return Results.BadRequest(new { message = $"{displayName}图片不能超过 5MB。" });
    }

    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp",
        ".gif"
    };
    if (string.IsNullOrWhiteSpace(extension) || !allowedExtensions.Contains(extension))
    {
        extension = file.ContentType.ToLowerInvariant() switch
        {
            var item when item.Contains("jpeg") => ".jpg",
            var item when item.Contains("webp") => ".webp",
            var item when item.Contains("gif") => ".gif",
            _ => ".png"
        };
    }

    if (!qiniuStorage.Enabled)
    {
        return Results.BadRequest(new { message = "七牛云存储未启用，无法上传图片。请先检查 API 配置文件 Storage:Qiniu:Enabled。" });
    }

    var requestedType = form["type"].ToString();
    var uploadType = NormalizeUploadType(string.IsNullOrWhiteSpace(requestedType) ? defaultType : requestedType);

    try
    {
        await using var stream = file.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        var objectKey = qiniuStorage.BuildObjectKey("admin", uploadType, extension);
        var url = await qiniuStorage.UploadAsync(memory.ToArray(), objectKey, file.ContentType);
        return Results.Ok(new
        {
            url,
            storage = "qiniu",
            objectKey
        });
    }
    catch (Exception ex)
    {
        await fileLogger.ErrorAsync("storage", "后台图片上传七牛失败", new Dictionary<string, object?>
        {
            ["fileName"] = file.FileName,
            ["contentType"] = file.ContentType,
            ["size"] = file.Length,
            ["type"] = uploadType
        }, ex);

        var detail = ex.Message.Contains("上传凭证无效", StringComparison.OrdinalIgnoreCase)
            ? ex.Message
            : "图片没有保存到本地。请检查七牛 AccessKey、SecretKey、Bucket、UploadHost、空间域名和服务器网络后重试。";

        return Results.Problem(
            title: "七牛云上传失败",
            detail: detail,
            statusCode: StatusCodes.Status500InternalServerError);
    }
}

static string NormalizeUploadType(string value)
{
    var normalized = new string((value ?? string.Empty)
        .Trim()
        .ToLowerInvariant()
        .Where(item => char.IsLetterOrDigit(item) || item is '-' or '_')
        .ToArray());

    return string.IsNullOrWhiteSpace(normalized) ? "admin-image" : normalized;
}

app.Run();


