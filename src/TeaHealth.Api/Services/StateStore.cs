using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class StateStore(IConfiguration configuration, IWebHostEnvironment environment, ILogger<StateStore> logger)
{
    private const string AppKey = "tea-platform";

    private readonly string _connectionString =
        configuration["Database:SqlServer:ConnectionString"]
        ?? configuration.GetConnectionString("TeaHealth")
        ?? throw new InvalidOperationException("Missing TeaHealth connection string.");
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _schemaScriptPath = ResolveSchemaScriptPath(environment.ContentRootPath);
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private readonly object _cacheLock = new();
    private PlatformState? _cachedState;
    private bool _schemaReady;

    private static string ResolveSchemaScriptPath(string contentRootPath)
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "database", "sqlserver", "001_create_platform_tables.sql")),
            Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "..", "..", "database", "sqlserver", "001_create_platform_tables.sql")),
            Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "..", "..", "..", "database", "sqlserver", "001_create_platform_tables.sql")),
            Path.GetFullPath(Path.Combine(contentRootPath, "database", "sqlserver", "001_create_platform_tables.sql"))
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return candidates[^1];
    }

    public async Task<PlatformState> LoadAsync()
    {
        var cached = TryGetCachedState();
        if (cached is not null)
        {
            logger.LogInformation("StateStore.LoadAsync cache hit.");
            return cached;
        }

        logger.LogInformation("StateStore.LoadAsync cache miss. Loading state from SQL Server.");
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        if (await HasNormalizedDataAsync(connection))
        {
            logger.LogInformation("StateStore.LoadAsync loading normalized state.");
            var normalized = await LoadNormalizedStateAsync(connection);
            EnsureMembershipDefaults(normalized);
            EnsureSearchHotKeywordDefaults(normalized);
            EnsurePromotionSettlementConsistency(normalized);
            SetCachedState(normalized);
            return normalized;
        }

        var state = await LoadAppStateAsync(connection);
        if (state is not null)
        {
            logger.LogInformation("StateStore.LoadAsync loading AppState fallback.");
            EnsureMembershipDefaults(state);
            EnsureSearchHotKeywordDefaults(state);
            EnsurePromotionSettlementConsistency(state);
            SetCachedState(state);
            return state;
        }

        logger.LogInformation("StateStore.LoadAsync no persisted state found. Seeding defaults.");
        var seed = SeedData.Create();
        EnsureMembershipDefaults(seed);
        EnsureSearchHotKeywordDefaults(seed);
        EnsurePromotionSettlementConsistency(seed);
        await SaveAsync(seed);
        return seed;
    }

    public async Task SaveAsync(PlatformState state)
    {
        await EnsureTablesAsync();

        var json = JsonSerializer.Serialize(state, _jsonOptions);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            await UpsertAppStateAsync(connection, transaction, json);
            await SyncNormalizedTablesAsync(connection, transaction, state);
            await transaction.CommitAsync();
            SetCachedState(state);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<Member?> FindMemberByPhoneAsync(string phone)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        return await QuerySingleMemberAsync(connection, null, """
            SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus,
                   ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, AddressDetail,
                   InviteCode, ReferrerMemberId, CityAgentMemberId,
                   WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                   CreatedAt, [Role]
            FROM dbo.Members
            WHERE Phone = @Phone
            """, [Parameter("@Phone", phone)]);
    }

    public async Task ToggleRegionAsync(string level, string code, bool active)
    {
        await EnsureTablesAsync();

        var table = level.Trim().ToLowerInvariant() switch
        {
            "province" => "dbo.RegionProvinces",
            "city" => "dbo.RegionCities",
            "district" => "dbo.RegionDistricts",
            _ => throw new InvalidOperationException("不支持的行政区划层级。")
        };

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, null, $"""
            UPDATE {table}
            SET Active = @Active, UpdatedAt = SYSUTCDATETIME()
            WHERE Code = @Code
            """, [
            Parameter("@Active", active),
            Parameter("@Code", code.Trim())
        ]);

        InvalidateCache();
    }

    public async Task<Member?> FindMemberByCredentialsAsync(string? phone, string? password)
    {
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        return await QuerySingleMemberAsync(connection, null, """
            SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus,
                   ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, AddressDetail,
                   InviteCode, ReferrerMemberId, CityAgentMemberId,
                   WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                   CreatedAt, [Role]
            FROM dbo.Members
            WHERE Phone = @Phone AND [Password] = @Password
            """, [Parameter("@Phone", phone), Parameter("@Password", password)]);
    }

    public async Task<Consultant?> FindConsultantByCredentialsAsync(string? account, string? password)
    {
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Account, [Password], [Role], [Status]
            FROM dbo.Consultants
            WHERE Account = @Account AND [Password] = @Password
            """;
        command.Parameters.Add(Parameter("@Account", account));
        command.Parameters.Add(Parameter("@Password", password));

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new Consultant
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Account = reader.GetString(2),
            Password = reader.GetString(3),
            Role = reader.GetString(4),
            Status = reader.GetString(5)
        };
    }

    public async Task<Member> BindWechatProfileAsync(string memberId, WechatUserProfile profile)
    {
        if (string.IsNullOrWhiteSpace(memberId))
        {
            throw new InvalidOperationException("会员不能为空。");
        }

        if (string.IsNullOrWhiteSpace(profile.OpenId))
        {
            throw new InvalidOperationException("微信 openid 不能为空。");
        }

        await EnsureTablesAsync();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var existed = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId,
                       WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                       CreatedAt, [Role]
                FROM dbo.Members
                WHERE WechatOpenId = @WechatOpenId AND Id <> @MemberId
                """, [Parameter("@WechatOpenId", profile.OpenId), Parameter("@MemberId", memberId)]);
            if (existed is not null)
            {
                throw new InvalidOperationException("该微信已经绑定其他会员。");
            }

            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId,
                       WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                       CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", memberId)]) ?? throw new KeyNotFoundException("会员不存在。");

            member.WechatOpenId = EnsureDbText(profile.OpenId, 64, "微信 openid");
            member.WechatUnionId = EnsureDbText(profile.UnionId, 64, "微信 unionid");
            member.WechatNickname = EnsureDbText(profile.Nickname, 80, "微信昵称");
            member.WechatAvatarUrl = EnsureDbText(profile.AvatarUrl, 500, "微信头像地址");
            member.WechatBoundAt = DateTime.UtcNow;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Members
                SET WechatOpenId = @WechatOpenId,
                    WechatUnionId = @WechatUnionId,
                    WechatNickname = @WechatNickname,
                    WechatAvatarUrl = @WechatAvatarUrl,
                    WechatBoundAt = @WechatBoundAt
                WHERE Id = @MemberId
                """, [
                Parameter("@WechatOpenId", member.WechatOpenId),
                Parameter("@WechatUnionId", member.WechatUnionId),
                Parameter("@WechatNickname", member.WechatNickname),
                Parameter("@WechatAvatarUrl", member.WechatAvatarUrl),
                Parameter("@WechatBoundAt", member.WechatBoundAt),
                Parameter("@MemberId", member.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "wechat_member_bound", new Dictionary<string, string>
            {
                ["memberId"] = member.Id,
                ["openId"] = member.WechatOpenId
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return member;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<PaymentOrder> PrepareWechatPaymentAsync(string paymentId, string memberId, bool useWalletBalance)
    {
        await EnsureTablesAsync();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var payment = await QuerySinglePaymentAsync(connection, transaction, """
                SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                       PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                       RefundReason,
                       [Status], CreatedAt, PaidAt
                FROM dbo.PaymentOrders
                WHERE Id = @PaymentId
                """, [Parameter("@PaymentId", paymentId)]) ?? throw new KeyNotFoundException("支付单不存在。");

            if (!string.Equals(payment.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会员无法支付该订单。");
            }

            if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                await transaction.CommitAsync();
                return payment;
            }

            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId,
                       WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                       CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", memberId)]) ?? throw new KeyNotFoundException("会员不存在。");
            if (string.IsNullOrWhiteSpace(member.WechatOpenId))
            {
                throw new InvalidOperationException("请先完成微信授权绑定。");
            }

            var walletUsedAmount = 0m;
            if (useWalletBalance)
            {
                var walletAccount = await GetOrCreateWalletAccountAsync(connection, transaction, memberId, DateTime.UtcNow);
                walletUsedAmount = decimal.Round(Math.Min(walletAccount.AvailableBalance, payment.Amount), 2);
            }

            payment.WalletPaymentSelected = useWalletBalance;
            payment.WalletUsedAmount = walletUsedAmount;
            payment.ExternalPayAmount = decimal.Round(Math.Max(0m, payment.Amount - walletUsedAmount), 2);
            payment.PaymentChannel = "wechat_jsapi";
            payment.WechatOutTradeNo = string.IsNullOrWhiteSpace(payment.WechatOutTradeNo)
                ? CreateWechatOutTradeNo(payment.Id)
                : payment.WechatOutTradeNo;
            payment.WechatPayStatus = payment.ExternalPayAmount <= 0 ? "wallet_only" : "prepaying";

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.PaymentOrders
                SET WalletPaymentSelected = @WalletPaymentSelected,
                    WalletUsedAmount = @WalletUsedAmount,
                    ExternalPayAmount = @ExternalPayAmount,
                    PaymentChannel = @PaymentChannel,
                    WechatOutTradeNo = @WechatOutTradeNo,
                    WechatPayStatus = @WechatPayStatus
                WHERE Id = @PaymentId
                """, [
                Parameter("@WalletPaymentSelected", payment.WalletPaymentSelected),
                Parameter("@WalletUsedAmount", payment.WalletUsedAmount),
                Parameter("@ExternalPayAmount", payment.ExternalPayAmount),
                Parameter("@PaymentChannel", payment.PaymentChannel),
                Parameter("@WechatOutTradeNo", payment.WechatOutTradeNo),
                Parameter("@WechatPayStatus", payment.WechatPayStatus),
                Parameter("@PaymentId", payment.Id)
            ]);

            await transaction.CommitAsync();
            InvalidateCache();
            return payment;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<PaymentOrder> AttachWechatPrepayAsync(string paymentId, string prepayId)
    {
        await EnsureTablesAsync();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await ExecuteAsync(connection, null, """
            UPDATE dbo.PaymentOrders
            SET WechatPrepayId = @WechatPrepayId,
                WechatPayStatus = @WechatPayStatus
            WHERE Id = @PaymentId
            """, [
            Parameter("@WechatPrepayId", prepayId),
            Parameter("@WechatPayStatus", "prepay_created"),
            Parameter("@PaymentId", paymentId)
        ]);

        InvalidateCache();
        return await QueryPaymentByIdAsync(connection, null, paymentId) ?? throw new KeyNotFoundException("支付单不存在。");
    }

    public async Task<PaymentOrder?> FindPaymentByWechatOutTradeNoAsync(string outTradeNo)
    {
        await EnsureTablesAsync();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        return await QuerySinglePaymentAsync(connection, null, """
            SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                   MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                   LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                   WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                   PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                   RefundReason,
                   [Status], CreatedAt, PaidAt
            FROM dbo.PaymentOrders
            WHERE WechatOutTradeNo = @WechatOutTradeNo
            """, [Parameter("@WechatOutTradeNo", outTradeNo)]);
    }

    public async Task MarkWechatPaymentSucceededAsync(string paymentId, string transactionId)
    {
        await EnsureTablesAsync();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, null, """
            UPDATE dbo.PaymentOrders
            SET WechatTransactionId = @WechatTransactionId,
                WechatPayStatus = @WechatPayStatus,
                WechatPaidAt = @WechatPaidAt
            WHERE Id = @PaymentId
            """, [
            Parameter("@WechatTransactionId", transactionId),
            Parameter("@WechatPayStatus", "success"),
            Parameter("@WechatPaidAt", DateTime.UtcNow),
            Parameter("@PaymentId", paymentId)
        ]);
        InvalidateCache();
    }

    public async Task<AdminUser?> FindAdminByCredentialsAsync(string? account, string? password)
    {
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Account, [Password], [Role]
            FROM dbo.AdminUsers
            WHERE Account = @Account AND [Password] = @Password
            """;
        command.Parameters.Add(Parameter("@Account", account));
        command.Parameters.Add(Parameter("@Password", password));

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new AdminUser
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Account = reader.GetString(2),
            Password = reader.GetString(3),
            Role = reader.GetString(4)
        };
    }

    public async Task<Member> CreateMemberAsync(MemberRegisterRequest request)
    {
        await EnsureTablesAsync();

        var normalizedName = EnsureRequiredDbText(request.Name, 60, "会员姓名");
        var normalizedPhone = EnsureRequiredDbText(request.Phone, 20, "手机号");
        var normalizedPassword = EnsureRequiredDbText(request.Password, 200, "登录密码");
        var normalizedGender = EnsureDbText(request.Gender, 10, "性别");
        var normalizedBirthday = EnsureDbText(request.Birthday, 10, "生日");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var region = await ResolveRegionAsync(connection, transaction, request.ProvinceCode, request.CityCode, request.DistrictCode, false);
            var existed = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                FROM dbo.Members
                WHERE Phone = @Phone
                """, [Parameter("@Phone", normalizedPhone)]);

            if (existed is not null)
            {
                throw new InvalidOperationException("手机号已注册");
            }

            var normalizedInviteCode = NormalizeInviteCode(request.InviteCode);
            var referrerMemberId = string.Empty;
            if (!string.IsNullOrWhiteSpace(normalizedInviteCode))
            {
                var referrer = await QuerySingleMemberAsync(connection, transaction, """
                    SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                    FROM dbo.Members
                    WHERE InviteCode = @InviteCode
                    """, [Parameter("@InviteCode", normalizedInviteCode)]);
                referrerMemberId = referrer?.Id ?? string.Empty;
            }

            var member = new Member
            {
                Id = await GetNextNumericMemberIdAsync(connection, transaction),
                Name = normalizedName,
                Phone = normalizedPhone,
                Password = normalizedPassword,
                Gender = normalizedGender,
                Birthday = normalizedBirthday,
                LevelKey = "standard",
                PromotionRole = "normal_user",
                PromotionStatus = "inactive",
                ProvinceCode = region.ProvinceCode,
                ProvinceName = region.ProvinceName,
                CityCode = region.CityCode,
                CityName = region.CityName,
                DistrictCode = region.DistrictCode,
                DistrictName = region.DistrictName,
                InviteCode = await GenerateUniqueInviteCodeAsync(connection, transaction),
                ReferrerMemberId = referrerMemberId,
                CityAgentMemberId = string.Empty,
                CreatedAt = DateTime.UtcNow,
                Role = "member"
            };

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.Members (
                    Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus,
                    ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, AddressDetail,
                    InviteCode, ReferrerMemberId, CityAgentMemberId,
                    WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                    CreatedAt, [Role]
                )
                VALUES (
                    @Id, @Name, @Phone, @Password, @Gender, @Birthday, @LevelKey, @PromotionRole, @PromotionStatus,
                    @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @AddressDetail,
                    @InviteCode, @ReferrerMemberId, @CityAgentMemberId,
                    @WechatOpenId, @WechatUnionId, @WechatNickname, @WechatAvatarUrl, @WechatBoundAt,
                    @CreatedAt, @Role
                )
                """, [
                Parameter("@Id", member.Id),
                Parameter("@Name", member.Name),
                Parameter("@Phone", member.Phone),
                Parameter("@Password", member.Password),
                Parameter("@Gender", member.Gender),
                Parameter("@Birthday", member.Birthday),
                Parameter("@LevelKey", member.LevelKey),
                Parameter("@PromotionRole", member.PromotionRole),
                Parameter("@PromotionStatus", member.PromotionStatus),
                Parameter("@ProvinceCode", member.ProvinceCode),
                Parameter("@ProvinceName", member.ProvinceName),
                Parameter("@CityCode", member.CityCode),
                Parameter("@CityName", member.CityName),
                Parameter("@DistrictCode", member.DistrictCode),
                Parameter("@DistrictName", member.DistrictName),
                Parameter("@AddressDetail", member.AddressDetail ?? string.Empty),
                Parameter("@InviteCode", member.InviteCode),
                Parameter("@ReferrerMemberId", member.ReferrerMemberId),
                Parameter("@CityAgentMemberId", member.CityAgentMemberId),
                Parameter("@WechatOpenId", string.Empty),
                Parameter("@WechatUnionId", string.Empty),
                Parameter("@WechatNickname", string.Empty),
                Parameter("@WechatAvatarUrl", string.Empty),
                Parameter("@WechatBoundAt", DBNull.Value),
                Parameter("@CreatedAt", member.CreatedAt),
                Parameter("@Role", member.Role)
            ]);

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ActionLogs (Id, [Action], PayloadJson, CreatedAt)
                VALUES (@Id, @Action, @PayloadJson, @CreatedAt)
                """, [
                Parameter("@Id", Guid.NewGuid().ToString("N")[..18]),
                Parameter("@Action", "member.register"),
                Parameter("@PayloadJson", JsonSerializer.Serialize(new Dictionary<string, string> { ["memberId"] = member.Id }, _jsonOptions)),
                Parameter("@CreatedAt", DateTime.UtcNow)
            ]);

            await transaction.CommitAsync();
            InvalidateCache();
            return member;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<ConsultationSession> CreateSessionAsync(string memberId, string serviceMode = "live_video", string? intakeNotes = null)
    {
        await EnsureTablesAsync();
        var normalizedServiceMode = EnsureRequiredDbText(string.IsNullOrWhiteSpace(serviceMode) ? "live_video" : serviceMode, 32, "服务模式");
        var normalizedIntakeNotes = EnsureDbText(intakeNotes, 1000, "接诊备注");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", memberId)]);
            if (member is null)
            {
                throw new InvalidOperationException("会员不存在。");
            }

            var existed = await QuerySingleSessionAsync(connection, transaction, """
                SELECT TOP (1) Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                               WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE MemberId = @MemberId AND ServiceMode = @ServiceMode AND [Status] IN ('queued', 'active')
                ORDER BY QueuedAt DESC, Id DESC
                """, [Parameter("@MemberId", memberId), Parameter("@ServiceMode", normalizedServiceMode)]);
            if (existed is not null)
            {
                await transaction.CommitAsync();
                InvalidateCache();
                return existed;
            }

            var sessionId = await GetNextEntityIdAsync(connection, transaction, "dbo.ConsultationSessions", "Id", "session-");
            var sessionNumber = int.Parse(sessionId["session-".Length..]);
            var session = new ConsultationSession
            {
                Id = sessionId,
                SessionNo = $"TL{DateTime.UtcNow:yyyyMMdd}{sessionNumber:0000}",
                MemberId = memberId,
                ServiceMode = normalizedServiceMode,
                IntakeNotes = normalizedIntakeNotes,
                Status = "queued",
                QueuedAt = DateTime.UtcNow,
                LastMemberHeartbeatAt = DateTime.UtcNow,
                WaitDurationSeconds = 0,
                CallDurationSeconds = 0,
                RecordingStatus = "idle"
            };

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ConsultationSessions (
                    Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                    WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                )
                VALUES (
                    @Id, @SessionNo, @MemberId, @ConsultantId, @ServiceMode, @IntakeNotes, @Status, @QueuedAt, @LastMemberHeartbeatAt, @AcceptedAt, @EndedAt,
                    @WaitDurationSeconds, @CallDurationSeconds, @RecordingStatus, @PlanId, @PaymentId, @FulfillmentId
                )
                """, [
                Parameter("@Id", session.Id),
                Parameter("@SessionNo", session.SessionNo),
                Parameter("@MemberId", session.MemberId),
                Parameter("@ConsultantId", session.ConsultantId),
                Parameter("@ServiceMode", session.ServiceMode),
                Parameter("@IntakeNotes", session.IntakeNotes),
                Parameter("@Status", session.Status),
                Parameter("@QueuedAt", session.QueuedAt),
                Parameter("@LastMemberHeartbeatAt", session.LastMemberHeartbeatAt),
                Parameter("@AcceptedAt", session.AcceptedAt),
                Parameter("@EndedAt", session.EndedAt),
                Parameter("@WaitDurationSeconds", session.WaitDurationSeconds),
                Parameter("@CallDurationSeconds", session.CallDurationSeconds),
                Parameter("@RecordingStatus", session.RecordingStatus),
                Parameter("@PlanId", session.PlanId),
                Parameter("@PaymentId", session.PaymentId),
                Parameter("@FulfillmentId", session.FulfillmentId)
            ]);

            await InsertActionLogAsync(connection, transaction, "session.apply", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["memberId"] = memberId
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return session;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> GetSessionChatMessagesAsync(string sessionId, int page, int pageSize)
    {
        await EnsureTablesAsync();

        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize <= 0 ? 30 : pageSize, 1, 100);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var totalCount = 0;
        await using (var countCommand = connection.CreateCommand())
        {
            countCommand.CommandText = "SELECT COUNT(1) FROM dbo.SessionChatMessages WHERE SessionId = @SessionId";
            countCommand.Parameters.Add(Parameter("@SessionId", sessionId));
            totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync());
        }

        var messages = new List<SessionChatMessage>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SessionId, Seq, SenderRole, SenderId, MessageType, TextContent, PlanId, PaymentId, [Status], CreatedAt, ReadAt
                FROM dbo.SessionChatMessages
                WHERE SessionId = @SessionId
                ORDER BY Seq
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
                """;
            command.Parameters.Add(Parameter("@SessionId", sessionId));
            command.Parameters.Add(Parameter("@Offset", (normalizedPage - 1) * normalizedPageSize));
            command.Parameters.Add(Parameter("@PageSize", normalizedPageSize));

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                messages.Add(new SessionChatMessage
                {
                    Id = reader.GetString(0),
                    SessionId = reader.GetString(1),
                    Seq = reader.GetInt32(2),
                    SenderRole = reader.GetString(3),
                    SenderId = reader.GetString(4),
                    MessageType = reader.GetString(5),
                    TextContent = reader.GetString(6),
                    PlanId = reader.GetString(7),
                    PaymentId = reader.GetString(8),
                    Status = reader.GetString(9),
                    CreatedAt = reader.GetDateTime(10),
                    ReadAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11)
                });
            }
        }

        foreach (var message in messages)
        {
            message.Attachments = await LoadSessionChatAttachmentsAsync(connection, message.Id);
        }

        var totalPages = totalCount <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);
        return new
        {
            Items = messages,
            Pagination = new
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                TotalCount = totalCount,
                TotalPages = totalPages
            }
        };
    }

    public async Task<object> GetMemberOnlineChatMessagesAsync(string memberId, int page, int pageSize)
    {
        await EnsureTablesAsync();

        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize <= 0 ? 30 : pageSize, 1, 100);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var totalCount = 0;
        await using (var countCommand = connection.CreateCommand())
        {
            countCommand.CommandText = """
                SELECT COUNT(1)
                FROM dbo.SessionChatMessages AS m
                INNER JOIN dbo.ConsultationSessions AS s ON s.Id = m.SessionId
                WHERE s.MemberId = @MemberId AND s.ServiceMode = N'online_chat'
                """;
            countCommand.Parameters.Add(Parameter("@MemberId", memberId));
            totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync());
        }

        var messages = new List<SessionChatMessage>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT m.Id, m.SessionId, m.Seq, m.SenderRole, m.SenderId, m.MessageType, m.TextContent, m.PlanId, m.PaymentId, m.[Status], m.CreatedAt, m.ReadAt
                FROM dbo.SessionChatMessages AS m
                INNER JOIN dbo.ConsultationSessions AS s ON s.Id = m.SessionId
                WHERE s.MemberId = @MemberId AND s.ServiceMode = N'online_chat'
                ORDER BY m.CreatedAt, m.Id
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
                """;
            command.Parameters.Add(Parameter("@MemberId", memberId));
            command.Parameters.Add(Parameter("@Offset", (normalizedPage - 1) * normalizedPageSize));
            command.Parameters.Add(Parameter("@PageSize", normalizedPageSize));

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                messages.Add(new SessionChatMessage
                {
                    Id = reader.GetString(0),
                    SessionId = reader.GetString(1),
                    Seq = reader.GetInt32(2),
                    SenderRole = reader.GetString(3),
                    SenderId = reader.GetString(4),
                    MessageType = reader.GetString(5),
                    TextContent = reader.GetString(6),
                    PlanId = reader.GetString(7),
                    PaymentId = reader.GetString(8),
                    Status = reader.GetString(9),
                    CreatedAt = reader.GetDateTime(10),
                    ReadAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11)
                });
            }
        }

        foreach (var message in messages)
        {
            message.Attachments = await LoadSessionChatAttachmentsAsync(connection, message.Id);
        }

        var totalPages = totalCount <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);
        return new
        {
            Items = messages,
            Pagination = new
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                TotalCount = totalCount,
                TotalPages = totalPages
            }
        };
    }

    public async Task<SessionChatMessage> AddSessionChatMessageAsync(string sessionId, ChatMessageCreateRequest request)
    {
        await EnsureTablesAsync();

        var senderRole = EnsureRequiredDbText(request.SenderRole, 20, "发送方角色").ToLowerInvariant();
        var senderId = EnsureRequiredDbText(request.SenderId, 50, "发送方编号");
        var messageType = EnsureRequiredDbText(request.MessageType, 20, "消息类型").ToLowerInvariant();
        if (messageType is not ("text" or "voice" or "image" or "video" or "plan_card"))
        {
            throw new InvalidOperationException("消息类型仅支持文字、语音、图片、小视频或方案卡片。");
        }

        var textContent = EnsureDbText(request.TextContent, 1000, "聊天文字内容");
        var planId = EnsureDbText(request.PlanId, 50, "方案编号");
        var paymentId = EnsureDbText(request.PaymentId, 50, "支付单编号");
        var attachments = request.Attachments ?? [];
        if (messageType == "text" && string.IsNullOrWhiteSpace(textContent))
        {
            throw new InvalidOperationException("文字消息内容不能为空。");
        }

        if (messageType is "voice" or "image" or "video" && attachments.Count == 0)
        {
            throw new InvalidOperationException("媒体消息请先上传文件。");
        }

        if (messageType == "plan_card" && (string.IsNullOrWhiteSpace(planId) || string.IsNullOrWhiteSpace(paymentId)))
        {
            throw new InvalidOperationException("方案卡片必须关联方案和支付单。");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            var nextSeq = 1;
            await using (var seqCommand = connection.CreateCommand())
            {
                seqCommand.Transaction = transaction;
                seqCommand.CommandText = "SELECT ISNULL(MAX(Seq), 0) + 1 FROM dbo.SessionChatMessages WHERE SessionId = @SessionId";
                seqCommand.Parameters.Add(Parameter("@SessionId", session.Id));
                nextSeq = Convert.ToInt32(await seqCommand.ExecuteScalarAsync());
            }

            var message = new SessionChatMessage
            {
                Id = await GetNextEntityIdAsync(connection, transaction, "dbo.SessionChatMessages", "Id", "chat-"),
                SessionId = session.Id,
                Seq = nextSeq,
                SenderRole = senderRole,
                SenderId = senderId,
                MessageType = messageType,
                TextContent = textContent,
                PlanId = planId,
                PaymentId = paymentId,
                Status = "sent",
                CreatedAt = DateTime.UtcNow
            };

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SessionChatMessages (Id, SessionId, Seq, SenderRole, SenderId, MessageType, TextContent, PlanId, PaymentId, [Status], CreatedAt, ReadAt)
                VALUES (@Id, @SessionId, @Seq, @SenderRole, @SenderId, @MessageType, @TextContent, @PlanId, @PaymentId, @Status, @CreatedAt, @ReadAt)
                """, [
                Parameter("@Id", message.Id),
                Parameter("@SessionId", message.SessionId),
                Parameter("@Seq", message.Seq),
                Parameter("@SenderRole", message.SenderRole),
                Parameter("@SenderId", message.SenderId),
                Parameter("@MessageType", message.MessageType),
                Parameter("@TextContent", message.TextContent),
                Parameter("@PlanId", message.PlanId),
                Parameter("@PaymentId", message.PaymentId),
                Parameter("@Status", message.Status),
                Parameter("@CreatedAt", message.CreatedAt),
                Parameter("@ReadAt", message.ReadAt)
            ]);

            var normalizedAttachments = attachments
                .Select((attachment, index) => new SessionChatAttachment
                {
                    Type = EnsureRequiredDbText(attachment.Type, 20, "附件类型").ToLowerInvariant(),
                    StorageUrl = EnsureRequiredDbText(attachment.StorageUrl, 500, "附件地址"),
                    ThumbnailUrl = EnsureDbText(attachment.ThumbnailUrl, 500, "附件缩略图"),
                    DurationSeconds = attachment.DurationSeconds,
                    FileSizeBytes = attachment.FileSizeBytes,
                    SortOrder = attachment.SortOrder ?? index + 1
                })
                .ToList();

            foreach (var attachment in normalizedAttachments)
            {
                attachment.Id = await GetNextEntityIdAsync(connection, transaction, "dbo.SessionChatAttachments", "Id", "chat-attachment-");
                attachment.MessageId = message.Id;

                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.SessionChatAttachments (Id, MessageId, [Type], StorageUrl, ThumbnailUrl, DurationSeconds, FileSizeBytes, SortOrder)
                    VALUES (@Id, @MessageId, @Type, @StorageUrl, @ThumbnailUrl, @DurationSeconds, @FileSizeBytes, @SortOrder)
                    """, [
                    Parameter("@Id", attachment.Id),
                    Parameter("@MessageId", attachment.MessageId),
                    Parameter("@Type", attachment.Type),
                    Parameter("@StorageUrl", attachment.StorageUrl),
                    Parameter("@ThumbnailUrl", attachment.ThumbnailUrl),
                    Parameter("@DurationSeconds", attachment.DurationSeconds),
                    Parameter("@FileSizeBytes", attachment.FileSizeBytes),
                    Parameter("@SortOrder", attachment.SortOrder)
                ]);
            }

            message.Attachments = normalizedAttachments;
            await InsertActionLogAsync(connection, transaction, "chat.message", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["messageId"] = message.Id,
                ["messageType"] = message.MessageType,
                ["senderRole"] = message.SenderRole
            });

            await transaction.CommitAsync();
            return message;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<DateTime> MarkSessionChatReadAsync(string sessionId, string readerRole, string readerId)
    {
        await EnsureTablesAsync();
        var normalizedRole = EnsureRequiredDbText(readerRole, 20, "阅读方角色").ToLowerInvariant();
        var normalizedReaderId = EnsureRequiredDbText(readerId, 50, "阅读方编号");
        var readAt = DateTime.UtcNow;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, null, """
            UPDATE dbo.SessionChatMessages
            SET [Status] = CASE WHEN [Status] = 'sent' THEN 'read' ELSE [Status] END,
                ReadAt = COALESCE(ReadAt, @ReadAt)
            WHERE SessionId = @SessionId
              AND SenderRole <> @ReaderRole
            """, [
            Parameter("@ReadAt", readAt),
            Parameter("@SessionId", sessionId),
            Parameter("@ReaderRole", normalizedRole)
        ]);

        _ = normalizedReaderId;
        return readAt;
    }

    public async Task<ConsultationSession> AcceptSessionAsync(string sessionId, string consultantId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            var consultant = await QuerySingleConsultantByIdAsync(connection, transaction, consultantId)
                ?? throw new InvalidOperationException("顾问不存在。");

            session.ConsultantId = consultantId;
            session.AcceptedAt = DateTime.UtcNow;
            session.LastMemberHeartbeatAt = DateTime.UtcNow;
            session.WaitDurationSeconds = Math.Max(0, (int)Math.Floor((session.AcceptedAt.Value - session.QueuedAt).TotalSeconds));
            session.Status = "active";
            session.RecordingStatus = "recording";

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET ConsultantId = @ConsultantId,
                    AcceptedAt = @AcceptedAt,
                    LastMemberHeartbeatAt = @LastMemberHeartbeatAt,
                    WaitDurationSeconds = @WaitDurationSeconds,
                    [Status] = @Status,
                    RecordingStatus = @RecordingStatus
                WHERE Id = @Id
                """, [
                Parameter("@ConsultantId", session.ConsultantId),
                Parameter("@AcceptedAt", session.AcceptedAt),
                Parameter("@LastMemberHeartbeatAt", session.LastMemberHeartbeatAt),
                Parameter("@WaitDurationSeconds", session.WaitDurationSeconds),
                Parameter("@Status", session.Status),
                Parameter("@RecordingStatus", session.RecordingStatus),
                Parameter("@Id", session.Id)
            ]);

            consultant.Status = "busy";
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Consultants
                SET [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@Status", consultant.Status),
                Parameter("@Id", consultant.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "session.accept", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["consultantId"] = consultantId
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return session;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<ConsultationSession> EndSessionAsync(string sessionId, string consultantId, bool hasRecording)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            if (!string.Equals(session.ConsultantId, consultantId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前顾问无权结束该会话。");
            }

            session.EndedAt = DateTime.UtcNow;
            session.CallDurationSeconds = session.AcceptedAt.HasValue
                ? Math.Max(0, (int)Math.Floor((session.EndedAt.Value - session.AcceptedAt.Value).TotalSeconds))
                : 0;
            session.RecordingStatus = hasRecording ? "completed" : "pending_upload";

            if (session.Status == "active")
            {
                session.Status = session.PlanId is not null ? "plan_ready" : "completed";
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET EndedAt = @EndedAt,
                    CallDurationSeconds = @CallDurationSeconds,
                    RecordingStatus = @RecordingStatus,
                    [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@EndedAt", session.EndedAt),
                Parameter("@CallDurationSeconds", session.CallDurationSeconds),
                Parameter("@RecordingStatus", session.RecordingStatus),
                Parameter("@Status", session.Status),
                Parameter("@Id", session.Id)
            ]);

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Consultants
                SET [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@Status", "available"),
                Parameter("@Id", consultantId)
            ]);

            await InsertActionLogAsync(connection, transaction, "session.end", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["consultantId"] = consultantId,
                ["waitDurationSeconds"] = session.WaitDurationSeconds.ToString(),
                ["callDurationSeconds"] = session.CallDurationSeconds.ToString()
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return session;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<ConsultationSession> EndSessionByMemberAsync(string sessionId, string memberId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            if (!string.Equals(session.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会员无权结束该会话。");
            }

            if (session.Status is not ("queued" or "active"))
            {
                return session;
            }

            session.EndedAt = DateTime.UtcNow;
            session.CallDurationSeconds = session.AcceptedAt.HasValue
                ? Math.Max(0, (int)Math.Floor((session.EndedAt.Value - session.AcceptedAt.Value).TotalSeconds))
                : 0;
            session.RecordingStatus = session.AcceptedAt.HasValue ? "pending_upload" : "abandoned";
            session.Status = session.PlanId is not null ? "plan_ready" : "completed";

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET EndedAt = @EndedAt,
                    CallDurationSeconds = @CallDurationSeconds,
                    RecordingStatus = @RecordingStatus,
                    [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@EndedAt", session.EndedAt),
                Parameter("@CallDurationSeconds", session.CallDurationSeconds),
                Parameter("@RecordingStatus", session.RecordingStatus),
                Parameter("@Status", session.Status),
                Parameter("@Id", session.Id)
            ]);

            if (!string.IsNullOrWhiteSpace(session.ConsultantId))
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.Consultants
                    SET [Status] = @Status
                    WHERE Id = @Id
                    """, [
                    Parameter("@Status", "available"),
                    Parameter("@Id", session.ConsultantId)
                ]);
            }

            await InsertActionLogAsync(connection, transaction, "session.member_end", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["memberId"] = memberId,
                ["callDurationSeconds"] = session.CallDurationSeconds.ToString()
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return session;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> TouchQueuedSessionHeartbeatAsync(string sessionId, string memberId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        string? sessionMemberId = null;
        string? serviceMode = null;
        string? status = null;

        await using (var selectCommand = connection.CreateCommand())
        {
            selectCommand.CommandText = """
                SELECT MemberId, ServiceMode, [Status]
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """;
            selectCommand.Parameters.Add(Parameter("@SessionId", sessionId));

            await using var reader = await selectCommand.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                sessionMemberId = reader.GetString(0);
                serviceMode = reader.GetString(1);
                status = reader.GetString(2);
            }
        }

        if (!string.Equals(serviceMode, "live_video", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(memberId) &&
            !string.Equals(sessionMemberId, memberId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        await using var updateCommand = connection.CreateCommand();
        updateCommand.CommandText = """
            UPDATE dbo.ConsultationSessions
            SET LastMemberHeartbeatAt = @HeartbeatAt
            WHERE Id = @SessionId
            """;
        updateCommand.Parameters.Add(Parameter("@HeartbeatAt", DateTime.UtcNow));
        updateCommand.Parameters.Add(Parameter("@SessionId", sessionId));

        var affected = await updateCommand.ExecuteNonQueryAsync();
        return affected > 0;
    }

    public async Task<List<ExpiredQueuedSessionInfo>> ExpireStaleQueuedSessionsAsync(int heartbeatTimeoutSeconds)
    {
        if (heartbeatTimeoutSeconds <= 0)
        {
            return [];
        }

        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var expireBefore = DateTime.UtcNow.AddSeconds(-heartbeatTimeoutSeconds);
            var staleSessions = new List<ExpiredQueuedSessionInfo>();

            await using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = transaction;
                selectCommand.CommandText = """
                    SELECT Id, MemberId
                    FROM dbo.ConsultationSessions
                    WHERE ServiceMode = 'live_video'
                      AND [Status] = 'queued'
                      AND ISNULL(LastMemberHeartbeatAt, QueuedAt) < @ExpireBefore
                    """;
                selectCommand.Parameters.Add(Parameter("@ExpireBefore", expireBefore));

                await using var reader = await selectCommand.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    staleSessions.Add(new ExpiredQueuedSessionInfo
                    {
                        SessionId = reader.GetString(0),
                        MemberId = reader.GetString(1)
                    });
                }
            }

            if (staleSessions.Count == 0)
            {
                await transaction.CommitAsync();
                return [];
            }

            foreach (var staleSession in staleSessions)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.ConsultationSessions
                    SET [Status] = 'completed',
                        EndedAt = COALESCE(EndedAt, @EndedAt),
                        RecordingStatus = CASE WHEN RecordingStatus = 'idle' THEN 'abandoned' ELSE RecordingStatus END
                    WHERE Id = @SessionId
                    """, [
                    Parameter("@EndedAt", DateTime.UtcNow),
                    Parameter("@SessionId", staleSession.SessionId)
                ]);

                await InsertActionLogAsync(connection, transaction, "session.expire", new Dictionary<string, string>
                {
                    ["sessionId"] = staleSession.SessionId,
                    ["memberId"] = staleSession.MemberId
                });
            }

            await transaction.CommitAsync();
            InvalidateCache();
            return staleSessions;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<DiagnosisRecord> SaveDiagnosisDirectAsync(string sessionId, DiagnosisRequest request)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            if (!await HasValidCategoryPathAsync(connection, transaction, request.PrimaryCategoryId, request.SecondaryCategoryId))
            {
                throw new InvalidOperationException("调理分类选择无效");
            }

            var existing = await QuerySingleDiagnosisAsync(connection, transaction, """
                SELECT Id, SessionId, PrimaryCategoryId, SecondaryCategoryId, ExtraSymptoms, OtherIssues, ConsultantNotes, UpdatedAt
                FROM dbo.DiagnosisRecords
                WHERE SessionId = @SessionId
                """, [Parameter("@SessionId", session.Id)]);

            var diagnosis = new DiagnosisRecord
            {
                Id = existing?.Id ?? await GetNextEntityIdAsync(connection, transaction, "dbo.DiagnosisRecords", "Id", "diagnosis-"),
                SessionId = session.Id,
                PrimaryCategoryId = request.PrimaryCategoryId,
                SecondaryCategoryId = request.SecondaryCategoryId,
                ExtraSymptoms = EnsureDbText(request.ExtraSymptoms, 1000, "附加症状"),
                OtherIssues = EnsureDbText(request.OtherIssues, 1000, "其他问题"),
                ConsultantNotes = EnsureDbText(request.ConsultantNotes, 1000, "顾问备注"),
                UpdatedAt = DateTime.UtcNow,
                SubmittedSymptoms = request.SubmittedSymptoms?
                    .Select(item => new SubmittedSymptomRecord
                    {
                        Id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString("N")[..18] : item.Id,
                        PrimaryCategoryId = item.PrimaryCategoryId,
                        PrimaryName = EnsureDbText(item.PrimaryName, 60, "调理大类名称"),
                        SecondaryCategoryId = item.SecondaryCategoryId,
                        SecondaryName = EnsureDbText(item.SecondaryName, 60, "二级分类名称"),
                        Symptoms = item.Symptoms?
                            .Where(symptom => !string.IsNullOrWhiteSpace(symptom))
                            .Select(symptom => EnsureDbText(symptom, 60, "症状名称"))
                            .Distinct()
                            .ToList() ?? [],
                        SubmittedAt = EnsureDbText(item.SubmittedAt ?? DateTime.Now.ToString("HH:mm:ss"), 32, "提交时间")
                    })
                    .ToList() ?? []
            };

            if (existing is null)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.DiagnosisRecords (
                        Id, SessionId, PrimaryCategoryId, SecondaryCategoryId, ExtraSymptoms, OtherIssues, ConsultantNotes, UpdatedAt
                    )
                    VALUES (
                        @Id, @SessionId, @PrimaryCategoryId, @SecondaryCategoryId, @ExtraSymptoms, @OtherIssues, @ConsultantNotes, @UpdatedAt
                    )
                    """, [
                    Parameter("@Id", diagnosis.Id),
                    Parameter("@SessionId", diagnosis.SessionId),
                    Parameter("@PrimaryCategoryId", diagnosis.PrimaryCategoryId),
                    Parameter("@SecondaryCategoryId", diagnosis.SecondaryCategoryId),
                    Parameter("@ExtraSymptoms", diagnosis.ExtraSymptoms),
                    Parameter("@OtherIssues", diagnosis.OtherIssues),
                    Parameter("@ConsultantNotes", diagnosis.ConsultantNotes),
                    Parameter("@UpdatedAt", diagnosis.UpdatedAt)
                ]);
            }
            else
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.DiagnosisRecords
                    SET PrimaryCategoryId = @PrimaryCategoryId,
                        SecondaryCategoryId = @SecondaryCategoryId,
                        ExtraSymptoms = @ExtraSymptoms,
                        OtherIssues = @OtherIssues,
                        ConsultantNotes = @ConsultantNotes,
                        UpdatedAt = @UpdatedAt
                    WHERE Id = @Id
                    """, [
                    Parameter("@PrimaryCategoryId", diagnosis.PrimaryCategoryId),
                    Parameter("@SecondaryCategoryId", diagnosis.SecondaryCategoryId),
                    Parameter("@ExtraSymptoms", diagnosis.ExtraSymptoms),
                    Parameter("@OtherIssues", diagnosis.OtherIssues),
                    Parameter("@ConsultantNotes", diagnosis.ConsultantNotes),
                    Parameter("@UpdatedAt", diagnosis.UpdatedAt),
                    Parameter("@Id", diagnosis.Id)
                ]);

                await ExecuteAsync(connection, transaction, """
                    DELETE FROM dbo.SubmittedSymptomRecordItems
                    WHERE SubmittedSymptomRecordId IN (
                        SELECT Id FROM dbo.SubmittedSymptomRecords WHERE DiagnosisId = @DiagnosisId
                    )
                    """, [Parameter("@DiagnosisId", diagnosis.Id)]);

                await ExecuteAsync(connection, transaction, """
                    DELETE FROM dbo.SubmittedSymptomRecords
                    WHERE DiagnosisId = @DiagnosisId
                    """, [Parameter("@DiagnosisId", diagnosis.Id)]);
            }

            foreach (var submitted in diagnosis.SubmittedSymptoms)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.SubmittedSymptomRecords (
                        Id, DiagnosisId, PrimaryCategoryId, PrimaryName, SecondaryCategoryId, SecondaryName, SubmittedAt
                    )
                    VALUES (
                        @Id, @DiagnosisId, @PrimaryCategoryId, @PrimaryName, @SecondaryCategoryId, @SecondaryName, @SubmittedAt
                    )
                    """, [
                    Parameter("@Id", submitted.Id),
                    Parameter("@DiagnosisId", diagnosis.Id),
                    Parameter("@PrimaryCategoryId", submitted.PrimaryCategoryId),
                    Parameter("@PrimaryName", submitted.PrimaryName),
                    Parameter("@SecondaryCategoryId", submitted.SecondaryCategoryId),
                    Parameter("@SecondaryName", submitted.SecondaryName),
                    Parameter("@SubmittedAt", submitted.SubmittedAt)
                ]);

                foreach (var symptom in submitted.Symptoms)
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.SubmittedSymptomRecordItems (SubmittedSymptomRecordId, Symptom)
                        VALUES (@SubmittedSymptomRecordId, @Symptom)
                        """, [
                        Parameter("@SubmittedSymptomRecordId", submitted.Id),
                        Parameter("@Symptom", symptom)
                    ]);
                }
            }

            await InsertActionLogAsync(connection, transaction, "diagnosis.save", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["diagnosisId"] = diagnosis.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return diagnosis;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<(TherapyPlan Plan, PaymentOrder Payment)> SubmitPlanDirectAsync(string sessionId, PlanRequest request)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var session = await QuerySingleSessionAsync(connection, transaction, """
                SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                       WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                FROM dbo.ConsultationSessions
                WHERE Id = @SessionId
                """, [Parameter("@SessionId", sessionId)]) ?? throw new KeyNotFoundException();

            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", session.MemberId)]) ?? throw new InvalidOperationException("会员不存在。");

            var discountMap = await LoadLevelDiscountMapAsync(connection, transaction, member.LevelKey);

            if (request.PlanItems.Count == 0)
            {
                throw new InvalidOperationException("请至少选择一个推荐商品。");
            }

            if (request.Days <= 0)
            {
                throw new InvalidOperationException("服用天数必须大于0");
            }

            decimal teaDailyPrice = 0m;
            var items = new List<PlanItem>();

            foreach (var requestItem in request.PlanItems)
            {
                var product = await QuerySingleProductAsync(connection, transaction, requestItem.ProductId)
                    ?? throw new InvalidOperationException($"商品不存在：{requestItem.ProductId}");

                var quantity = Math.Max(1, requestItem.Quantity);
                var isTeaDrink = product.Sku.StartsWith("TY", StringComparison.OrdinalIgnoreCase)
                    || product.Line.Contains("鑼堕ギ", StringComparison.OrdinalIgnoreCase);
                var itemDays = isTeaDrink ? Math.Max(1, requestItem.Days ?? request.Days) : 0;
                var categoryKey = ResolveProductCategoryKey(product.Line);
                var discountRate = discountMap.TryGetValue(categoryKey, out var configuredRate)
                    ? configuredRate
                    : 100m;
                var originalUnitPrice = decimal.Round(product.Price, 2);
                var effectiveUnitPrice = decimal.Round(product.Price * discountRate / 100m, 2);
                var originalSubtotal = isTeaDrink
                    ? decimal.Round(originalUnitPrice * quantity * itemDays, 2)
                    : decimal.Round(originalUnitPrice * quantity, 2);
                var subtotal = isTeaDrink
                    ? decimal.Round(effectiveUnitPrice * quantity * itemDays, 2)
                    : decimal.Round(effectiveUnitPrice * quantity, 2);
                var itemDiscountAmount = decimal.Round(originalSubtotal - subtotal, 2);

                if (isTeaDrink)
                {
                    teaDailyPrice += decimal.Round(effectiveUnitPrice * quantity, 2);
                }

                items.Add(new PlanItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Sku = product.Sku,
                    Line = product.Line,
                    ProductRole = product.ExtraSymptomIds.Count > 0 ? "addon" : "primary",
                    OriginalUnitPrice = originalUnitPrice,
                    UnitPrice = effectiveUnitPrice,
                    DiscountRate = discountRate,
                    Quantity = quantity,
                    Days = itemDays,
                    DiscountAmount = itemDiscountAmount,
                    Subtotal = subtotal
                });
            }

            var existingPlan = await QuerySinglePlanAsync(connection, transaction, """
                SELECT Id, SessionId, DailyPrice, Days, TotalPrice, Precautions, PaymentDeadline, CreatedAt, UpdatedAt
                FROM dbo.TherapyPlans
                WHERE SessionId = @SessionId
                """, [Parameter("@SessionId", session.Id)]);

            var plan = new TherapyPlan
            {
                Id = existingPlan?.Id ?? await GetNextEntityIdAsync(connection, transaction, "dbo.TherapyPlans", "Id", "plan-"),
                SessionId = session.Id,
                PlanItems = items,
                Days = request.Days,
                TotalPrice = decimal.Round(items.Sum(item => item.Subtotal), 2),
                DailyPrice = teaDailyPrice > 0
                    ? decimal.Round(teaDailyPrice, 2)
                    : decimal.Round(items.Sum(item => item.Subtotal) / request.Days, 2),
                Precautions = EnsureDbText(request.Precautions, 1000, "方案注意事项"),
                PaymentDeadline = request.PaymentDeadline ?? DateTime.UtcNow.AddHours(1),
                CreatedAt = existingPlan?.CreatedAt ?? DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            if (existingPlan is null)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.TherapyPlans (
                        Id, SessionId, DailyPrice, Days, TotalPrice, Precautions, PaymentDeadline, CreatedAt, UpdatedAt
                    )
                    VALUES (
                        @Id, @SessionId, @DailyPrice, @Days, @TotalPrice, @Precautions, @PaymentDeadline, @CreatedAt, @UpdatedAt
                    )
                    """, [
                    Parameter("@Id", plan.Id),
                    Parameter("@SessionId", plan.SessionId),
                    Parameter("@DailyPrice", plan.DailyPrice),
                    Parameter("@Days", plan.Days),
                    Parameter("@TotalPrice", plan.TotalPrice),
                    Parameter("@Precautions", plan.Precautions),
                    Parameter("@PaymentDeadline", plan.PaymentDeadline),
                    Parameter("@CreatedAt", plan.CreatedAt),
                    Parameter("@UpdatedAt", plan.UpdatedAt)
                ]);
            }
            else
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.TherapyPlans
                    SET DailyPrice = @DailyPrice,
                        Days = @Days,
                        TotalPrice = @TotalPrice,
                        Precautions = @Precautions,
                        PaymentDeadline = @PaymentDeadline,
                        UpdatedAt = @UpdatedAt
                    WHERE Id = @Id
                    """, [
                    Parameter("@DailyPrice", plan.DailyPrice),
                    Parameter("@Days", plan.Days),
                    Parameter("@TotalPrice", plan.TotalPrice),
                    Parameter("@Precautions", plan.Precautions),
                    Parameter("@PaymentDeadline", plan.PaymentDeadline),
                    Parameter("@UpdatedAt", plan.UpdatedAt),
                    Parameter("@Id", plan.Id)
                ]);

                await ExecuteAsync(connection, transaction, "DELETE FROM dbo.PlanItems WHERE PlanId = @PlanId", [Parameter("@PlanId", plan.Id)]);
            }

                foreach (var item in items)
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.PlanItems (
                        PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate, Quantity, Days, DiscountAmount, Subtotal
                        )
                        VALUES (
                        @PlanId, @ProductId, @ProductName, @Sku, @Line, @ProductRole, @OriginalUnitPrice, @UnitPrice, @DiscountRate, @Quantity, @Days, @DiscountAmount, @Subtotal
                        )
                        """, [
                        Parameter("@PlanId", plan.Id),
                        Parameter("@ProductId", item.ProductId),
                        Parameter("@ProductName", item.ProductName),
                        Parameter("@Sku", item.Sku),
                        Parameter("@Line", item.Line),
                        Parameter("@ProductRole", item.ProductRole),
                        Parameter("@OriginalUnitPrice", item.OriginalUnitPrice),
                        Parameter("@UnitPrice", item.UnitPrice),
                        Parameter("@DiscountRate", item.DiscountRate),
                        Parameter("@Quantity", item.Quantity),
                        Parameter("@Days", item.Days),
                        Parameter("@DiscountAmount", item.DiscountAmount),
                        Parameter("@Subtotal", item.Subtotal)
                    ]);
                }

            var existingPayment = await QuerySinglePaymentAsync(connection, transaction, """
                SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                       PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                       RefundReason,
                       [Status], CreatedAt, PaidAt
                FROM dbo.PaymentOrders
                WHERE SessionId = @SessionId
                """, [Parameter("@SessionId", session.Id)]);

            var originalAmount = decimal.Round(items.Sum(item => item.Subtotal + item.DiscountAmount), 2);
            var discountAmount = decimal.Round(items.Sum(item => item.DiscountAmount), 2);
            var payableAmount = plan.TotalPrice;
            var actualAmount = decimal.Round(request.ActualTotalPrice ?? payableAmount, 2);
            if (actualAmount <= 0)
            {
                throw new InvalidOperationException("实际支付价格必须大于0。");
            }
            var adjustmentAmount = decimal.Round(actualAmount - payableAmount, 2);
            var memberLevel = await LoadMembershipLevelSnapshotAsync(connection, transaction, member.LevelKey);

            var payment = new PaymentOrder
            {
                Id = existingPayment?.Id ?? await GetNextEntityIdAsync(connection, transaction, "dbo.PaymentOrders", "Id", "payment-"),
                SessionId = session.Id,
                MemberId = session.MemberId,
                PlanId = plan.Id,
                PayableAmount = payableAmount,
                Amount = actualAmount,
                AdjustmentAmount = adjustmentAmount,
                OriginalAmount = originalAmount,
                DiscountAmount = discountAmount,
                MemberLevelKey = memberLevel.Key,
                MemberLevelLabel = memberLevel.Label,
                MemberPromotionRole = member.PromotionRole,
                MemberPromotionRoleLabel = ResolvePromotionRoleLabel(member.PromotionRole),
                ProvinceCode = member.ProvinceCode ?? string.Empty,
                ProvinceName = member.ProvinceName ?? string.Empty,
                CityCode = member.CityCode ?? string.Empty,
                CityName = member.CityName ?? string.Empty,
                DistrictCode = member.DistrictCode ?? string.Empty,
                DistrictName = member.DistrictName ?? string.Empty,
                ReferrerMemberId = member.ReferrerMemberId ?? string.Empty,
                CityAgentMemberId = member.CityAgentMemberId ?? string.Empty,
                LevelOneCommissionAmount = existingPayment?.LevelOneCommissionAmount ?? 0m,
                LevelTwoCommissionAmount = existingPayment?.LevelTwoCommissionAmount ?? 0m,
                PointsReward = existingPayment?.PointsReward ?? 0,
                PromotionSettlementStatus = existingPayment?.PromotionSettlementStatus ?? "none",
                WalletUsedAmount = existingPayment?.WalletUsedAmount ?? 0m,
                ExternalPayAmount = existingPayment?.ExternalPayAmount ?? actualAmount,
                WalletPaymentSelected = existingPayment?.WalletPaymentSelected ?? false,
                PaymentChannel = existingPayment?.Status == "paid" ? existingPayment.PaymentChannel : string.Empty,
                WechatOutTradeNo = existingPayment?.Status == "paid" ? existingPayment.WechatOutTradeNo : string.Empty,
                WechatPrepayId = existingPayment?.Status == "paid" ? existingPayment.WechatPrepayId : string.Empty,
                WechatTransactionId = existingPayment?.Status == "paid" ? existingPayment.WechatTransactionId : string.Empty,
                WechatPayStatus = existingPayment?.Status == "paid" ? existingPayment.WechatPayStatus : string.Empty,
                WechatPaidAt = existingPayment?.Status == "paid" ? existingPayment.WechatPaidAt : null,
                Status = existingPayment?.Status == "paid" ? "paid" : "pending",
                CreatedAt = existingPayment?.CreatedAt ?? DateTime.UtcNow,
                PaidAt = existingPayment?.PaidAt
            };

            if (existingPayment is null)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.PaymentOrders (
                        Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                        MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                        LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                        WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                        PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                        [Status], CreatedAt, PaidAt
                    )
                    VALUES (
                        @Id, @SessionId, @MemberId, @PlanId, @PayableAmount, @Amount, @AdjustmentAmount, @OriginalAmount, @DiscountAmount, @MemberLevelKey, @MemberLevelLabel,
                        @MemberPromotionRole, @MemberPromotionRoleLabel, @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @ReferrerMemberId, @CityAgentMemberId,
                        @LevelOneCommissionAmount, @LevelTwoCommissionAmount, @PointsReward, @PromotionSettlementStatus,
                        @WalletUsedAmount, @ExternalPayAmount, @WalletPaymentSelected,
                        @PaymentChannel, @WechatOutTradeNo, @WechatPrepayId, @WechatTransactionId, @WechatPayStatus, @WechatPaidAt,
                        @Status, @CreatedAt, @PaidAt
                    )
                    """, [
                    Parameter("@Id", payment.Id),
                    Parameter("@SessionId", payment.SessionId),
                    Parameter("@MemberId", payment.MemberId),
                    Parameter("@PlanId", payment.PlanId),
                    Parameter("@PayableAmount", payment.PayableAmount),
                    Parameter("@Amount", payment.Amount),
                    Parameter("@AdjustmentAmount", payment.AdjustmentAmount),
                    Parameter("@OriginalAmount", payment.OriginalAmount),
                    Parameter("@DiscountAmount", payment.DiscountAmount),
                    Parameter("@MemberLevelKey", payment.MemberLevelKey),
                    Parameter("@MemberLevelLabel", payment.MemberLevelLabel),
                    Parameter("@MemberPromotionRole", payment.MemberPromotionRole),
                    Parameter("@MemberPromotionRoleLabel", payment.MemberPromotionRoleLabel),
                    Parameter("@ProvinceCode", payment.ProvinceCode),
                    Parameter("@ProvinceName", payment.ProvinceName),
                    Parameter("@CityCode", payment.CityCode),
                    Parameter("@CityName", payment.CityName),
                    Parameter("@DistrictCode", payment.DistrictCode),
                    Parameter("@DistrictName", payment.DistrictName),
                    Parameter("@ReferrerMemberId", payment.ReferrerMemberId),
                    Parameter("@CityAgentMemberId", payment.CityAgentMemberId),
                    Parameter("@LevelOneCommissionAmount", payment.LevelOneCommissionAmount),
                    Parameter("@LevelTwoCommissionAmount", payment.LevelTwoCommissionAmount),
                    Parameter("@PointsReward", payment.PointsReward),
                    Parameter("@PromotionSettlementStatus", payment.PromotionSettlementStatus),
                    Parameter("@WalletUsedAmount", payment.WalletUsedAmount),
                    Parameter("@ExternalPayAmount", payment.ExternalPayAmount),
                    Parameter("@WalletPaymentSelected", payment.WalletPaymentSelected),
                    Parameter("@PaymentChannel", payment.PaymentChannel),
                    Parameter("@WechatOutTradeNo", payment.WechatOutTradeNo),
                    Parameter("@WechatPrepayId", payment.WechatPrepayId),
                    Parameter("@WechatTransactionId", payment.WechatTransactionId),
                    Parameter("@WechatPayStatus", payment.WechatPayStatus),
                    Parameter("@WechatPaidAt", payment.WechatPaidAt),
                    Parameter("@Status", payment.Status),
                    Parameter("@CreatedAt", payment.CreatedAt),
                    Parameter("@PaidAt", payment.PaidAt)
                ]);
            }
            else
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.PaymentOrders
                    SET PlanId = @PlanId,
                        PayableAmount = @PayableAmount,
                        Amount = @Amount,
                        AdjustmentAmount = @AdjustmentAmount,
                        OriginalAmount = @OriginalAmount,
                        DiscountAmount = @DiscountAmount,
                        MemberLevelKey = @MemberLevelKey,
                        MemberLevelLabel = @MemberLevelLabel,
                        MemberPromotionRole = @MemberPromotionRole,
                        MemberPromotionRoleLabel = @MemberPromotionRoleLabel,
                        ProvinceCode = @ProvinceCode,
                        ProvinceName = @ProvinceName,
                        CityCode = @CityCode,
                        CityName = @CityName,
                        DistrictCode = @DistrictCode,
                        DistrictName = @DistrictName,
                        ReferrerMemberId = @ReferrerMemberId,
                        CityAgentMemberId = @CityAgentMemberId,
                        LevelOneCommissionAmount = @LevelOneCommissionAmount,
                        LevelTwoCommissionAmount = @LevelTwoCommissionAmount,
                        PointsReward = @PointsReward,
                        PromotionSettlementStatus = @PromotionSettlementStatus,
                        WalletUsedAmount = @WalletUsedAmount,
                        ExternalPayAmount = @ExternalPayAmount,
                        WalletPaymentSelected = @WalletPaymentSelected,
                        PaymentChannel = @PaymentChannel,
                        WechatOutTradeNo = @WechatOutTradeNo,
                        WechatPrepayId = @WechatPrepayId,
                        WechatTransactionId = @WechatTransactionId,
                        WechatPayStatus = @WechatPayStatus,
                        WechatPaidAt = @WechatPaidAt,
                        [Status] = @Status,
                        PaidAt = @PaidAt
                    WHERE Id = @Id
                    """, [
                    Parameter("@PlanId", payment.PlanId),
                    Parameter("@PayableAmount", payment.PayableAmount),
                    Parameter("@Amount", payment.Amount),
                    Parameter("@AdjustmentAmount", payment.AdjustmentAmount),
                    Parameter("@OriginalAmount", payment.OriginalAmount),
                    Parameter("@DiscountAmount", payment.DiscountAmount),
                    Parameter("@MemberLevelKey", payment.MemberLevelKey),
                    Parameter("@MemberLevelLabel", payment.MemberLevelLabel),
                    Parameter("@MemberPromotionRole", payment.MemberPromotionRole),
                    Parameter("@MemberPromotionRoleLabel", payment.MemberPromotionRoleLabel),
                    Parameter("@ProvinceCode", payment.ProvinceCode),
                    Parameter("@ProvinceName", payment.ProvinceName),
                    Parameter("@CityCode", payment.CityCode),
                    Parameter("@CityName", payment.CityName),
                    Parameter("@DistrictCode", payment.DistrictCode),
                    Parameter("@DistrictName", payment.DistrictName),
                    Parameter("@ReferrerMemberId", payment.ReferrerMemberId),
                    Parameter("@CityAgentMemberId", payment.CityAgentMemberId),
                    Parameter("@LevelOneCommissionAmount", payment.LevelOneCommissionAmount),
                    Parameter("@LevelTwoCommissionAmount", payment.LevelTwoCommissionAmount),
                    Parameter("@PointsReward", payment.PointsReward),
                    Parameter("@PromotionSettlementStatus", payment.PromotionSettlementStatus),
                    Parameter("@WalletUsedAmount", payment.WalletUsedAmount),
                    Parameter("@ExternalPayAmount", payment.ExternalPayAmount),
                    Parameter("@WalletPaymentSelected", payment.WalletPaymentSelected),
                    Parameter("@PaymentChannel", payment.PaymentChannel),
                    Parameter("@WechatOutTradeNo", payment.WechatOutTradeNo),
                    Parameter("@WechatPrepayId", payment.WechatPrepayId),
                    Parameter("@WechatTransactionId", payment.WechatTransactionId),
                    Parameter("@WechatPayStatus", payment.WechatPayStatus),
                    Parameter("@WechatPaidAt", payment.WechatPaidAt),
                    Parameter("@Status", payment.Status),
                    Parameter("@PaidAt", payment.PaidAt),
                    Parameter("@Id", payment.Id)
                ]);
            }

            session.PlanId = plan.Id;
            session.PaymentId = payment.Id;
            if (session.Status == "completed")
            {
                session.Status = "plan_ready";
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET PlanId = @PlanId,
                    PaymentId = @PaymentId,
                    [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@PlanId", session.PlanId),
                Parameter("@PaymentId", session.PaymentId),
                Parameter("@Status", session.Status),
                Parameter("@Id", session.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "plan.submit", new Dictionary<string, string>
            {
                ["sessionId"] = session.Id,
                ["planId"] = plan.Id,
                ["paymentId"] = payment.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return (plan, payment);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<(PaymentOrder Payment, FulfillmentOrder Fulfillment)> PayDirectAsync(string paymentId, string memberId, bool useWalletBalance)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var now = DateTime.UtcNow;
            var payment = await QuerySinglePaymentAsync(connection, transaction, """
                SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                       PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                       RefundReason,
                       [Status], CreatedAt, PaidAt
                FROM dbo.PaymentOrders
                WHERE Id = @PaymentId
                """, [Parameter("@PaymentId", paymentId)]) ?? throw new KeyNotFoundException();

            if (payment.MemberId != memberId)
            {
                throw new InvalidOperationException("当前会员无法支付该订单。");
            }

            if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                var paidFulfillment = await QuerySingleFulfillmentAsync(connection, transaction, """
                    SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                           MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                           LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                           WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected, RefundReason,
                           [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                    FROM dbo.FulfillmentOrders
                    WHERE PaymentId = @PaymentId
                    """, [Parameter("@PaymentId", payment.Id)]) ?? throw new InvalidOperationException("订单已支付，但未找到履约单。");

                await transaction.CommitAsync();
                return (payment, paidFulfillment);
            }

            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", payment.MemberId)]) ?? throw new InvalidOperationException("会员不存在。");
            var settings = await LoadPromotionSettingsAsync(connection, transaction);
            var availableAt = DateTime.UtcNow.AddDays(Math.Max(0, settings.SettlementDelayDays));
            var referrer = string.IsNullOrWhiteSpace(member.ReferrerMemberId)
                ? null
                : await QuerySingleMemberAsync(connection, transaction, """
                    SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                    FROM dbo.Members
                    WHERE Id = @MemberId
                    """, [Parameter("@MemberId", member.ReferrerMemberId)]);
            var cityAgent = string.IsNullOrWhiteSpace(member.CityAgentMemberId)
                ? null
                : await QuerySingleMemberAsync(connection, transaction, """
                    SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                    FROM dbo.Members
                    WHERE Id = @MemberId
                    """, [Parameter("@MemberId", member.CityAgentMemberId)]);

            var levelOneCommissionAmount = 0m;
            var levelTwoCommissionAmount = 0m;
            var pointsReward = 0;
            var promotionSettlementStatus = "none";
            var walletUsedAmount = 0m;
            var externalPayAmount = payment.Amount;

            if (useWalletBalance)
            {
                var walletAccount = await GetOrCreateWalletAccountAsync(connection, transaction, memberId, now);
                if (payment.WalletPaymentSelected && (payment.WalletUsedAmount > 0 || payment.ExternalPayAmount > 0))
                {
                    walletUsedAmount = decimal.Round(Math.Min(payment.WalletUsedAmount, payment.Amount), 2);
                    externalPayAmount = decimal.Round(Math.Max(0m, payment.Amount - walletUsedAmount), 2);
                }
                else
                {
                    walletUsedAmount = decimal.Round(Math.Min(walletAccount.AvailableBalance, payment.Amount), 2);
                    externalPayAmount = decimal.Round(Math.Max(0m, payment.Amount - walletUsedAmount), 2);
                }

                if (walletUsedAmount > 0)
                {
                    if (walletAccount.AvailableBalance < walletUsedAmount)
                    {
                        throw new InvalidOperationException("钱包余额不足，无法完成支付。");
                    }

                    walletAccount.AvailableBalance = decimal.Round(walletAccount.AvailableBalance - walletUsedAmount, 2);
                    walletAccount.TotalOutAmount = decimal.Round(walletAccount.TotalOutAmount + walletUsedAmount, 2);
                    walletAccount.UpdatedAt = now;

                    await ExecuteAsync(connection, transaction, """
                        UPDATE dbo.WalletAccounts
                        SET AvailableBalance = @AvailableBalance,
                            TotalOutAmount = @TotalOutAmount,
                            UpdatedAt = @UpdatedAt
                        WHERE Id = @Id
                        """, [
                        Parameter("@AvailableBalance", walletAccount.AvailableBalance),
                        Parameter("@TotalOutAmount", walletAccount.TotalOutAmount),
                        Parameter("@UpdatedAt", walletAccount.UpdatedAt),
                        Parameter("@Id", walletAccount.Id)
                    ]);

                    await AppendWalletTransactionAsync(
                        connection,
                        transaction,
                        walletAccount,
                        "order_payment_out",
                        walletUsedAmount,
                        "out",
                        "payment_order",
                        payment.Id,
                        "订单支付使用钱包余额",
                        now);
                }
            }

            payment.Status = "paid";
            payment.PaidAt = now;
            payment.MemberPromotionRole = member.PromotionRole;
            payment.MemberPromotionRoleLabel = ResolvePromotionRoleLabel(member.PromotionRole);
            payment.CityName = member.CityName ?? string.Empty;
            payment.ReferrerMemberId = member.ReferrerMemberId ?? string.Empty;
            payment.CityAgentMemberId = member.CityAgentMemberId ?? string.Empty;
            payment.WalletUsedAmount = walletUsedAmount;
            payment.ExternalPayAmount = externalPayAmount;
            payment.WalletPaymentSelected = useWalletBalance;
            payment.PaymentChannel = string.IsNullOrWhiteSpace(payment.PaymentChannel) ? "mock" : payment.PaymentChannel;

            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.CommissionRecords WHERE PaymentId = @PaymentId", [Parameter("@PaymentId", payment.Id)]);
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.PointRecords WHERE PaymentId = @PaymentId", [Parameter("@PaymentId", payment.Id)]);

            if (referrer is not null)
            {
                if (IsCommissionRole(referrer.PromotionRole))
                {
                    levelOneCommissionAmount = decimal.Round(payment.Amount * settings.PromoterCommissionRate / 100m, 2);
                    if (levelOneCommissionAmount > 0)
                    {
                        promotionSettlementStatus = "frozen";
                        await ExecuteAsync(connection, transaction, """
                            INSERT INTO dbo.CommissionRecords (
                                Id, PaymentId, FulfillmentId, SessionId, SourceMemberId, BeneficiaryMemberId, [Level], BeneficiaryRole,
                                ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName,
                                Amount, [Status], CreatedAt, AvailableAt, SettledAt, SettlementId
                            )
                            VALUES (
                                @Id, @PaymentId, @FulfillmentId, @SessionId, @SourceMemberId, @BeneficiaryMemberId, @Level, @BeneficiaryRole,
                                @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName,
                                @Amount, @Status, @CreatedAt, @AvailableAt, @SettledAt, @SettlementId
                            )
                            """, [
                            Parameter("@Id", await GetNextEntityIdAsync(connection, transaction, "dbo.CommissionRecords", "Id", "commission-")),
                            Parameter("@PaymentId", payment.Id),
                            Parameter("@FulfillmentId", string.Empty),
                            Parameter("@SessionId", payment.SessionId),
                            Parameter("@SourceMemberId", payment.MemberId),
                            Parameter("@BeneficiaryMemberId", referrer.Id),
                            Parameter("@Level", 1),
                            Parameter("@BeneficiaryRole", referrer.PromotionRole),
                            Parameter("@ProvinceCode", member.ProvinceCode ?? string.Empty),
                            Parameter("@ProvinceName", member.ProvinceName ?? string.Empty),
                            Parameter("@CityCode", member.CityCode ?? string.Empty),
                            Parameter("@CityName", member.CityName ?? string.Empty),
                            Parameter("@DistrictCode", member.DistrictCode ?? string.Empty),
                            Parameter("@DistrictName", member.DistrictName ?? string.Empty),
                            Parameter("@Amount", levelOneCommissionAmount),
                            Parameter("@Status", "frozen"),
                            Parameter("@CreatedAt", payment.PaidAt),
                            Parameter("@AvailableAt", availableAt),
                            Parameter("@SettledAt", null),
                            Parameter("@SettlementId", string.Empty)
                        ]);
                    }
                }
                else if (string.Equals(referrer.PromotionRole, "normal_user", StringComparison.OrdinalIgnoreCase) && settings.InvitePointsReward > 0)
                {
                    pointsReward = settings.InvitePointsReward;
                    promotionSettlementStatus = "frozen";
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.PointRecords (Id, PaymentId, SourceMemberId, BeneficiaryMemberId, Points, [Status], CreatedAt, AvailableAt)
                        VALUES (@Id, @PaymentId, @SourceMemberId, @BeneficiaryMemberId, @Points, @Status, @CreatedAt, @AvailableAt)
                        """, [
                        Parameter("@Id", await GetNextEntityIdAsync(connection, transaction, "dbo.PointRecords", "Id", "point-")),
                        Parameter("@PaymentId", payment.Id),
                        Parameter("@SourceMemberId", payment.MemberId),
                        Parameter("@BeneficiaryMemberId", referrer.Id),
                        Parameter("@Points", pointsReward),
                        Parameter("@Status", "frozen"),
                        Parameter("@CreatedAt", payment.PaidAt),
                        Parameter("@AvailableAt", availableAt)
                    ]);
                }
            }

            if (cityAgent is not null &&
                string.Equals(cityAgent.PromotionRole, "city_agent", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(cityAgent.Id, referrer?.Id, StringComparison.OrdinalIgnoreCase))
            {
                levelTwoCommissionAmount = decimal.Round(payment.Amount * settings.CityAgentCommissionRate / 100m, 2);
                if (levelTwoCommissionAmount > 0)
                {
                    promotionSettlementStatus = "frozen";
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.CommissionRecords (
                            Id, PaymentId, FulfillmentId, SessionId, SourceMemberId, BeneficiaryMemberId, [Level], BeneficiaryRole,
                            ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName,
                            Amount, [Status], CreatedAt, AvailableAt, SettledAt, SettlementId
                        )
                        VALUES (
                            @Id, @PaymentId, @FulfillmentId, @SessionId, @SourceMemberId, @BeneficiaryMemberId, @Level, @BeneficiaryRole,
                            @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName,
                            @Amount, @Status, @CreatedAt, @AvailableAt, @SettledAt, @SettlementId
                        )
                        """, [
                        Parameter("@Id", await GetNextEntityIdAsync(connection, transaction, "dbo.CommissionRecords", "Id", "commission-")),
                        Parameter("@PaymentId", payment.Id),
                        Parameter("@FulfillmentId", string.Empty),
                        Parameter("@SessionId", payment.SessionId),
                        Parameter("@SourceMemberId", payment.MemberId),
                        Parameter("@BeneficiaryMemberId", cityAgent.Id),
                        Parameter("@Level", 2),
                        Parameter("@BeneficiaryRole", cityAgent.PromotionRole),
                        Parameter("@ProvinceCode", member.ProvinceCode ?? string.Empty),
                        Parameter("@ProvinceName", member.ProvinceName ?? string.Empty),
                        Parameter("@CityCode", member.CityCode ?? string.Empty),
                        Parameter("@CityName", member.CityName ?? string.Empty),
                        Parameter("@DistrictCode", member.DistrictCode ?? string.Empty),
                        Parameter("@DistrictName", member.DistrictName ?? string.Empty),
                        Parameter("@Amount", levelTwoCommissionAmount),
                        Parameter("@Status", "frozen"),
                        Parameter("@CreatedAt", payment.PaidAt),
                        Parameter("@AvailableAt", availableAt),
                        Parameter("@SettledAt", null),
                        Parameter("@SettlementId", string.Empty)
                    ]);
                }
            }

            payment.LevelOneCommissionAmount = levelOneCommissionAmount;
            payment.LevelTwoCommissionAmount = levelTwoCommissionAmount;
            payment.PointsReward = pointsReward;
            payment.PromotionSettlementStatus = promotionSettlementStatus;

            await ExecuteAsync(connection, transaction, """
                  UPDATE dbo.PaymentOrders
                  SET [Status] = @Status,
                      PaidAt = @PaidAt,
                      MemberPromotionRole = @MemberPromotionRole,
                      MemberPromotionRoleLabel = @MemberPromotionRoleLabel,
                    CityName = @CityName,
                    ReferrerMemberId = @ReferrerMemberId,
                    CityAgentMemberId = @CityAgentMemberId,
                    LevelOneCommissionAmount = @LevelOneCommissionAmount,
                    LevelTwoCommissionAmount = @LevelTwoCommissionAmount,
                    PointsReward = @PointsReward,
                    PromotionSettlementStatus = @PromotionSettlementStatus,
                       WalletUsedAmount = @WalletUsedAmount,
                       ExternalPayAmount = @ExternalPayAmount,
                       WalletPaymentSelected = @WalletPaymentSelected,
                       PaymentChannel = @PaymentChannel,
                       WechatOutTradeNo = @WechatOutTradeNo,
                       WechatPrepayId = @WechatPrepayId,
                       WechatTransactionId = @WechatTransactionId,
                       WechatPayStatus = @WechatPayStatus,
                       WechatPaidAt = @WechatPaidAt,
                       RefundReason = @RefundReason
                  WHERE Id = @Id
                  """, [
                Parameter("@Status", payment.Status),
                Parameter("@PaidAt", payment.PaidAt),
                Parameter("@MemberPromotionRole", payment.MemberPromotionRole),
                Parameter("@MemberPromotionRoleLabel", payment.MemberPromotionRoleLabel),
                Parameter("@CityName", payment.CityName),
                Parameter("@ReferrerMemberId", payment.ReferrerMemberId),
                Parameter("@CityAgentMemberId", payment.CityAgentMemberId),
                Parameter("@LevelOneCommissionAmount", payment.LevelOneCommissionAmount),
                Parameter("@LevelTwoCommissionAmount", payment.LevelTwoCommissionAmount),
                Parameter("@PointsReward", payment.PointsReward),
                Parameter("@PromotionSettlementStatus", payment.PromotionSettlementStatus),
                Parameter("@WalletUsedAmount", payment.WalletUsedAmount),
                Parameter("@ExternalPayAmount", payment.ExternalPayAmount),
                  Parameter("@WalletPaymentSelected", payment.WalletPaymentSelected),
                  Parameter("@PaymentChannel", payment.PaymentChannel),
                  Parameter("@WechatOutTradeNo", payment.WechatOutTradeNo),
                  Parameter("@WechatPrepayId", payment.WechatPrepayId),
                  Parameter("@WechatTransactionId", payment.WechatTransactionId),
                  Parameter("@WechatPayStatus", payment.WechatPayStatus),
                  Parameter("@WechatPaidAt", payment.WechatPaidAt),
                  Parameter("@RefundReason", payment.RefundReason),
                  Parameter("@Id", payment.Id)
              ]);

            var fulfillment = await QuerySingleFulfillmentAsync(connection, transaction, """
                  SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                         MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                         LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                         WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected, RefundReason,
                         [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                  FROM dbo.FulfillmentOrders
                  WHERE SessionId = @SessionId
                  """, [Parameter("@SessionId", payment.SessionId)]);

            if (fulfillment is null)
            {
                fulfillment = new FulfillmentOrder
                {
                    Id = await GetNextEntityIdAsync(connection, transaction, "dbo.FulfillmentOrders", "Id", "fulfillment-"),
                    SessionId = payment.SessionId,
                    PaymentId = payment.Id,
                    MemberId = payment.MemberId,
                    PayableAmount = payment.PayableAmount,
                    ActualAmount = payment.Amount,
                    AdjustmentAmount = payment.AdjustmentAmount,
                    OriginalAmount = payment.OriginalAmount,
                    DiscountAmount = payment.DiscountAmount,
                    MemberLevelKey = payment.MemberLevelKey,
                    MemberLevelLabel = payment.MemberLevelLabel,
                    MemberPromotionRole = payment.MemberPromotionRole,
                    MemberPromotionRoleLabel = payment.MemberPromotionRoleLabel,
                    ProvinceCode = payment.ProvinceCode,
                    ProvinceName = payment.ProvinceName,
                    CityCode = payment.CityCode,
                    CityName = payment.CityName,
                    DistrictCode = payment.DistrictCode,
                    DistrictName = payment.DistrictName,
                    ReferrerMemberId = payment.ReferrerMemberId,
                    CityAgentMemberId = payment.CityAgentMemberId,
                    LevelOneCommissionAmount = payment.LevelOneCommissionAmount,
                    LevelTwoCommissionAmount = payment.LevelTwoCommissionAmount,
                    PointsReward = payment.PointsReward,
                    PromotionSettlementStatus = payment.PromotionSettlementStatus,
                    WalletUsedAmount = payment.WalletUsedAmount,
                    ExternalPayAmount = payment.ExternalPayAmount,
                    WalletPaymentSelected = payment.WalletPaymentSelected,
                    PaymentChannel = payment.PaymentChannel,
                    WechatOutTradeNo = payment.WechatOutTradeNo,
                    WechatPrepayId = payment.WechatPrepayId,
                    WechatTransactionId = payment.WechatTransactionId,
                    WechatPayStatus = payment.WechatPayStatus,
                    WechatPaidAt = payment.WechatPaidAt,
                    Status = "paid_pending_ship",
                    CreatedAt = now
                };

                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.FulfillmentOrders (
                        Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                        MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                        LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                        WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                        PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                        [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                    )
                    VALUES (
                        @Id, @SessionId, @PaymentId, @MemberId, @PayableAmount, @ActualAmount, @AdjustmentAmount, @OriginalAmount, @DiscountAmount, @MemberLevelKey, @MemberLevelLabel,
                        @MemberPromotionRole, @MemberPromotionRoleLabel, @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @ReferrerMemberId, @CityAgentMemberId,
                        @LevelOneCommissionAmount, @LevelTwoCommissionAmount, @PointsReward, @PromotionSettlementStatus,
                        @WalletUsedAmount, @ExternalPayAmount, @WalletPaymentSelected,
                        @PaymentChannel, @WechatOutTradeNo, @WechatPrepayId, @WechatTransactionId, @WechatPayStatus, @WechatPaidAt,
                        @Status, @Carrier, @TrackingNo, @ShippedAt, @DeliveredAt, @CreatedAt
                    )
                    """, [
                    Parameter("@Id", fulfillment.Id),
                    Parameter("@SessionId", fulfillment.SessionId),
                    Parameter("@PaymentId", fulfillment.PaymentId),
                    Parameter("@MemberId", fulfillment.MemberId),
                    Parameter("@PayableAmount", fulfillment.PayableAmount),
                    Parameter("@ActualAmount", fulfillment.ActualAmount),
                    Parameter("@AdjustmentAmount", fulfillment.AdjustmentAmount),
                    Parameter("@OriginalAmount", fulfillment.OriginalAmount),
                    Parameter("@DiscountAmount", fulfillment.DiscountAmount),
                    Parameter("@MemberLevelKey", fulfillment.MemberLevelKey),
                    Parameter("@MemberLevelLabel", fulfillment.MemberLevelLabel),
                    Parameter("@MemberPromotionRole", fulfillment.MemberPromotionRole),
                    Parameter("@MemberPromotionRoleLabel", fulfillment.MemberPromotionRoleLabel),
                    Parameter("@ProvinceCode", fulfillment.ProvinceCode),
                    Parameter("@ProvinceName", fulfillment.ProvinceName),
                    Parameter("@CityCode", fulfillment.CityCode),
                    Parameter("@CityName", fulfillment.CityName),
                    Parameter("@DistrictCode", fulfillment.DistrictCode),
                    Parameter("@DistrictName", fulfillment.DistrictName),
                    Parameter("@ReferrerMemberId", fulfillment.ReferrerMemberId),
                    Parameter("@CityAgentMemberId", fulfillment.CityAgentMemberId),
                    Parameter("@LevelOneCommissionAmount", fulfillment.LevelOneCommissionAmount),
                    Parameter("@LevelTwoCommissionAmount", fulfillment.LevelTwoCommissionAmount),
                    Parameter("@PointsReward", fulfillment.PointsReward),
                    Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                    Parameter("@WalletUsedAmount", fulfillment.WalletUsedAmount),
                    Parameter("@ExternalPayAmount", fulfillment.ExternalPayAmount),
                    Parameter("@WalletPaymentSelected", fulfillment.WalletPaymentSelected),
                    Parameter("@PaymentChannel", fulfillment.PaymentChannel),
                    Parameter("@WechatOutTradeNo", fulfillment.WechatOutTradeNo),
                    Parameter("@WechatPrepayId", fulfillment.WechatPrepayId),
                    Parameter("@WechatTransactionId", fulfillment.WechatTransactionId),
                    Parameter("@WechatPayStatus", fulfillment.WechatPayStatus),
                    Parameter("@WechatPaidAt", fulfillment.WechatPaidAt),
                    Parameter("@Status", fulfillment.Status),
                    Parameter("@Carrier", fulfillment.Carrier),
                    Parameter("@TrackingNo", fulfillment.TrackingNo),
                    Parameter("@ShippedAt", fulfillment.ShippedAt),
                    Parameter("@DeliveredAt", fulfillment.DeliveredAt),
                    Parameter("@CreatedAt", fulfillment.CreatedAt)
                ]);
            }
            else
            {
                fulfillment.PayableAmount = payment.PayableAmount;
                fulfillment.ActualAmount = payment.Amount;
                fulfillment.AdjustmentAmount = payment.AdjustmentAmount;
                fulfillment.OriginalAmount = payment.OriginalAmount;
                fulfillment.DiscountAmount = payment.DiscountAmount;
                fulfillment.MemberLevelKey = payment.MemberLevelKey;
                fulfillment.MemberLevelLabel = payment.MemberLevelLabel;
                fulfillment.MemberPromotionRole = payment.MemberPromotionRole;
                fulfillment.MemberPromotionRoleLabel = payment.MemberPromotionRoleLabel;
                fulfillment.CityName = payment.CityName;
                fulfillment.ReferrerMemberId = payment.ReferrerMemberId;
                fulfillment.CityAgentMemberId = payment.CityAgentMemberId;
                fulfillment.LevelOneCommissionAmount = payment.LevelOneCommissionAmount;
                fulfillment.LevelTwoCommissionAmount = payment.LevelTwoCommissionAmount;
                fulfillment.PointsReward = payment.PointsReward;
                fulfillment.PromotionSettlementStatus = payment.PromotionSettlementStatus;
                fulfillment.WalletUsedAmount = payment.WalletUsedAmount;
                fulfillment.ExternalPayAmount = payment.ExternalPayAmount;
                fulfillment.WalletPaymentSelected = payment.WalletPaymentSelected;
                fulfillment.PaymentChannel = payment.PaymentChannel;
                fulfillment.WechatOutTradeNo = payment.WechatOutTradeNo;
                fulfillment.WechatPrepayId = payment.WechatPrepayId;
                fulfillment.WechatTransactionId = payment.WechatTransactionId;
                fulfillment.WechatPayStatus = payment.WechatPayStatus;
                fulfillment.WechatPaidAt = payment.WechatPaidAt;

                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.FulfillmentOrders
                    SET PayableAmount = @PayableAmount,
                        ActualAmount = @ActualAmount,
                        AdjustmentAmount = @AdjustmentAmount,
                        OriginalAmount = @OriginalAmount,
                        DiscountAmount = @DiscountAmount,
                        MemberLevelKey = @MemberLevelKey,
                        MemberLevelLabel = @MemberLevelLabel,
                        MemberPromotionRole = @MemberPromotionRole,
                        MemberPromotionRoleLabel = @MemberPromotionRoleLabel,
                        CityName = @CityName,
                        ReferrerMemberId = @ReferrerMemberId,
                        CityAgentMemberId = @CityAgentMemberId,
                        LevelOneCommissionAmount = @LevelOneCommissionAmount,
                        LevelTwoCommissionAmount = @LevelTwoCommissionAmount,
                        PointsReward = @PointsReward,
                        PromotionSettlementStatus = @PromotionSettlementStatus,
                        WalletUsedAmount = @WalletUsedAmount,
                        ExternalPayAmount = @ExternalPayAmount,
                        WalletPaymentSelected = @WalletPaymentSelected,
                        PaymentChannel = @PaymentChannel,
                        WechatOutTradeNo = @WechatOutTradeNo,
                        WechatPrepayId = @WechatPrepayId,
                        WechatTransactionId = @WechatTransactionId,
                        WechatPayStatus = @WechatPayStatus,
                        WechatPaidAt = @WechatPaidAt,
                        [Status] = @Status
                    WHERE Id = @Id
                    """, [
                    Parameter("@PayableAmount", fulfillment.PayableAmount),
                    Parameter("@ActualAmount", fulfillment.ActualAmount),
                    Parameter("@AdjustmentAmount", fulfillment.AdjustmentAmount),
                    Parameter("@OriginalAmount", fulfillment.OriginalAmount),
                    Parameter("@DiscountAmount", fulfillment.DiscountAmount),
                    Parameter("@MemberLevelKey", fulfillment.MemberLevelKey),
                    Parameter("@MemberLevelLabel", fulfillment.MemberLevelLabel),
                    Parameter("@MemberPromotionRole", fulfillment.MemberPromotionRole),
                    Parameter("@MemberPromotionRoleLabel", fulfillment.MemberPromotionRoleLabel),
                    Parameter("@CityName", fulfillment.CityName),
                    Parameter("@ReferrerMemberId", fulfillment.ReferrerMemberId),
                    Parameter("@CityAgentMemberId", fulfillment.CityAgentMemberId),
                    Parameter("@LevelOneCommissionAmount", fulfillment.LevelOneCommissionAmount),
                    Parameter("@LevelTwoCommissionAmount", fulfillment.LevelTwoCommissionAmount),
                    Parameter("@PointsReward", fulfillment.PointsReward),
                    Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                    Parameter("@WalletUsedAmount", fulfillment.WalletUsedAmount),
                    Parameter("@ExternalPayAmount", fulfillment.ExternalPayAmount),
                    Parameter("@WalletPaymentSelected", fulfillment.WalletPaymentSelected),
                    Parameter("@PaymentChannel", fulfillment.PaymentChannel),
                    Parameter("@WechatOutTradeNo", fulfillment.WechatOutTradeNo),
                    Parameter("@WechatPrepayId", fulfillment.WechatPrepayId),
                    Parameter("@WechatTransactionId", fulfillment.WechatTransactionId),
                    Parameter("@WechatPayStatus", fulfillment.WechatPayStatus),
                    Parameter("@WechatPaidAt", fulfillment.WechatPaidAt),
                    Parameter("@Status", fulfillment.Status),
                    Parameter("@Id", fulfillment.Id)
                ]);
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET FulfillmentId = @FulfillmentId,
                    [Status] = @Status
                WHERE Id = @Id
                """, [
                Parameter("@FulfillmentId", fulfillment.Id),
                Parameter("@Status", "paid"),
                Parameter("@Id", payment.SessionId)
            ]);

            await InsertActionLogAsync(connection, transaction, "payment.paid", new Dictionary<string, string>
            {
                ["paymentId"] = payment.Id,
                ["fulfillmentId"] = fulfillment.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return (payment, fulfillment);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<FulfillmentOrder> ShipDirectAsync(string fulfillmentId, ShipmentRequest request)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var fulfillment = await QuerySingleFulfillmentAsync(connection, transaction, """
                SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                       PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                       RefundReason,
                       [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                FROM dbo.FulfillmentOrders
                WHERE Id = @FulfillmentId
                """, [Parameter("@FulfillmentId", fulfillmentId)]) ?? throw new KeyNotFoundException();

            fulfillment.Status = "shipped";
            fulfillment.Carrier = string.IsNullOrWhiteSpace(request.Carrier) ? "顺丰" : request.Carrier!;
            fulfillment.TrackingNo = string.IsNullOrWhiteSpace(request.TrackingNo)
                ? $"SF{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"
                : request.TrackingNo!;
            fulfillment.ShippedAt = DateTime.UtcNow;

            var hasPromotionRewards = fulfillment.LevelOneCommissionAmount > 0 || fulfillment.LevelTwoCommissionAmount > 0 || fulfillment.PointsReward > 0;
            fulfillment.PromotionSettlementStatus = hasPromotionRewards ? "frozen" : fulfillment.PromotionSettlementStatus;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.FulfillmentOrders
                SET [Status] = @Status,
                    Carrier = @Carrier,
                    TrackingNo = @TrackingNo,
                    ShippedAt = @ShippedAt,
                    PromotionSettlementStatus = @PromotionSettlementStatus
                WHERE Id = @Id
                """, [
                Parameter("@Status", fulfillment.Status),
                Parameter("@Carrier", fulfillment.Carrier),
                Parameter("@TrackingNo", fulfillment.TrackingNo),
                Parameter("@ShippedAt", fulfillment.ShippedAt),
                Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                Parameter("@Id", fulfillment.Id)
            ]);

            if (fulfillment.LevelOneCommissionAmount > 0 || fulfillment.LevelTwoCommissionAmount > 0)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.CommissionRecords
                    SET FulfillmentId = @FulfillmentId,
                        [Status] = @Status,
                        AvailableAt = NULL
                    WHERE PaymentId = @PaymentId AND [Status] <> 'settled' AND [Status] <> 'invalid'
                    """, [
                    Parameter("@FulfillmentId", fulfillment.Id),
                    Parameter("@Status", "frozen"),
                    Parameter("@PaymentId", fulfillment.PaymentId)
                ]);
            }

            if (fulfillment.PointsReward > 0)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.PointRecords
                    SET [Status] = @Status,
                        AvailableAt = NULL
                    WHERE PaymentId = @PaymentId AND [Status] <> 'invalid'
                    """, [
                    Parameter("@Status", "frozen"),
                    Parameter("@PaymentId", fulfillment.PaymentId)
                ]);
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.PaymentOrders
                SET PromotionSettlementStatus = @PromotionSettlementStatus
                WHERE Id = @Id
                """, [
                Parameter("@PromotionSettlementStatus", hasPromotionRewards ? "frozen" : fulfillment.PromotionSettlementStatus),
                Parameter("@Id", fulfillment.PaymentId)
            ]);

            await InsertActionLogAsync(connection, transaction, "fulfillment.ship", new Dictionary<string, string>
            {
                ["fulfillmentId"] = fulfillment.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return fulfillment;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task EnsureTablesAsync()
    {
        if (_schemaReady) return;

        await _schemaGate.WaitAsync();
        try
        {
            if (_schemaReady) return;

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    IF OBJECT_ID('dbo.AppState', 'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.AppState (
                            AppKey NVARCHAR(100) NOT NULL PRIMARY KEY,
                            JsonContent NVARCHAR(MAX) NOT NULL,
                            UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                        )
                    END
                    """;
                await command.ExecuteNonQueryAsync();
            }

            if (File.Exists(_schemaScriptPath))
            {
                var script = await File.ReadAllTextAsync(_schemaScriptPath);
                var batches = System.Text.RegularExpressions.Regex.Split(script, @"(?im)^\s*GO\s*$");
                foreach (var batch in batches)
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    await using var batchCommand = connection.CreateCommand();
                    batchCommand.CommandText = batch;
                    await batchCommand.ExecuteNonQueryAsync();
                }
            }

            _schemaReady = true;
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private static async Task UpsertAppStateAsync(SqlConnection connection, SqlTransaction transaction, string json)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            IF EXISTS (SELECT 1 FROM dbo.AppState WHERE AppKey = @key)
            BEGIN
                UPDATE dbo.AppState SET JsonContent = @json, UpdatedAt = SYSUTCDATETIME() WHERE AppKey = @key
            END
            ELSE
            BEGIN
                INSERT INTO dbo.AppState (AppKey, JsonContent, UpdatedAt) VALUES (@key, @json, SYSUTCDATETIME())
            END
            """;
        command.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 100) { Value = AppKey });
        command.Parameters.Add(new SqlParameter("@json", SqlDbType.NVarChar, -1) { Value = json });
        await command.ExecuteNonQueryAsync();
    }

    private async Task<bool> HasNormalizedDataAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                (SELECT COUNT_BIG(1) FROM dbo.Members) +
                (SELECT COUNT_BIG(1) FROM dbo.Consultants) +
                (SELECT COUNT_BIG(1) FROM dbo.AdminUsers) +
                (SELECT COUNT_BIG(1) FROM dbo.SyndromeCategories) +
                (SELECT COUNT_BIG(1) FROM dbo.Products) +
                (SELECT COUNT_BIG(1) FROM dbo.ConsultationSessions)
            """;
        var result = await command.ExecuteScalarAsync();
        return result is not null && result != DBNull.Value && Convert.ToInt64(result) > 0;
    }

    private async Task<PlatformState?> LoadAppStateAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT JsonContent FROM dbo.AppState WHERE AppKey = @key";
        command.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 100) { Value = AppKey });

        var result = await command.ExecuteScalarAsync();
        if (result is null || result == DBNull.Value)
        {
            return null;
        }

        return JsonSerializer.Deserialize<PlatformState>(result.ToString()!, _jsonOptions) ?? SeedData.Create();
    }

    private async Task<PlatformState> LoadNormalizedStateAsync(SqlConnection connection)
    {
        var state = new PlatformState
        {
            Members = await LoadMembersAsync(connection),
            MembershipLevels = await LoadMembershipLevelsAsync(connection),
            Consultants = await LoadConsultantsAsync(connection),
            Admins = await LoadAdminsAsync(connection),
            Categories = await LoadCategoriesAsync(connection),
            Products = await LoadProductsAsync(connection),
            Sessions = await LoadSessionsAsync(connection),
            DiagnosisRecords = await LoadDiagnosisRecordsAsync(connection),
            TherapyPlans = await LoadPlansAsync(connection),
            PaymentOrders = await LoadPaymentOrdersAsync(connection),
            FulfillmentOrders = await LoadFulfillmentOrdersAsync(connection),
            PromotionSettings = await LoadPromotionSettingsAsync(connection),
            PromotionApplications = await LoadPromotionApplicationsAsync(connection),
            CommissionRecords = await LoadCommissionRecordsAsync(connection),
            PointRecords = await LoadPointRecordsAsync(connection),
            CommissionSettlements = await LoadCommissionSettlementsAsync(connection),
            WalletAccounts = await LoadWalletAccountsAsync(connection),
            WalletTransactions = await LoadWalletTransactionsAsync(connection),
            WalletTransferRecords = await LoadWalletTransferRecordsAsync(connection),
            ProductMedia = await LoadProductMediaAsync(connection),
            MediaAssets = await LoadMediaAssetsAsync(connection),
            TherapyDiaryPosts = await LoadTherapyDiaryPostsAsync(connection),
            TherapyDiaryAttachments = await LoadTherapyDiaryAttachmentsAsync(connection),
            TherapyDiaryComments = await LoadTherapyDiaryCommentsAsync(connection),
            SignalMessages = await LoadSignalMessagesAsync(connection),
            ActionLogs = await LoadActionLogsAsync(connection),
            SearchHotKeywords = await LoadSearchHotKeywordsAsync(connection),
            CustomerFeedbacks = await LoadCustomerFeedbacksAsync(connection),
            RegionProvinces = await LoadRegionProvincesAsync(connection),
            RegionCities = await LoadRegionCitiesAsync(connection),
            RegionDistricts = await LoadRegionDistrictsAsync(connection)
        };

        state.Meta = BuildMetaState(state);
        return state;
    }

    private async Task<List<Member>> LoadMembersAsync(SqlConnection connection)
    {
        var members = new List<Member>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus,
                   ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, AddressDetail,
                   InviteCode, ReferrerMemberId, CityAgentMemberId,
                   WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                   CreatedAt, [Role]
            FROM dbo.Members
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            members.Add(new Member
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Phone = reader.GetString(2),
                Password = reader.GetString(3),
                Gender = reader.GetString(4),
                Birthday = reader.GetString(5),
                LevelKey = reader.GetString(6),
                PromotionRole = reader.GetString(7),
                PromotionStatus = reader.GetString(8),
                ProvinceCode = reader.GetString(9),
                ProvinceName = reader.GetString(10),
                CityCode = reader.GetString(11),
                CityName = reader.GetString(12),
                DistrictCode = reader.GetString(13),
                DistrictName = reader.GetString(14),
                AddressDetail = reader.GetString(15),
                InviteCode = reader.GetString(16),
                ReferrerMemberId = reader.GetString(17),
                CityAgentMemberId = reader.GetString(18),
                WechatOpenId = reader.GetString(19),
                WechatUnionId = reader.GetString(20),
                WechatNickname = reader.GetString(21),
                WechatAvatarUrl = reader.GetString(22),
                WechatBoundAt = reader.IsDBNull(23) ? null : reader.GetDateTime(23),
                CreatedAt = reader.GetDateTime(24),
                Role = reader.GetString(25)
            });
        }

        return members;
    }

    private async Task<List<RegionProvince>> LoadRegionProvincesAsync(SqlConnection connection)
    {
        var items = new List<RegionProvince>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, Name, ShortName, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.RegionProvinces
            ORDER BY SortOrder, Code
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new RegionProvince
            {
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                ShortName = reader.GetString(2),
                SortOrder = reader.GetInt32(3),
                Active = reader.GetBoolean(4),
                CreatedAt = reader.GetDateTime(5),
                UpdatedAt = reader.GetDateTime(6)
            });
        }

        return items;
    }

    private async Task<List<RegionCity>> LoadRegionCitiesAsync(SqlConnection connection)
    {
        var items = new List<RegionCity>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, ProvinceCode, Name, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.RegionCities
            ORDER BY SortOrder, Code
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new RegionCity
            {
                Code = reader.GetString(0),
                ProvinceCode = reader.GetString(1),
                Name = reader.GetString(2),
                SortOrder = reader.GetInt32(3),
                Active = reader.GetBoolean(4),
                CreatedAt = reader.GetDateTime(5),
                UpdatedAt = reader.GetDateTime(6)
            });
        }

        return items;
    }

    private async Task<List<RegionDistrict>> LoadRegionDistrictsAsync(SqlConnection connection)
    {
        var items = new List<RegionDistrict>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, CityCode, Name, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.RegionDistricts
            ORDER BY SortOrder, Code
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new RegionDistrict
            {
                Code = reader.GetString(0),
                CityCode = reader.GetString(1),
                Name = reader.GetString(2),
                SortOrder = reader.GetInt32(3),
                Active = reader.GetBoolean(4),
                CreatedAt = reader.GetDateTime(5),
                UpdatedAt = reader.GetDateTime(6)
            });
        }

        return items;
    }

    private async Task<List<MembershipLevel>> LoadMembershipLevelsAsync(SqlConnection connection)
    {
        var levels = new List<MembershipLevel>();
        var lookup = new Dictionary<string, MembershipLevel>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT [Key], Label, Benefits, SortOrder
                FROM dbo.MembershipLevels
                ORDER BY SortOrder, [Key]
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var level = new MembershipLevel
                {
                    Key = reader.GetString(0),
                    Label = reader.GetString(1),
                    Benefits = reader.GetString(2),
                    SortOrder = reader.GetInt32(3)
                };

                levels.Add(level);
                lookup[level.Key] = level;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT LevelKey, CategoryKey, CategoryLabel, DiscountRate
                FROM dbo.MemberCategoryDiscounts
                ORDER BY LevelKey, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (!lookup.TryGetValue(reader.GetString(0), out var level))
                {
                    continue;
                }

                level.Discounts.Add(new MemberCategoryDiscount
                {
                    CategoryKey = reader.GetString(1),
                    CategoryLabel = reader.GetString(2),
                    DiscountRate = reader.GetDecimal(3)
                });
            }
        }

        return levels;
    }

    private async Task<List<Consultant>> LoadConsultantsAsync(SqlConnection connection)
    {
        var consultants = new List<Consultant>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Account, [Password], [Role], [Status]
            FROM dbo.Consultants
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            consultants.Add(new Consultant
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Account = reader.GetString(2),
                Password = reader.GetString(3),
                Role = reader.GetString(4),
                Status = reader.GetString(5)
            });
        }

        return consultants;
    }

    private async Task<List<AdminUser>> LoadAdminsAsync(SqlConnection connection)
    {
        var admins = new List<AdminUser>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, Account, [Password], [Role]
            FROM dbo.AdminUsers
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            admins.Add(new AdminUser
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Account = reader.GetString(2),
                Password = reader.GetString(3),
                Role = reader.GetString(4)
            });
        }

        return admins;
    }

    private async Task<List<SyndromeCategory>> LoadCategoriesAsync(SqlConnection connection)
    {
        var categories = new List<SyndromeCategory>();
        var lookup = new Dictionary<string, SyndromeCategory>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active
                FROM dbo.SyndromeCategories
                ORDER BY SortOrder, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var category = new SyndromeCategory
                {
                    Id = reader.GetString(0),
                    Name = reader.GetString(1),
                    SortOrder = reader.GetInt32(2),
                    Description = reader.GetString(3),
                    LogoImageUrl = reader.GetString(4),
                    HomeGroup = reader.GetString(5),
                    FunctionDescriptionEnabled = reader.GetBoolean(6),
                    FunctionDescriptionHtml = reader.GetString(7),
                    Active = reader.GetBoolean(8)
                };
                categories.Add(category);
                lookup[category.Id] = category;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, CategoryId, Name, SortOrder, Description, TongueImageUrl, TongueDescription, Active
                FROM dbo.SyndromeChildCategories
                ORDER BY CategoryId, SortOrder, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var categoryId = reader.GetString(1);
                if (!lookup.TryGetValue(categoryId, out var parent))
                {
                    continue;
                }

                parent.Children.Add(new SyndromeChildCategory
                {
                    Id = reader.GetString(0),
                    Name = reader.GetString(2),
                    SortOrder = reader.GetInt32(3),
                    Description = reader.GetString(4),
                    TongueImageUrl = reader.GetString(5),
                    TongueDescription = reader.GetString(6),
                    Active = reader.GetBoolean(7)
                });
            }
        }

        var childLookup = categories
            .SelectMany(item => item.Children)
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SecondaryCategoryId, Name, Active, SortOrder, Remark
                FROM dbo.CommonSymptoms
                ORDER BY SecondaryCategoryId, SortOrder, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var secondaryCategoryId = reader.GetString(1);
                if (!childLookup.TryGetValue(secondaryCategoryId, out var child))
                {
                    continue;
                }

                child.CommonSymptoms.Add(new CommonSymptom
                {
                    Id = reader.GetString(0),
                    SecondaryCategoryId = secondaryCategoryId,
                    Name = reader.GetString(2),
                    Active = reader.GetBoolean(3),
                    SortOrder = reader.GetInt32(4),
                    Remark = reader.GetString(5)
                });
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SecondaryCategoryId, Name, Active, SortOrder, Remark
                FROM dbo.ExtraSymptoms
                ORDER BY SecondaryCategoryId, SortOrder, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var secondaryCategoryId = reader.GetString(1);
                if (!childLookup.TryGetValue(secondaryCategoryId, out var child))
                {
                    continue;
                }

                child.ExtraSymptoms.Add(new ExtraSymptom
                {
                    Id = reader.GetString(0),
                    SecondaryCategoryId = secondaryCategoryId,
                    Name = reader.GetString(2),
                    Active = reader.GetBoolean(3),
                    SortOrder = reader.GetInt32(4),
                    Remark = reader.GetString(5)
                });
            }
        }

        return categories;
    }

    private async Task<List<Product>> LoadProductsAsync(SqlConnection connection)
    {
        var products = new List<Product>();
        var lookup = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, Sku, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
                       HomeRecommended, HomeRecommendSortOrder, HomeRecommendBadge, HomeRecommendText,
                       Active, CreatedAt
                FROM dbo.Products
                ORDER BY SortOrder, CreatedAt, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var product = new Product
                {
                    Id = reader.GetString(0),
                    Sku = reader.GetString(1),
                    Name = reader.GetString(2),
                    Line = reader.GetString(3),
                    Price = reader.GetDecimal(4),
                    BaseSalesCount = reader.GetInt32(5),
                    SortOrder = reader.GetInt32(6),
                    PrimaryCategoryId = reader.GetString(7),
                    SecondaryCategoryId = reader.GetString(8),
                    SuitableFor = reader.GetString(9),
                    Contraindications = reader.GetString(10),
                    HomeRecommended = reader.GetBoolean(11),
                    HomeRecommendSortOrder = reader.GetInt32(12),
                    HomeRecommendBadge = reader.GetString(13),
                    HomeRecommendText = reader.GetString(14),
                    Active = reader.GetBoolean(15),
                    CreatedAt = reader.GetDateTime(16)
                };

                products.Add(product);
                lookup[product.Id] = product;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT ProductId, Tag
                FROM dbo.ProductTags
                ORDER BY ProductId, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (lookup.TryGetValue(reader.GetString(0), out var product))
                {
                    product.Tags.Add(reader.GetString(1));
                }
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT ProductId, ExtraSymptomId
                FROM dbo.ProductExtraSymptoms
                ORDER BY ProductId, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (lookup.TryGetValue(reader.GetString(0), out var product))
                {
                    product.ExtraSymptomIds.Add(reader.GetString(1));
                }
            }
        }

        return products;
    }

    private async Task<List<ProductMedia>> LoadProductMediaAsync(SqlConnection connection)
    {
        var media = new List<ProductMedia>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, ProductId, MediaType, StorageUrl, SortOrder, IsCover, CreatedAt
            FROM dbo.ProductMedia
            ORDER BY ProductId, SortOrder, CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            media.Add(new ProductMedia
            {
                Id = reader.GetString(0),
                ProductId = reader.GetString(1),
                MediaType = reader.GetString(2),
                StorageUrl = reader.GetString(3),
                SortOrder = reader.GetInt32(4),
                IsCover = reader.GetBoolean(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }

        return media;
    }

    private async Task<List<ConsultationSession>> LoadSessionsAsync(SqlConnection connection)
    {
        var sessions = new List<ConsultationSession>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                   WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
            FROM dbo.ConsultationSessions
            ORDER BY QueuedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            sessions.Add(new ConsultationSession
            {
                Id = reader.GetString(0),
                SessionNo = reader.GetString(1),
                MemberId = reader.GetString(2),
                ConsultantId = GetNullableString(reader, 3),
                ServiceMode = reader.GetString(4),
                IntakeNotes = reader.GetString(5),
                Status = reader.GetString(6),
                QueuedAt = reader.GetDateTime(7),
                LastMemberHeartbeatAt = GetNullableDateTime(reader, 8),
                AcceptedAt = GetNullableDateTime(reader, 9),
                EndedAt = GetNullableDateTime(reader, 10),
                WaitDurationSeconds = reader.GetInt32(11),
                CallDurationSeconds = reader.GetInt32(12),
                RecordingStatus = reader.GetString(13),
                PlanId = GetNullableString(reader, 14),
                PaymentId = GetNullableString(reader, 15),
                FulfillmentId = GetNullableString(reader, 16)
            });
        }

        return sessions;
    }

    private async Task<List<DiagnosisRecord>> LoadDiagnosisRecordsAsync(SqlConnection connection)
    {
        var records = new List<DiagnosisRecord>();
        var lookup = new Dictionary<string, DiagnosisRecord>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SessionId, PrimaryCategoryId, SecondaryCategoryId, ExtraSymptoms, OtherIssues, ConsultantNotes, UpdatedAt
                FROM dbo.DiagnosisRecords
                ORDER BY UpdatedAt, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var record = new DiagnosisRecord
                {
                    Id = reader.GetString(0),
                    SessionId = reader.GetString(1),
                    PrimaryCategoryId = reader.GetString(2),
                    SecondaryCategoryId = reader.GetString(3),
                    ExtraSymptoms = reader.GetString(4),
                    OtherIssues = reader.GetString(5),
                    ConsultantNotes = reader.GetString(6),
                    UpdatedAt = reader.GetDateTime(7)
                };

                records.Add(record);
                lookup[record.Id] = record;
            }
        }

        var submittedLookup = new Dictionary<string, SubmittedSymptomRecord>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, DiagnosisId, PrimaryCategoryId, PrimaryName, SecondaryCategoryId, SecondaryName, SubmittedAt
                FROM dbo.SubmittedSymptomRecords
                ORDER BY DiagnosisId, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var diagnosisId = reader.GetString(1);
                if (!lookup.TryGetValue(diagnosisId, out var record))
                {
                    continue;
                }

                var submitted = new SubmittedSymptomRecord
                {
                    Id = reader.GetString(0),
                    PrimaryCategoryId = reader.GetString(2),
                    PrimaryName = reader.GetString(3),
                    SecondaryCategoryId = reader.GetString(4),
                    SecondaryName = reader.GetString(5),
                    SubmittedAt = reader.GetString(6)
                };

                record.SubmittedSymptoms.Add(submitted);
                submittedLookup[submitted.Id] = submitted;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT SubmittedSymptomRecordId, Symptom
                FROM dbo.SubmittedSymptomRecordItems
                ORDER BY SubmittedSymptomRecordId, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (submittedLookup.TryGetValue(reader.GetString(0), out var submitted))
                {
                    submitted.Symptoms.Add(reader.GetString(1));
                }
            }
        }

        return records;
    }

    private async Task<List<TherapyPlan>> LoadPlansAsync(SqlConnection connection)
    {
        var plans = new List<TherapyPlan>();
        var lookup = new Dictionary<string, TherapyPlan>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SessionId, DailyPrice, Days, TotalPrice, Precautions, PaymentDeadline, CreatedAt, UpdatedAt
                FROM dbo.TherapyPlans
                ORDER BY CreatedAt, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var plan = new TherapyPlan
                {
                    Id = reader.GetString(0),
                    SessionId = reader.GetString(1),
                    DailyPrice = reader.GetDecimal(2),
                    Days = reader.GetInt32(3),
                    TotalPrice = reader.GetDecimal(4),
                    Precautions = reader.GetString(5),
                    PaymentDeadline = reader.GetDateTime(6),
                    CreatedAt = reader.GetDateTime(7),
                    UpdatedAt = GetNullableDateTime(reader, 8)
                };

                plans.Add(plan);
                lookup[plan.Id] = plan;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate, Quantity, Days, DiscountAmount, Subtotal
                FROM dbo.PlanItems
                ORDER BY PlanId, Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (!lookup.TryGetValue(reader.GetString(0), out var plan))
                {
                    continue;
                }

                plan.PlanItems.Add(new PlanItem
                {
                    ProductId = reader.GetString(1),
                    ProductName = reader.GetString(2),
                    Sku = reader.GetString(3),
                    Line = reader.GetString(4),
                    ProductRole = reader.GetString(5),
                    OriginalUnitPrice = reader.GetDecimal(6),
                    UnitPrice = reader.GetDecimal(7),
                    DiscountRate = reader.GetDecimal(8),
                    Quantity = reader.GetInt32(9),
                    Days = reader.GetInt32(10),
                    DiscountAmount = reader.GetDecimal(11),
                    Subtotal = reader.GetDecimal(12)
                });
            }
        }

        return plans;
    }

    private async Task<List<PaymentOrder>> LoadPaymentOrdersAsync(SqlConnection connection)
    {
        var payments = new List<PaymentOrder>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                   MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                   LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                   WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                   PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                   RefundReason,
                   [Status], CreatedAt, PaidAt
            FROM dbo.PaymentOrders
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            payments.Add(new PaymentOrder
            {
                Id = reader.GetString(0),
                SessionId = reader.GetString(1),
                MemberId = reader.GetString(2),
                PlanId = reader.GetString(3),
                PayableAmount = reader.GetDecimal(4),
                Amount = reader.GetDecimal(5),
                AdjustmentAmount = reader.GetDecimal(6),
                OriginalAmount = reader.GetDecimal(7),
                DiscountAmount = reader.GetDecimal(8),
                MemberLevelKey = reader.GetString(9),
                MemberLevelLabel = reader.GetString(10),
                MemberPromotionRole = reader.GetString(11),
                MemberPromotionRoleLabel = reader.GetString(12),
                ProvinceCode = reader.GetString(13),
                ProvinceName = reader.GetString(14),
                CityCode = reader.GetString(15),
                CityName = reader.GetString(16),
                DistrictCode = reader.GetString(17),
                DistrictName = reader.GetString(18),
                ReferrerMemberId = reader.GetString(19),
                CityAgentMemberId = reader.GetString(20),
                LevelOneCommissionAmount = reader.GetDecimal(21),
                LevelTwoCommissionAmount = reader.GetDecimal(22),
                PointsReward = reader.GetInt32(23),
                PromotionSettlementStatus = reader.GetString(24),
                WalletUsedAmount = reader.GetDecimal(25),
                ExternalPayAmount = reader.GetDecimal(26),
                WalletPaymentSelected = reader.GetBoolean(27),
                PaymentChannel = reader.GetString(28),
                WechatOutTradeNo = reader.GetString(29),
                WechatPrepayId = reader.GetString(30),
                WechatTransactionId = reader.GetString(31),
                WechatPayStatus = reader.GetString(32),
                WechatPaidAt = GetNullableDateTime(reader, 33),
                RefundReason = reader.GetString(34),
                Status = reader.GetString(35),
                CreatedAt = reader.GetDateTime(36),
                PaidAt = GetNullableDateTime(reader, 37)
            });
        }

        return payments;
    }

    private async Task<List<FulfillmentOrder>> LoadFulfillmentOrdersAsync(SqlConnection connection)
    {
        var fulfillmentOrders = new List<FulfillmentOrder>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                   MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                   LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                    WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                    PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                    RefundReason,
                   [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
            FROM dbo.FulfillmentOrders
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            fulfillmentOrders.Add(new FulfillmentOrder
            {
                Id = reader.GetString(0),
                SessionId = reader.GetString(1),
                PaymentId = reader.GetString(2),
                MemberId = reader.GetString(3),
                PayableAmount = reader.GetDecimal(4),
                ActualAmount = reader.GetDecimal(5),
                AdjustmentAmount = reader.GetDecimal(6),
                OriginalAmount = reader.GetDecimal(7),
                DiscountAmount = reader.GetDecimal(8),
                MemberLevelKey = reader.GetString(9),
                MemberLevelLabel = reader.GetString(10),
                MemberPromotionRole = reader.GetString(11),
                MemberPromotionRoleLabel = reader.GetString(12),
                ProvinceCode = reader.GetString(13),
                ProvinceName = reader.GetString(14),
                CityCode = reader.GetString(15),
                CityName = reader.GetString(16),
                DistrictCode = reader.GetString(17),
                DistrictName = reader.GetString(18),
                ReferrerMemberId = reader.GetString(19),
                CityAgentMemberId = reader.GetString(20),
                LevelOneCommissionAmount = reader.GetDecimal(21),
                LevelTwoCommissionAmount = reader.GetDecimal(22),
                PointsReward = reader.GetInt32(23),
                PromotionSettlementStatus = reader.GetString(24),
                WalletUsedAmount = reader.GetDecimal(25),
                ExternalPayAmount = reader.GetDecimal(26),
                WalletPaymentSelected = reader.GetBoolean(27),
                PaymentChannel = reader.GetString(28),
                WechatOutTradeNo = reader.GetString(29),
                WechatPrepayId = reader.GetString(30),
                WechatTransactionId = reader.GetString(31),
                WechatPayStatus = reader.GetString(32),
                WechatPaidAt = GetNullableDateTime(reader, 33),
                RefundReason = reader.GetString(34),
                Status = reader.GetString(35),
                Carrier = reader.GetString(36),
                TrackingNo = reader.GetString(37),
                ShippedAt = GetNullableDateTime(reader, 38),
                DeliveredAt = GetNullableDateTime(reader, 39),
                CreatedAt = reader.GetDateTime(40)
            });
        }

        return fulfillmentOrders;
    }

    private async Task<PromotionSettings> LoadPromotionSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) PromoterCommissionRate, CityAgentCommissionRate, InvitePointsReward, SettlementDelayDays, UpdatedAt
            FROM dbo.PromotionSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new PromotionSettings();
        }

        return new PromotionSettings
        {
            PromoterCommissionRate = reader.GetDecimal(0),
            CityAgentCommissionRate = reader.GetDecimal(1),
            InvitePointsReward = reader.GetInt32(2),
            SettlementDelayDays = reader.GetInt32(3),
            UpdatedAt = reader.GetDateTime(4)
        };
    }

    private async Task<List<SearchHotKeyword>> LoadSearchHotKeywordsAsync(SqlConnection connection)
    {
        var keywords = new List<SearchHotKeyword>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Keyword, SortOrder, Active, UpdatedAt
            FROM dbo.SearchHotKeywords
            ORDER BY SortOrder, Keyword
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            keywords.Add(new SearchHotKeyword
            {
                Id = reader.GetString(0),
                Keyword = reader.GetString(1),
                SortOrder = reader.GetInt32(2),
                Active = reader.GetBoolean(3),
                UpdatedAt = reader.GetDateTime(4)
            });
        }

        return keywords;
    }

    private async Task<List<CustomerFeedback>> LoadCustomerFeedbacksAsync(SqlConnection connection)
    {
        var feedbacks = new List<CustomerFeedback>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PrimaryCategoryId, SecondaryCategoryId, AnonymousName, AgeRange, DirectionText, CycleText,
                   Title, Summary, Content, EffectTags, CoverImageUrl, VideoUrl, SortOrder, Featured, Active, CreatedAt, UpdatedAt
            FROM dbo.CustomerFeedbacks
            ORDER BY SortOrder, UpdatedAt DESC, Id
            """;

        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                feedbacks.Add(new CustomerFeedback
                {
                    Id = reader.GetString(0),
                    PrimaryCategoryId = reader.GetString(1),
                    SecondaryCategoryId = reader.GetString(2),
                    AnonymousName = reader.GetString(3),
                    AgeRange = reader.GetString(4),
                    DirectionText = reader.GetString(5),
                    CycleText = reader.GetString(6),
                    Title = reader.GetString(7),
                    Summary = reader.GetString(8),
                    Content = reader.GetString(9),
                    EffectTags = reader.GetString(10),
                    CoverImageUrl = reader.GetString(11),
                    VideoUrl = reader.GetString(12),
                    SortOrder = reader.GetInt32(13),
                    Featured = reader.GetBoolean(14),
                    Active = reader.GetBoolean(15),
                    CreatedAt = reader.GetDateTime(16),
                    UpdatedAt = reader.GetDateTime(17),
                    CommonSymptomIds = [],
                    ExtraSymptomIds = []
                });
            }
        }

        if (feedbacks.Count == 0)
        {
            return feedbacks;
        }

        var byId = feedbacks.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        await using var linkCommand = connection.CreateCommand();
        linkCommand.CommandText = """
            SELECT FeedbackId, SymptomType, SymptomId
            FROM dbo.CustomerFeedbackSymptomLinks
            ORDER BY FeedbackId, SortOrder, Id
            """;

        await using var linkReader = await linkCommand.ExecuteReaderAsync();
        while (await linkReader.ReadAsync())
        {
            var feedbackId = linkReader.GetString(0);
            if (!byId.TryGetValue(feedbackId, out var feedback))
            {
                continue;
            }

            var symptomType = linkReader.GetString(1);
            var symptomId = linkReader.GetString(2);
            if (string.Equals(symptomType, "common", StringComparison.OrdinalIgnoreCase))
            {
                feedback.CommonSymptomIds.Add(symptomId);
            }
            else if (string.Equals(symptomType, "extra", StringComparison.OrdinalIgnoreCase))
            {
                feedback.ExtraSymptomIds.Add(symptomId);
            }
        }

        return feedbacks;
    }

    private async Task<List<PromotionApplication>> LoadPromotionApplicationsAsync(SqlConnection connection)
    {
        var applications = new List<PromotionApplication>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, MemberId, ApplicationType, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName,
                   Reason, [Status], ReviewedBy, ReviewNote, CreatedAt, ReviewedAt
            FROM dbo.PromotionApplications
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            applications.Add(new PromotionApplication
            {
                Id = reader.GetString(0),
                MemberId = reader.GetString(1),
                ApplicationType = reader.GetString(2),
                ProvinceCode = reader.GetString(3),
                ProvinceName = reader.GetString(4),
                CityCode = reader.GetString(5),
                CityName = reader.GetString(6),
                DistrictCode = reader.GetString(7),
                DistrictName = reader.GetString(8),
                Reason = reader.GetString(9),
                Status = reader.GetString(10),
                ReviewedBy = reader.GetString(11),
                ReviewNote = reader.GetString(12),
                CreatedAt = reader.GetDateTime(13),
                ReviewedAt = GetNullableDateTime(reader, 14)
            });
        }

        return applications;
    }

    private async Task<List<CommissionRecord>> LoadCommissionRecordsAsync(SqlConnection connection)
    {
        var records = new List<CommissionRecord>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PaymentId, FulfillmentId, SessionId, SourceMemberId, BeneficiaryMemberId, [Level], BeneficiaryRole,
                   ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName,
                   Amount, [Status], CreatedAt, AvailableAt, SettledAt, SettlementId
            FROM dbo.CommissionRecords
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            records.Add(new CommissionRecord
            {
                Id = reader.GetString(0),
                PaymentId = reader.GetString(1),
                FulfillmentId = reader.GetString(2),
                SessionId = reader.GetString(3),
                SourceMemberId = reader.GetString(4),
                BeneficiaryMemberId = reader.GetString(5),
                Level = reader.GetInt32(6),
                BeneficiaryRole = reader.GetString(7),
                ProvinceCode = reader.GetString(8),
                ProvinceName = reader.GetString(9),
                CityCode = reader.GetString(10),
                CityName = reader.GetString(11),
                DistrictCode = reader.GetString(12),
                DistrictName = reader.GetString(13),
                Amount = reader.GetDecimal(14),
                Status = reader.GetString(15),
                CreatedAt = reader.GetDateTime(16),
                AvailableAt = GetNullableDateTime(reader, 17),
                SettledAt = GetNullableDateTime(reader, 18),
                SettlementId = reader.GetString(19)
            });
        }

        return records;
    }

    private async Task<List<PointRecord>> LoadPointRecordsAsync(SqlConnection connection)
    {
        var records = new List<PointRecord>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PaymentId, SourceMemberId, BeneficiaryMemberId, Points, [Status], CreatedAt, AvailableAt
            FROM dbo.PointRecords
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            records.Add(new PointRecord
            {
                Id = reader.GetString(0),
                PaymentId = reader.GetString(1),
                SourceMemberId = reader.GetString(2),
                BeneficiaryMemberId = reader.GetString(3),
                Points = reader.GetInt32(4),
                Status = reader.GetString(5),
                CreatedAt = reader.GetDateTime(6),
                AvailableAt = GetNullableDateTime(reader, 7)
            });
        }

        return records;
    }

    private async Task<List<CommissionSettlement>> LoadCommissionSettlementsAsync(SqlConnection connection)
    {
        var settlements = new List<CommissionSettlement>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, BeneficiaryMemberId, TotalAmount, [Status], TransferredToWallet, WalletTransferredAt, WalletTransferRecordId, CreatedAt, CompletedAt
            FROM dbo.CommissionSettlements
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            settlements.Add(new CommissionSettlement
            {
                Id = reader.GetString(0),
                BeneficiaryMemberId = reader.GetString(1),
                TotalAmount = reader.GetDecimal(2),
                Status = reader.GetString(3),
                TransferredToWallet = reader.GetBoolean(4),
                WalletTransferredAt = GetNullableDateTime(reader, 5),
                WalletTransferRecordId = reader.GetString(6),
                CreatedAt = reader.GetDateTime(7),
                CompletedAt = GetNullableDateTime(reader, 8)
            });
        }

        return settlements;
    }

    private async Task<List<WalletAccount>> LoadWalletAccountsAsync(SqlConnection connection)
    {
        var accounts = new List<WalletAccount>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, MemberId, AvailableBalance, TotalInAmount, TotalOutAmount, CreatedAt, UpdatedAt
            FROM dbo.WalletAccounts
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            accounts.Add(new WalletAccount
            {
                Id = reader.GetString(0),
                MemberId = reader.GetString(1),
                AvailableBalance = reader.GetDecimal(2),
                TotalInAmount = reader.GetDecimal(3),
                TotalOutAmount = reader.GetDecimal(4),
                CreatedAt = reader.GetDateTime(5),
                UpdatedAt = reader.GetDateTime(6)
            });
        }

        return accounts;
    }

    private async Task<List<WalletTransaction>> LoadWalletTransactionsAsync(SqlConnection connection)
    {
        var records = new List<WalletTransaction>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, WalletAccountId, MemberId, [Type], Amount, BalanceAfter, Direction, ReferenceType, ReferenceId, Remark, CreatedAt
            FROM dbo.WalletTransactions
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            records.Add(new WalletTransaction
            {
                Id = reader.GetString(0),
                WalletAccountId = reader.GetString(1),
                MemberId = reader.GetString(2),
                Type = reader.GetString(3),
                Amount = reader.GetDecimal(4),
                BalanceAfter = reader.GetDecimal(5),
                Direction = reader.GetString(6),
                ReferenceType = reader.GetString(7),
                ReferenceId = reader.GetString(8),
                Remark = reader.GetString(9),
                CreatedAt = reader.GetDateTime(10)
            });
        }

        return records;
    }

    private async Task<List<WalletTransferRecord>> LoadWalletTransferRecordsAsync(SqlConnection connection)
    {
        var records = new List<WalletTransferRecord>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SettlementId, MemberId, WalletAccountId, WalletTransactionId, Amount, CreatedAt
            FROM dbo.WalletTransferRecords
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            records.Add(new WalletTransferRecord
            {
                Id = reader.GetString(0),
                SettlementId = reader.GetString(1),
                MemberId = reader.GetString(2),
                WalletAccountId = reader.GetString(3),
                WalletTransactionId = reader.GetString(4),
                Amount = reader.GetDecimal(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }

        return records;
    }

    private async Task<List<MediaAsset>> LoadMediaAssetsAsync(SqlConnection connection)
    {
        var assets = new List<MediaAsset>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SessionId, [Type], StorageUrl, CapturedAt, OperatorId
            FROM dbo.MediaAssets
            ORDER BY CapturedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            assets.Add(new MediaAsset
            {
                Id = reader.GetString(0),
                SessionId = reader.GetString(1),
                Type = reader.GetString(2),
                StorageUrl = reader.GetString(3),
                CapturedAt = reader.GetDateTime(4),
                OperatorId = reader.GetString(5)
            });
        }

        return assets;
    }

    private async Task<List<TherapyDiaryPost>> LoadTherapyDiaryPostsAsync(SqlConnection connection)
    {
        var posts = new List<TherapyDiaryPost>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, MemberId, SessionId, ContentText, Visibility, [Status], CreatedAt, UpdatedAt, DeletedAt
            FROM dbo.TherapyDiaryPosts
            ORDER BY CreatedAt DESC, Id DESC
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            posts.Add(new TherapyDiaryPost
            {
                Id = reader.GetString(0),
                MemberId = reader.GetString(1),
                SessionId = reader.GetString(2),
                ContentText = reader.GetString(3),
                Visibility = reader.GetString(4),
                Status = reader.GetString(5),
                CreatedAt = reader.GetDateTime(6),
                UpdatedAt = reader.GetDateTime(7),
                DeletedAt = reader.IsDBNull(8) ? null : reader.GetDateTime(8)
            });
        }

        return posts;
    }

    private async Task<List<TherapyDiaryAttachment>> LoadTherapyDiaryAttachmentsAsync(SqlConnection connection)
    {
        var attachments = new List<TherapyDiaryAttachment>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PostId, [Type], StorageUrl, SortOrder, DurationSeconds, CreatedAt
            FROM dbo.TherapyDiaryAttachments
            ORDER BY PostId, SortOrder, CreatedAt
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            attachments.Add(new TherapyDiaryAttachment
            {
                Id = reader.GetString(0),
                PostId = reader.GetString(1),
                Type = reader.GetString(2),
                StorageUrl = reader.GetString(3),
                SortOrder = reader.GetInt32(4),
                DurationSeconds = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }

        return attachments;
    }

    private async Task<List<TherapyDiaryComment>> LoadTherapyDiaryCommentsAsync(SqlConnection connection)
    {
        var comments = new List<TherapyDiaryComment>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PostId, AuthorRole, AuthorId, ContentText, [Status], CreatedAt, DeletedAt
            FROM dbo.TherapyDiaryComments
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            comments.Add(new TherapyDiaryComment
            {
                Id = reader.GetString(0),
                PostId = reader.GetString(1),
                AuthorRole = reader.GetString(2),
                AuthorId = reader.GetString(3),
                ContentText = reader.GetString(4),
                Status = reader.GetString(5),
                CreatedAt = reader.GetDateTime(6),
                DeletedAt = reader.IsDBNull(7) ? null : reader.GetDateTime(7)
            });
        }

        return comments;
    }

    private async Task<List<SignalMessage>> LoadSignalMessagesAsync(SqlConnection connection)
    {
        var messages = new List<SignalMessage>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Seq, SessionId, FromRole, ToRole, [Type], PayloadJson, CreatedAt
            FROM dbo.SignalMessages
            ORDER BY SessionId, Seq
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            messages.Add(new SignalMessage
            {
                Id = reader.GetString(0),
                Seq = reader.GetInt32(1),
                SessionId = reader.GetString(2),
                FromRole = reader.GetString(3),
                ToRole = reader.GetString(4),
                Type = reader.GetString(5),
                Payload = DeserializePayload(reader.GetString(6)),
                CreatedAt = reader.GetDateTime(7)
            });
        }

        return messages;
    }

    private static async Task<List<SessionChatAttachment>> LoadSessionChatAttachmentsAsync(SqlConnection connection, string messageId)
    {
        var attachments = new List<SessionChatAttachment>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, MessageId, [Type], StorageUrl, ThumbnailUrl, DurationSeconds, FileSizeBytes, SortOrder
            FROM dbo.SessionChatAttachments
            WHERE MessageId = @MessageId
            ORDER BY SortOrder, Id
            """;
        command.Parameters.Add(Parameter("@MessageId", messageId));

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            attachments.Add(new SessionChatAttachment
            {
                Id = reader.GetString(0),
                MessageId = reader.GetString(1),
                Type = reader.GetString(2),
                StorageUrl = reader.GetString(3),
                ThumbnailUrl = reader.GetString(4),
                DurationSeconds = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                FileSizeBytes = reader.IsDBNull(6) ? null : reader.GetInt64(6),
                SortOrder = reader.GetInt32(7)
            });
        }

        return attachments;
    }

    private async Task<List<ActionLog>> LoadActionLogsAsync(SqlConnection connection)
    {
        var logs = new List<ActionLog>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, [Action], PayloadJson, CreatedAt
            FROM dbo.ActionLogs
            ORDER BY CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            logs.Add(new ActionLog
            {
                Id = reader.GetString(0),
                Action = reader.GetString(1),
                Payload = DeserializeLogPayload(reader.GetString(2)),
                CreatedAt = reader.GetDateTime(3)
            });
        }

        return logs;
    }

    private MetaState BuildMetaState(PlatformState state)
    {
        return new MetaState
        {
            NextIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["primaryCategory"] = NextNumber(state.Categories.Select(item => item.Id), "cat-primary-"),
                ["secondaryCategory"] = NextNumber(
                    state.Categories.SelectMany(item => item.Children).Select(item => item.Id),
                    "cat-secondary-"),
                ["extraSymptom"] = NextNumber(
                    state.Categories.SelectMany(item => item.Children).SelectMany(item => item.ExtraSymptoms).Select(item => item.Id),
                    "extra-"),
                ["commonSymptom"] = NextNumber(
                    state.Categories.SelectMany(item => item.Children).SelectMany(item => item.CommonSymptoms).Select(item => item.Id),
                    "common-"),
                ["searchHotKeyword"] = NextNumber(state.SearchHotKeywords.Select(item => item.Id), "search-hot-"),
                ["customerFeedback"] = NextNumber(state.CustomerFeedbacks.Select(item => item.Id), "feedback-"),
                ["member"] = NextNumber(state.Members.Select(item => item.Id), "member-"),
                ["session"] = NextNumber(state.Sessions.Select(item => item.Id), "session-"),
                ["diagnosis"] = NextNumber(state.DiagnosisRecords.Select(item => item.Id), "diagnosis-"),
                ["plan"] = NextNumber(state.TherapyPlans.Select(item => item.Id), "plan-"),
                ["payment"] = NextNumber(state.PaymentOrders.Select(item => item.Id), "payment-"),
                ["fulfillment"] = NextNumber(state.FulfillmentOrders.Select(item => item.Id), "fulfillment-"),
                ["media"] = NextNumber(state.MediaAssets.Select(item => item.Id), "media-"),
                ["signal"] = NextNumber(state.SignalMessages.Select(item => item.Id), "signal-"),
                ["promotionApplication"] = NextNumber(state.PromotionApplications.Select(item => item.Id), "promotion-application-"),
                ["commission"] = NextNumber(state.CommissionRecords.Select(item => item.Id), "commission-"),
                ["point"] = NextNumber(state.PointRecords.Select(item => item.Id), "point-"),
                ["commissionSettlement"] = NextNumber(state.CommissionSettlements.Select(item => item.Id), "settlement-"),
                ["walletAccount"] = NextNumber(state.WalletAccounts.Select(item => item.Id), "wallet-account-"),
                ["walletTransaction"] = NextNumber(state.WalletTransactions.Select(item => item.Id), "wallet-transaction-"),
                ["walletTransfer"] = NextNumber(state.WalletTransferRecords.Select(item => item.Id), "wallet-transfer-"),
                ["productMedia"] = NextNumber(state.ProductMedia.Select(item => item.Id), "product-media-"),
                ["therapyDiaryPost"] = NextNumber(state.TherapyDiaryPosts.Select(item => item.Id), "diary-post-"),
                ["therapyDiaryAttachment"] = NextNumber(state.TherapyDiaryAttachments.Select(item => item.Id), "diary-attachment-"),
                ["therapyDiaryComment"] = NextNumber(state.TherapyDiaryComments.Select(item => item.Id), "diary-comment-")
            }
        };
    }

    private PlatformState? TryGetCachedState()
    {
        lock (_cacheLock)
        {
            return _cachedState is null ? null : CloneState(_cachedState);
        }
    }

    private void SetCachedState(PlatformState state)
    {
        lock (_cacheLock)
        {
            _cachedState = CloneState(state);
        }
        logger.LogInformation("StateStore cache refreshed.");
    }

    private void InvalidateCache()
    {
        lock (_cacheLock)
        {
            _cachedState = null;
        }
        logger.LogInformation("StateStore cache invalidated.");
    }

    private PlatformState CloneState(PlatformState state)
        => JsonSerializer.Deserialize<PlatformState>(
               JsonSerializer.Serialize(state, _jsonOptions),
               _jsonOptions)
           ?? throw new InvalidOperationException("Failed to clone platform state.");

    private static void EnsureMembershipDefaults(PlatformState state)
    {
        if (state.MembershipLevels.Count == 0)
        {
            state.MembershipLevels = SeedData.BuildMembershipLevels();
        }

        foreach (var level in state.MembershipLevels)
        {
            level.Discounts ??= [];
            foreach (var defaultDiscount in SeedData.BuildMembershipLevels()
                         .First(item => item.Key == level.Key).Discounts)
            {
                if (!level.Discounts.Any(item => string.Equals(item.CategoryKey, defaultDiscount.CategoryKey, StringComparison.OrdinalIgnoreCase)))
                {
                    level.Discounts.Add(new MemberCategoryDiscount
                    {
                        CategoryKey = defaultDiscount.CategoryKey,
                        CategoryLabel = defaultDiscount.CategoryLabel,
                        DiscountRate = defaultDiscount.DiscountRate
                    });
                }
            }
        }

        foreach (var member in state.Members)
        {
            if (string.IsNullOrWhiteSpace(member.LevelKey) ||
                !state.MembershipLevels.Any(item => string.Equals(item.Key, member.LevelKey, StringComparison.OrdinalIgnoreCase)))
            {
                member.LevelKey = "standard";
            }

            member.PromotionRole = string.IsNullOrWhiteSpace(member.PromotionRole) ? "normal_user" : member.PromotionRole;
            member.PromotionStatus = string.IsNullOrWhiteSpace(member.PromotionStatus) ? "inactive" : member.PromotionStatus;
            member.ProvinceCode ??= string.Empty;
            member.ProvinceName ??= string.Empty;
            member.CityCode ??= string.Empty;
            member.CityName ??= string.Empty;
            member.DistrictCode ??= string.Empty;
            member.DistrictName ??= string.Empty;
            member.InviteCode = string.IsNullOrWhiteSpace(member.InviteCode) ? GenerateInviteCode() : NormalizeInviteCode(member.InviteCode);
            member.ReferrerMemberId ??= string.Empty;
            member.CityAgentMemberId ??= string.Empty;
        }

        foreach (var category in state.Categories)
        {
            category.Description ??= string.Empty;
        }

        foreach (var child in state.Categories.SelectMany(item => item.Children))
        {
            child.Description ??= string.Empty;
            child.TongueImageUrl ??= string.Empty;
            child.TongueDescription ??= string.Empty;
            child.CommonSymptoms ??= [];
            child.ExtraSymptoms ??= [];
        }

        state.PromotionSettings ??= new PromotionSettings();
        if (state.PromotionSettings.PromoterCommissionRate <= 0)
        {
            state.PromotionSettings.PromoterCommissionRate = 12m;
        }

        if (state.PromotionSettings.CityAgentCommissionRate < 0)
        {
            state.PromotionSettings.CityAgentCommissionRate = 5m;
        }

        if (state.PromotionSettings.InvitePointsReward <= 0)
        {
            state.PromotionSettings.InvitePointsReward = 50;
        }

        state.PromotionApplications ??= [];
        state.CommissionRecords ??= [];
        state.PointRecords ??= [];
        state.CommissionSettlements ??= [];
        state.WalletAccounts ??= [];
        state.WalletTransactions ??= [];
        state.WalletTransferRecords ??= [];
        state.TherapyDiaryPosts ??= [];
        state.TherapyDiaryAttachments ??= [];
        state.TherapyDiaryComments ??= [];
        state.CustomerFeedbacks ??= [];
        foreach (var feedback in state.CustomerFeedbacks)
        {
            feedback.CommonSymptomIds ??= [];
            feedback.ExtraSymptomIds ??= [];
            feedback.AnonymousName ??= string.Empty;
            feedback.AgeRange ??= string.Empty;
            feedback.DirectionText ??= string.Empty;
            feedback.CycleText ??= string.Empty;
            feedback.Title ??= string.Empty;
            feedback.Summary ??= string.Empty;
            feedback.Content ??= string.Empty;
            feedback.EffectTags ??= string.Empty;
            feedback.CoverImageUrl ??= string.Empty;
            feedback.VideoUrl ??= string.Empty;
            feedback.CreatedAt = feedback.CreatedAt == default ? DateTime.UtcNow : feedback.CreatedAt;
            feedback.UpdatedAt = feedback.UpdatedAt == default ? feedback.CreatedAt : feedback.UpdatedAt;
        }
    }

    private static void EnsureSearchHotKeywordDefaults(PlatformState state)
    {
        state.SearchHotKeywords ??= [];
        if (state.SearchHotKeywords.Count == 0)
        {
            state.SearchHotKeywords = SeedData.BuildSearchHotKeywords();
            return;
        }

        state.SearchHotKeywords = state.SearchHotKeywords
            .Where(item => !string.IsNullOrWhiteSpace(item.Keyword))
            .GroupBy(item => item.Keyword.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(item => item.SortOrder).First())
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Keyword)
            .Select((item, index) =>
            {
                item.Keyword = item.Keyword.Trim();
                item.SortOrder = item.SortOrder <= 0 ? index + 1 : item.SortOrder;
                item.UpdatedAt = item.UpdatedAt == default ? DateTime.UtcNow : item.UpdatedAt;
                return item;
            })
            .ToList();
    }

    private static void EnsurePromotionSettlementConsistency(PlatformState state)
    {
        var fulfillmentByPaymentId = state.FulfillmentOrders
            .Where(item => !string.IsNullOrWhiteSpace(item.PaymentId))
            .GroupBy(item => item.PaymentId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.CreatedAt).First(), StringComparer.OrdinalIgnoreCase);

        foreach (var fulfillment in state.FulfillmentOrders)
        {
            var hasRewards = fulfillment.LevelOneCommissionAmount > 0 || fulfillment.LevelTwoCommissionAmount > 0 || fulfillment.PointsReward > 0;
            var isDelivered = fulfillment.DeliveredAt.HasValue || string.Equals(fulfillment.Status, "delivered", StringComparison.OrdinalIgnoreCase) || string.Equals(fulfillment.Status, "completed", StringComparison.OrdinalIgnoreCase);
            var isShipped = fulfillment.ShippedAt.HasValue || string.Equals(fulfillment.Status, "shipped", StringComparison.OrdinalIgnoreCase);

            if (isDelivered && string.Equals(fulfillment.Status, "shipped", StringComparison.OrdinalIgnoreCase))
            {
                fulfillment.Status = "delivered";
            }
            else if (!isDelivered && isShipped && string.Equals(fulfillment.Status, "paid_pending_ship", StringComparison.OrdinalIgnoreCase))
            {
                fulfillment.Status = "shipped";
            }

            fulfillment.PromotionSettlementStatus = hasRewards
                ? (isDelivered ? "settleable" : "frozen")
                : "none";
        }

        foreach (var payment in state.PaymentOrders)
        {
            var hasRewards = payment.LevelOneCommissionAmount > 0 || payment.LevelTwoCommissionAmount > 0 || payment.PointsReward > 0;
            var isDelivered = fulfillmentByPaymentId.TryGetValue(payment.Id, out var fulfillment) &&
                (fulfillment.DeliveredAt.HasValue || string.Equals(fulfillment.Status, "delivered", StringComparison.OrdinalIgnoreCase) || string.Equals(fulfillment.Status, "completed", StringComparison.OrdinalIgnoreCase));

            payment.PromotionSettlementStatus = hasRewards
                ? (isDelivered ? "settleable" : "frozen")
                : "none";
        }

        foreach (var record in state.CommissionRecords)
        {
            if (string.Equals(record.Status, "settled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(record.Status, "invalid", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var delivered = fulfillmentByPaymentId.TryGetValue(record.PaymentId, out var fulfillment) &&
                (fulfillment.DeliveredAt.HasValue || string.Equals(fulfillment.Status, "delivered", StringComparison.OrdinalIgnoreCase) || string.Equals(fulfillment.Status, "completed", StringComparison.OrdinalIgnoreCase));

            if (fulfillment is not null)
            {
                record.FulfillmentId = fulfillment.Id;
            }

            record.Status = delivered ? "settleable" : "frozen";
            record.AvailableAt = delivered ? fulfillment?.DeliveredAt : null;
        }

        foreach (var record in state.PointRecords)
        {
            if (string.Equals(record.Status, "invalid", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var delivered = fulfillmentByPaymentId.TryGetValue(record.PaymentId, out var fulfillment) &&
                (fulfillment.DeliveredAt.HasValue || string.Equals(fulfillment.Status, "delivered", StringComparison.OrdinalIgnoreCase) || string.Equals(fulfillment.Status, "completed", StringComparison.OrdinalIgnoreCase));

            record.Status = delivered ? "available" : "frozen";
            record.AvailableAt = delivered ? fulfillment?.DeliveredAt : null;
        }
    }

    public async Task<(WalletAccount WalletAccount, WalletTransferRecord TransferRecord, WalletTransaction WalletTransaction, CommissionSettlement Settlement)> TransferSettlementToWalletAsync(string memberId, string settlementId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var settlement = await QuerySingleCommissionSettlementAsync(connection, transaction, settlementId)
                ?? throw new KeyNotFoundException();

            if (!string.Equals(settlement.BeneficiaryMemberId, memberId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会员无法转入这张结算单。");
            }

            if (!string.Equals(settlement.Status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("只有已完成结算的结算单才可转入钱包。");
            }

            if (settlement.TransferredToWallet || !string.IsNullOrWhiteSpace(settlement.WalletTransferRecordId))
            {
                throw new InvalidOperationException("该结算单已转入钱包，请勿重复操作。");
            }

            var now = DateTime.UtcNow;
            var walletAccount = await GetOrCreateWalletAccountAsync(connection, transaction, memberId, now);
            walletAccount.AvailableBalance = decimal.Round(walletAccount.AvailableBalance + settlement.TotalAmount, 2);
            walletAccount.TotalInAmount = decimal.Round(walletAccount.TotalInAmount + settlement.TotalAmount, 2);
            walletAccount.UpdatedAt = now;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WalletAccounts
                SET AvailableBalance = @AvailableBalance,
                    TotalInAmount = @TotalInAmount,
                    UpdatedAt = @UpdatedAt
                WHERE Id = @Id
                """, [
                Parameter("@AvailableBalance", walletAccount.AvailableBalance),
                Parameter("@TotalInAmount", walletAccount.TotalInAmount),
                Parameter("@UpdatedAt", walletAccount.UpdatedAt),
                Parameter("@Id", walletAccount.Id)
            ]);

            var walletTransaction = await AppendWalletTransactionAsync(
                connection,
                transaction,
                walletAccount,
                "settlement_transfer_in",
                settlement.TotalAmount,
                "in",
                "commission_settlement",
                settlement.Id,
                "结算单整单转入钱包",
                now);

            var transferRecord = new WalletTransferRecord
            {
                Id = await GetNextEntityIdAsync(connection, transaction, "dbo.WalletTransferRecords", "Id", "wallet-transfer-"),
                SettlementId = settlement.Id,
                MemberId = memberId,
                WalletAccountId = walletAccount.Id,
                WalletTransactionId = walletTransaction.Id,
                Amount = settlement.TotalAmount,
                CreatedAt = now
            };

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WalletTransferRecords (Id, SettlementId, MemberId, WalletAccountId, WalletTransactionId, Amount, CreatedAt)
                VALUES (@Id, @SettlementId, @MemberId, @WalletAccountId, @WalletTransactionId, @Amount, @CreatedAt)
                """, [
                Parameter("@Id", transferRecord.Id),
                Parameter("@SettlementId", transferRecord.SettlementId),
                Parameter("@MemberId", transferRecord.MemberId),
                Parameter("@WalletAccountId", transferRecord.WalletAccountId),
                Parameter("@WalletTransactionId", transferRecord.WalletTransactionId),
                Parameter("@Amount", transferRecord.Amount),
                Parameter("@CreatedAt", transferRecord.CreatedAt)
            ]);

            settlement.TransferredToWallet = true;
            settlement.WalletTransferredAt = now;
            settlement.WalletTransferRecordId = transferRecord.Id;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.CommissionSettlements
                SET TransferredToWallet = 1,
                    WalletTransferredAt = @WalletTransferredAt,
                    WalletTransferRecordId = @WalletTransferRecordId
                WHERE Id = @Id
                """, [
                Parameter("@WalletTransferredAt", settlement.WalletTransferredAt),
                Parameter("@WalletTransferRecordId", settlement.WalletTransferRecordId),
                Parameter("@Id", settlement.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "wallet.transfer-settlement", new Dictionary<string, string>
            {
                ["memberId"] = memberId,
                ["settlementId"] = settlement.Id,
                ["walletTransferRecordId"] = transferRecord.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return (walletAccount, transferRecord, walletTransaction, settlement);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<(WalletAccount WalletAccount, WalletTransaction WalletTransaction)> RechargeWalletAsync(
        string memberId,
        decimal amount,
        string remark,
        string operatorName,
        string operatorId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            if (amount <= 0)
            {
                throw new InvalidOperationException("充值金额必须大于 0。");
            }

            var member = await QuerySingleMemberAsync(connection, transaction, """
                SELECT Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus, CityName, InviteCode, ReferrerMemberId, CityAgentMemberId, CreatedAt, [Role]
                FROM dbo.Members
                WHERE Id = @MemberId
                """, [Parameter("@MemberId", memberId)]) ?? throw new KeyNotFoundException();

            var now = DateTime.UtcNow;
            var normalizedRemark = EnsureDbText(remark, 300, "充值备注");
            var walletAccount = await GetOrCreateWalletAccountAsync(connection, transaction, member.Id, now);
            var beforeAvailableBalance = walletAccount.AvailableBalance;
            walletAccount.AvailableBalance = decimal.Round(walletAccount.AvailableBalance + amount, 2);
            walletAccount.TotalInAmount = decimal.Round(walletAccount.TotalInAmount + amount, 2);
            walletAccount.UpdatedAt = now;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WalletAccounts
                SET AvailableBalance = @AvailableBalance,
                    TotalInAmount = @TotalInAmount,
                    UpdatedAt = @UpdatedAt
                WHERE Id = @Id
                """, [
                Parameter("@AvailableBalance", walletAccount.AvailableBalance),
                Parameter("@TotalInAmount", walletAccount.TotalInAmount),
                Parameter("@UpdatedAt", walletAccount.UpdatedAt),
                Parameter("@Id", walletAccount.Id)
            ]);

            var walletTransaction = await AppendWalletTransactionAsync(
                connection,
                transaction,
                walletAccount,
                "admin_recharge",
                amount,
                "in",
                "admin_recharge",
                member.Id,
                string.IsNullOrWhiteSpace(normalizedRemark) ? "后台人工充值" : normalizedRemark,
                now);

            await InsertActionLogAsync(connection, transaction, "wallet.admin-recharge", new Dictionary<string, string>
            {
                ["memberId"] = member.Id,
                ["memberName"] = member.Name,
                ["operatorName"] = string.IsNullOrWhiteSpace(operatorName) ? "管理员" : operatorName.Trim(),
                ["operatorId"] = operatorId?.Trim() ?? string.Empty,
                ["beforeAvailableBalance"] = beforeAvailableBalance.ToString("0.##"),
                ["afterAvailableBalance"] = walletAccount.AvailableBalance.ToString("0.##"),
                ["amount"] = amount.ToString("0.##"),
                ["remark"] = string.IsNullOrWhiteSpace(normalizedRemark) ? "后台人工充值" : normalizedRemark,
                ["walletTransactionId"] = walletTransaction.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return (walletAccount, walletTransaction);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private static int NextNumber(IEnumerable<string> ids, string prefix)
    {
        var max = 0;
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (int.TryParse(id[prefix.Length..], out var value) && value > max)
            {
                max = value;
            }
        }

        return max + 1;
    }

    private static string CreateWechatOutTradeNo(string paymentId)
    {
        var compactPaymentId = new string(paymentId.Where(char.IsLetterOrDigit).ToArray());
        if (compactPaymentId.Length > 18)
        {
            compactPaymentId = compactPaymentId[^18..];
        }

        return $"WX{DateTimeOffset.UtcNow:yyyyMMddHHmmss}{compactPaymentId}{Random.Shared.Next(1000, 9999)}";
    }

    private Dictionary<string, object?> DeserializePayload(string json)
        => JsonSerializer.Deserialize<Dictionary<string, object?>>(json, _jsonOptions) ?? [];

    private Dictionary<string, string> DeserializeLogPayload(string json)
        => JsonSerializer.Deserialize<Dictionary<string, string>>(json, _jsonOptions) ?? [];

    private async Task<Dictionary<string, decimal>> LoadLevelDiscountMapAsync(SqlConnection connection, SqlTransaction transaction, string? levelKey)
    {
        var resolvedLevelKey = string.IsNullOrWhiteSpace(levelKey) ? "standard" : levelKey;
        var discounts = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT CategoryKey, DiscountRate
            FROM dbo.MemberCategoryDiscounts
            WHERE LevelKey = @LevelKey
            """;
        command.Parameters.Add(Parameter("@LevelKey", resolvedLevelKey));

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            discounts[reader.GetString(0)] = reader.GetDecimal(1);
        }

        if (discounts.Count == 0)
        {
            foreach (var discount in SeedData.BuildMembershipLevels()
                         .FirstOrDefault(item => item.Key == resolvedLevelKey)?.Discounts
                     ?? SeedData.BuildMembershipLevels().First(item => item.Key == "standard").Discounts)
            {
                discounts[discount.CategoryKey] = discount.DiscountRate;
            }
        }

        return discounts;
    }

    private async Task<(string Key, string Label)> LoadMembershipLevelSnapshotAsync(SqlConnection connection, SqlTransaction transaction, string? levelKey)
    {
        var resolvedLevelKey = string.IsNullOrWhiteSpace(levelKey) ? "standard" : levelKey;

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP 1 [Key], Label
            FROM dbo.MembershipLevels
            WHERE [Key] = @LevelKey
            """;
        command.Parameters.Add(Parameter("@LevelKey", resolvedLevelKey));

        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return (reader.GetString(0), reader.GetString(1));
        }

        var fallback = SeedData.BuildMembershipLevels().First(item => item.Key == "standard");
        return (fallback.Key, fallback.Label);
    }

    private static bool IsCommissionRole(string? promotionRole)
        => string.Equals(promotionRole, "promoter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(promotionRole, "city_agent", StringComparison.OrdinalIgnoreCase);

    private static string ResolvePromotionRoleLabel(string? promotionRole) => promotionRole switch
    {
        "promoter" => "专业推广员",
        "city_agent" => "城市代理商",
        _ => "普通用户"
    };
    private static string ResolveProductCategoryKey(string line)
    {
        if (line.Contains("滋补", StringComparison.OrdinalIgnoreCase))
        {
            return "tonic";
        }

        if (line.Contains("美食", StringComparison.OrdinalIgnoreCase))
        {
            return "food";
        }

        return "tea";
    }

    private static string? GetNullableString(SqlDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static DateTime? GetNullableDateTime(SqlDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);

    private async Task SyncNormalizedTablesAsync(SqlConnection connection, SqlTransaction transaction, PlatformState state)
    {
        await ClearNormalizedTablesAsync(connection, transaction);

        foreach (var member in state.Members)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.Members (
                    Id, Name, Phone, [Password], Gender, Birthday, LevelKey, PromotionRole, PromotionStatus,
                    ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, AddressDetail,
                    InviteCode, ReferrerMemberId, CityAgentMemberId,
                    WechatOpenId, WechatUnionId, WechatNickname, WechatAvatarUrl, WechatBoundAt,
                    CreatedAt, [Role])
                VALUES (
                    @Id, @Name, @Phone, @Password, @Gender, @Birthday, @LevelKey, @PromotionRole, @PromotionStatus,
                    @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @AddressDetail,
                    @InviteCode, @ReferrerMemberId, @CityAgentMemberId,
                    @WechatOpenId, @WechatUnionId, @WechatNickname, @WechatAvatarUrl, @WechatBoundAt,
                    @CreatedAt, @Role)
                """, [
                Parameter("@Id", member.Id),
                Parameter("@Name", member.Name),
                Parameter("@Phone", member.Phone),
                Parameter("@Password", member.Password),
                Parameter("@Gender", member.Gender),
                Parameter("@Birthday", member.Birthday),
                Parameter("@LevelKey", string.IsNullOrWhiteSpace(member.LevelKey) ? "standard" : member.LevelKey),
                Parameter("@PromotionRole", string.IsNullOrWhiteSpace(member.PromotionRole) ? "normal_user" : member.PromotionRole),
                Parameter("@PromotionStatus", string.IsNullOrWhiteSpace(member.PromotionStatus) ? "inactive" : member.PromotionStatus),
                Parameter("@ProvinceCode", member.ProvinceCode ?? string.Empty),
                Parameter("@ProvinceName", member.ProvinceName ?? string.Empty),
                Parameter("@CityCode", member.CityCode ?? string.Empty),
                Parameter("@CityName", member.CityName ?? string.Empty),
                Parameter("@DistrictCode", member.DistrictCode ?? string.Empty),
                Parameter("@DistrictName", member.DistrictName ?? string.Empty),
                Parameter("@AddressDetail", member.AddressDetail ?? string.Empty),
                Parameter("@InviteCode", string.IsNullOrWhiteSpace(member.InviteCode) ? GenerateInviteCode() : member.InviteCode),
                Parameter("@ReferrerMemberId", member.ReferrerMemberId ?? string.Empty),
                Parameter("@CityAgentMemberId", member.CityAgentMemberId ?? string.Empty),
                Parameter("@WechatOpenId", member.WechatOpenId ?? string.Empty),
                Parameter("@WechatUnionId", member.WechatUnionId ?? string.Empty),
                Parameter("@WechatNickname", member.WechatNickname ?? string.Empty),
                Parameter("@WechatAvatarUrl", member.WechatAvatarUrl ?? string.Empty),
                Parameter("@WechatBoundAt", member.WechatBoundAt),
                Parameter("@CreatedAt", member.CreatedAt),
                Parameter("@Role", member.Role)
            ]);
        }

        foreach (var level in state.MembershipLevels.OrderBy(item => item.SortOrder).ThenBy(item => item.Key))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.MembershipLevels ([Key], Label, Benefits, SortOrder)
                VALUES (@Key, @Label, @Benefits, @SortOrder)
                """, [
                Parameter("@Key", level.Key),
                Parameter("@Label", level.Label),
                Parameter("@Benefits", level.Benefits),
                Parameter("@SortOrder", level.SortOrder)
            ]);

            foreach (var discount in level.Discounts)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.MemberCategoryDiscounts (LevelKey, CategoryKey, CategoryLabel, DiscountRate)
                    VALUES (@LevelKey, @CategoryKey, @CategoryLabel, @DiscountRate)
                    """, [
                    Parameter("@LevelKey", level.Key),
                    Parameter("@CategoryKey", discount.CategoryKey),
                    Parameter("@CategoryLabel", discount.CategoryLabel),
                    Parameter("@DiscountRate", discount.DiscountRate)
                ]);
            }
        }

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.PromotionSettings (Id, PromoterCommissionRate, CityAgentCommissionRate, InvitePointsReward, SettlementDelayDays, UpdatedAt)
            VALUES (1, @PromoterCommissionRate, @CityAgentCommissionRate, @InvitePointsReward, @SettlementDelayDays, @UpdatedAt)
            """, [
            Parameter("@PromoterCommissionRate", state.PromotionSettings.PromoterCommissionRate),
            Parameter("@CityAgentCommissionRate", state.PromotionSettings.CityAgentCommissionRate),
            Parameter("@InvitePointsReward", state.PromotionSettings.InvitePointsReward),
            Parameter("@SettlementDelayDays", state.PromotionSettings.SettlementDelayDays),
            Parameter("@UpdatedAt", state.PromotionSettings.UpdatedAt)
        ]);

        foreach (var keyword in state.SearchHotKeywords.OrderBy(item => item.SortOrder).ThenBy(item => item.Keyword))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SearchHotKeywords (Id, Keyword, SortOrder, Active, UpdatedAt)
                VALUES (@Id, @Keyword, @SortOrder, @Active, @UpdatedAt)
                """, [
                Parameter("@Id", keyword.Id),
                Parameter("@Keyword", keyword.Keyword),
                Parameter("@SortOrder", keyword.SortOrder),
                Parameter("@Active", keyword.Active),
                Parameter("@UpdatedAt", keyword.UpdatedAt)
            ]);
        }

        foreach (var consultant in state.Consultants)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.Consultants (Id, Name, Account, [Password], [Role], [Status])
                VALUES (@Id, @Name, @Account, @Password, @Role, @Status)
                """, [
                Parameter("@Id", consultant.Id),
                Parameter("@Name", consultant.Name),
                Parameter("@Account", consultant.Account),
                Parameter("@Password", consultant.Password),
                Parameter("@Role", consultant.Role),
                Parameter("@Status", consultant.Status)
            ]);
        }

        foreach (var admin in state.Admins)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.AdminUsers (Id, Name, Account, [Password], [Role])
                VALUES (@Id, @Name, @Account, @Password, @Role)
                """, [
                Parameter("@Id", admin.Id),
                Parameter("@Name", admin.Name),
                Parameter("@Account", admin.Account),
                Parameter("@Password", admin.Password),
                Parameter("@Role", admin.Role)
            ]);
        }

        foreach (var category in state.Categories)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SyndromeCategories (Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active)
                VALUES (@Id, @Name, @SortOrder, @Description, @LogoImageUrl, @HomeGroup, @FunctionDescriptionEnabled, @FunctionDescriptionHtml, @Active)
                """, [
                Parameter("@Id", category.Id),
                Parameter("@Name", category.Name),
                Parameter("@SortOrder", category.SortOrder),
                Parameter("@Description", category.Description ?? string.Empty),
                Parameter("@LogoImageUrl", category.LogoImageUrl ?? string.Empty),
                Parameter("@HomeGroup", string.IsNullOrWhiteSpace(category.HomeGroup) ? "common_disease" : category.HomeGroup),
                Parameter("@FunctionDescriptionEnabled", category.FunctionDescriptionEnabled),
                Parameter("@FunctionDescriptionHtml", category.FunctionDescriptionHtml ?? string.Empty),
                Parameter("@Active", category.Active)
            ]);

            foreach (var child in category.Children)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.SyndromeChildCategories (Id, CategoryId, Name, SortOrder, Description, TongueImageUrl, TongueDescription, Active)
                    VALUES (@Id, @CategoryId, @Name, @SortOrder, @Description, @TongueImageUrl, @TongueDescription, @Active)
                    """, [
                    Parameter("@Id", child.Id),
                    Parameter("@CategoryId", category.Id),
                    Parameter("@Name", child.Name),
                    Parameter("@SortOrder", child.SortOrder),
                    Parameter("@Description", child.Description ?? string.Empty),
                    Parameter("@TongueImageUrl", child.TongueImageUrl ?? string.Empty),
                    Parameter("@TongueDescription", child.TongueDescription ?? string.Empty),
                    Parameter("@Active", child.Active)
                ]);

                foreach (var commonSymptom in child.CommonSymptoms.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.CommonSymptoms (Id, SecondaryCategoryId, Name, Active, SortOrder, Remark)
                        VALUES (@Id, @SecondaryCategoryId, @Name, @Active, @SortOrder, @Remark)
                        """, [
                        Parameter("@Id", commonSymptom.Id),
                        Parameter("@SecondaryCategoryId", child.Id),
                        Parameter("@Name", commonSymptom.Name),
                        Parameter("@Active", commonSymptom.Active),
                        Parameter("@SortOrder", commonSymptom.SortOrder),
                        Parameter("@Remark", commonSymptom.Remark)
                    ]);
                }

                foreach (var extraSymptom in child.ExtraSymptoms.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.ExtraSymptoms (Id, SecondaryCategoryId, Name, Active, SortOrder, Remark)
                        VALUES (@Id, @SecondaryCategoryId, @Name, @Active, @SortOrder, @Remark)
                        """, [
                        Parameter("@Id", extraSymptom.Id),
                        Parameter("@SecondaryCategoryId", child.Id),
                        Parameter("@Name", extraSymptom.Name),
                        Parameter("@Active", extraSymptom.Active),
                        Parameter("@SortOrder", extraSymptom.SortOrder),
                        Parameter("@Remark", extraSymptom.Remark)
                    ]);
                }
            }
        }

        foreach (var feedback in state.CustomerFeedbacks.OrderBy(item => item.SortOrder).ThenByDescending(item => item.UpdatedAt).ThenBy(item => item.Id))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.CustomerFeedbacks (
                    Id, PrimaryCategoryId, SecondaryCategoryId, AnonymousName, AgeRange, DirectionText, CycleText,
                    Title, Summary, Content, EffectTags, CoverImageUrl, VideoUrl, SortOrder, Featured, Active, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @PrimaryCategoryId, @SecondaryCategoryId, @AnonymousName, @AgeRange, @DirectionText, @CycleText,
                    @Title, @Summary, @Content, @EffectTags, @CoverImageUrl, @VideoUrl, @SortOrder, @Featured, @Active, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", feedback.Id),
                Parameter("@PrimaryCategoryId", feedback.PrimaryCategoryId),
                Parameter("@SecondaryCategoryId", feedback.SecondaryCategoryId),
                Parameter("@AnonymousName", feedback.AnonymousName),
                Parameter("@AgeRange", feedback.AgeRange ?? string.Empty),
                Parameter("@DirectionText", feedback.DirectionText ?? string.Empty),
                Parameter("@CycleText", feedback.CycleText ?? string.Empty),
                Parameter("@Title", feedback.Title),
                Parameter("@Summary", feedback.Summary ?? string.Empty),
                Parameter("@Content", feedback.Content),
                Parameter("@EffectTags", feedback.EffectTags ?? string.Empty),
                Parameter("@CoverImageUrl", feedback.CoverImageUrl ?? string.Empty),
                Parameter("@VideoUrl", feedback.VideoUrl ?? string.Empty),
                Parameter("@SortOrder", feedback.SortOrder),
                Parameter("@Featured", feedback.Featured),
                Parameter("@Active", feedback.Active),
                Parameter("@CreatedAt", feedback.CreatedAt == default ? DateTime.UtcNow : feedback.CreatedAt),
                Parameter("@UpdatedAt", feedback.UpdatedAt == default ? DateTime.UtcNow : feedback.UpdatedAt)
            ]);

            var linkSortOrder = 1;
            foreach (var commonSymptomId in feedback.CommonSymptomIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.CustomerFeedbackSymptomLinks (FeedbackId, SymptomType, SymptomId, SortOrder)
                    VALUES (@FeedbackId, @SymptomType, @SymptomId, @SortOrder)
                    """, [
                    Parameter("@FeedbackId", feedback.Id),
                    Parameter("@SymptomType", "common"),
                    Parameter("@SymptomId", commonSymptomId),
                    Parameter("@SortOrder", linkSortOrder++)
                ]);
            }

            foreach (var extraSymptomId in feedback.ExtraSymptomIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.CustomerFeedbackSymptomLinks (FeedbackId, SymptomType, SymptomId, SortOrder)
                    VALUES (@FeedbackId, @SymptomType, @SymptomId, @SortOrder)
                    """, [
                    Parameter("@FeedbackId", feedback.Id),
                    Parameter("@SymptomType", "extra"),
                    Parameter("@SymptomId", extraSymptomId),
                    Parameter("@SortOrder", linkSortOrder++)
                ]);
            }
        }

        foreach (var product in state.Products)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.Products (
                    Id, Sku, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
                    HomeRecommended, HomeRecommendSortOrder, HomeRecommendBadge, HomeRecommendText,
                    Active, CreatedAt
                )
                VALUES (
                    @Id, @Sku, @Name, @Line, @Price, @BaseSalesCount, @SortOrder, @PrimaryCategoryId, @SecondaryCategoryId, @SuitableFor, @Contraindications,
                    @HomeRecommended, @HomeRecommendSortOrder, @HomeRecommendBadge, @HomeRecommendText,
                    @Active, @CreatedAt
                )
                """, [
                Parameter("@Id", product.Id),
                Parameter("@Sku", product.Sku),
                Parameter("@Name", product.Name),
                Parameter("@Line", product.Line),
                Parameter("@Price", product.Price),
                Parameter("@BaseSalesCount", product.BaseSalesCount),
                Parameter("@SortOrder", product.SortOrder),
                Parameter("@PrimaryCategoryId", product.PrimaryCategoryId),
                Parameter("@SecondaryCategoryId", product.SecondaryCategoryId),
                Parameter("@SuitableFor", product.SuitableFor),
                Parameter("@Contraindications", product.Contraindications),
                Parameter("@HomeRecommended", product.HomeRecommended),
                Parameter("@HomeRecommendSortOrder", product.HomeRecommendSortOrder),
                Parameter("@HomeRecommendBadge", product.HomeRecommendBadge),
                Parameter("@HomeRecommendText", product.HomeRecommendText),
                Parameter("@Active", product.Active),
                Parameter("@CreatedAt", product.CreatedAt)
            ]);

            foreach (var tag in product.Tags)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.ProductTags (ProductId, Tag)
                    VALUES (@ProductId, @Tag)
                    """, [
                    Parameter("@ProductId", product.Id),
                    Parameter("@Tag", tag)
                ]);
            }

            foreach (var extraSymptomId in product.ExtraSymptomIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.ProductExtraSymptoms (ProductId, ExtraSymptomId)
                    VALUES (@ProductId, @ExtraSymptomId)
                    """, [
                    Parameter("@ProductId", product.Id),
                    Parameter("@ExtraSymptomId", extraSymptomId)
                ]);
            }
        }

        foreach (var media in state.ProductMedia.OrderBy(item => item.ProductId).ThenBy(item => item.SortOrder).ThenBy(item => item.CreatedAt))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ProductMedia (Id, ProductId, MediaType, StorageUrl, SortOrder, IsCover, CreatedAt)
                VALUES (@Id, @ProductId, @MediaType, @StorageUrl, @SortOrder, @IsCover, @CreatedAt)
                """, [
                Parameter("@Id", media.Id),
                Parameter("@ProductId", media.ProductId),
                Parameter("@MediaType", media.MediaType),
                Parameter("@StorageUrl", media.StorageUrl),
                Parameter("@SortOrder", media.SortOrder),
                Parameter("@IsCover", media.IsCover),
                Parameter("@CreatedAt", media.CreatedAt)
            ]);
        }

        foreach (var session in state.Sessions)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ConsultationSessions (
                    Id, SessionNo, MemberId, ConsultantId, ServiceMode, IntakeNotes, [Status], QueuedAt, LastMemberHeartbeatAt, AcceptedAt, EndedAt,
                    WaitDurationSeconds, CallDurationSeconds, RecordingStatus, PlanId, PaymentId, FulfillmentId
                )
                VALUES (
                    @Id, @SessionNo, @MemberId, @ConsultantId, @ServiceMode, @IntakeNotes, @Status, @QueuedAt, @LastMemberHeartbeatAt, @AcceptedAt, @EndedAt,
                    @WaitDurationSeconds, @CallDurationSeconds, @RecordingStatus, @PlanId, @PaymentId, @FulfillmentId
                )
                """, [
                Parameter("@Id", session.Id),
                Parameter("@SessionNo", session.SessionNo),
                Parameter("@MemberId", session.MemberId),
                Parameter("@ConsultantId", session.ConsultantId),
                Parameter("@ServiceMode", session.ServiceMode),
                Parameter("@IntakeNotes", session.IntakeNotes),
                Parameter("@Status", session.Status),
                Parameter("@QueuedAt", session.QueuedAt),
                Parameter("@LastMemberHeartbeatAt", session.LastMemberHeartbeatAt),
                Parameter("@AcceptedAt", session.AcceptedAt),
                Parameter("@EndedAt", session.EndedAt),
                Parameter("@WaitDurationSeconds", session.WaitDurationSeconds),
                Parameter("@CallDurationSeconds", session.CallDurationSeconds),
                Parameter("@RecordingStatus", session.RecordingStatus),
                Parameter("@PlanId", session.PlanId),
                Parameter("@PaymentId", session.PaymentId),
                Parameter("@FulfillmentId", session.FulfillmentId)
            ]);
        }

        foreach (var diagnosis in state.DiagnosisRecords)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.DiagnosisRecords (
                    Id, SessionId, PrimaryCategoryId, SecondaryCategoryId, ExtraSymptoms, OtherIssues, ConsultantNotes, UpdatedAt
                )
                VALUES (
                    @Id, @SessionId, @PrimaryCategoryId, @SecondaryCategoryId, @ExtraSymptoms, @OtherIssues, @ConsultantNotes, @UpdatedAt
                )
                """, [
                Parameter("@Id", diagnosis.Id),
                Parameter("@SessionId", diagnosis.SessionId),
                Parameter("@PrimaryCategoryId", diagnosis.PrimaryCategoryId),
                Parameter("@SecondaryCategoryId", diagnosis.SecondaryCategoryId),
                Parameter("@ExtraSymptoms", diagnosis.ExtraSymptoms),
                Parameter("@OtherIssues", diagnosis.OtherIssues),
                Parameter("@ConsultantNotes", diagnosis.ConsultantNotes),
                Parameter("@UpdatedAt", diagnosis.UpdatedAt)
            ]);

            foreach (var submitted in diagnosis.SubmittedSymptoms)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.SubmittedSymptomRecords (
                        Id, DiagnosisId, PrimaryCategoryId, PrimaryName, SecondaryCategoryId, SecondaryName, SubmittedAt
                    )
                    VALUES (
                        @Id, @DiagnosisId, @PrimaryCategoryId, @PrimaryName, @SecondaryCategoryId, @SecondaryName, @SubmittedAt
                    )
                    """, [
                    Parameter("@Id", submitted.Id),
                    Parameter("@DiagnosisId", diagnosis.Id),
                    Parameter("@PrimaryCategoryId", submitted.PrimaryCategoryId),
                    Parameter("@PrimaryName", submitted.PrimaryName),
                    Parameter("@SecondaryCategoryId", submitted.SecondaryCategoryId),
                    Parameter("@SecondaryName", submitted.SecondaryName),
                    Parameter("@SubmittedAt", submitted.SubmittedAt)
                ]);

                foreach (var symptom in submitted.Symptoms)
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.SubmittedSymptomRecordItems (SubmittedSymptomRecordId, Symptom)
                        VALUES (@SubmittedSymptomRecordId, @Symptom)
                        """, [
                        Parameter("@SubmittedSymptomRecordId", submitted.Id),
                        Parameter("@Symptom", symptom)
                    ]);
                }
            }
        }

        foreach (var plan in state.TherapyPlans)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TherapyPlans (
                    Id, SessionId, DailyPrice, Days, TotalPrice, Precautions, PaymentDeadline, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @SessionId, @DailyPrice, @Days, @TotalPrice, @Precautions, @PaymentDeadline, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", plan.Id),
                Parameter("@SessionId", plan.SessionId),
                Parameter("@DailyPrice", plan.DailyPrice),
                Parameter("@Days", plan.Days),
                Parameter("@TotalPrice", plan.TotalPrice),
                Parameter("@Precautions", plan.Precautions),
                Parameter("@PaymentDeadline", plan.PaymentDeadline),
                Parameter("@CreatedAt", plan.CreatedAt),
                Parameter("@UpdatedAt", plan.UpdatedAt)
            ]);

            foreach (var item in plan.PlanItems)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.PlanItems (
                        PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate, Quantity, Days, DiscountAmount, Subtotal
                    )
                    VALUES (
                        @PlanId, @ProductId, @ProductName, @Sku, @Line, @ProductRole, @OriginalUnitPrice, @UnitPrice, @DiscountRate, @Quantity, @Days, @DiscountAmount, @Subtotal
                    )
                    """, [
                    Parameter("@PlanId", plan.Id),
                    Parameter("@ProductId", item.ProductId),
                    Parameter("@ProductName", item.ProductName),
                    Parameter("@Sku", item.Sku),
                    Parameter("@Line", item.Line),
                    Parameter("@ProductRole", item.ProductRole),
                    Parameter("@OriginalUnitPrice", item.OriginalUnitPrice),
                    Parameter("@UnitPrice", item.UnitPrice),
                    Parameter("@DiscountRate", item.DiscountRate),
                    Parameter("@Quantity", item.Quantity),
                    Parameter("@Days", item.Days),
                    Parameter("@DiscountAmount", item.DiscountAmount),
                    Parameter("@Subtotal", item.Subtotal)
                ]);
            }
        }

        foreach (var payment in state.PaymentOrders)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.PaymentOrders (
                    Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                    MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                    LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                    WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                    PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                    [Status], CreatedAt, PaidAt
                )
                VALUES (
                    @Id, @SessionId, @MemberId, @PlanId, @PayableAmount, @Amount, @AdjustmentAmount, @OriginalAmount, @DiscountAmount, @MemberLevelKey, @MemberLevelLabel,
                    @MemberPromotionRole, @MemberPromotionRoleLabel, @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @ReferrerMemberId, @CityAgentMemberId,
                    @LevelOneCommissionAmount, @LevelTwoCommissionAmount, @PointsReward, @PromotionSettlementStatus,
                    @WalletUsedAmount, @ExternalPayAmount, @WalletPaymentSelected,
                    @PaymentChannel, @WechatOutTradeNo, @WechatPrepayId, @WechatTransactionId, @WechatPayStatus, @WechatPaidAt,
                    @Status, @CreatedAt, @PaidAt
                )
                """, [
                Parameter("@Id", payment.Id),
                Parameter("@SessionId", payment.SessionId),
                Parameter("@MemberId", payment.MemberId),
                Parameter("@PlanId", payment.PlanId),
                Parameter("@PayableAmount", payment.PayableAmount),
                Parameter("@Amount", payment.Amount),
                Parameter("@AdjustmentAmount", payment.AdjustmentAmount),
                Parameter("@OriginalAmount", payment.OriginalAmount),
                Parameter("@DiscountAmount", payment.DiscountAmount),
                Parameter("@MemberLevelKey", payment.MemberLevelKey),
                Parameter("@MemberLevelLabel", payment.MemberLevelLabel),
                Parameter("@MemberPromotionRole", payment.MemberPromotionRole),
                Parameter("@MemberPromotionRoleLabel", payment.MemberPromotionRoleLabel),
                Parameter("@ProvinceCode", payment.ProvinceCode),
                Parameter("@ProvinceName", payment.ProvinceName),
                Parameter("@CityCode", payment.CityCode),
                Parameter("@CityName", payment.CityName),
                Parameter("@DistrictCode", payment.DistrictCode),
                Parameter("@DistrictName", payment.DistrictName),
                Parameter("@ReferrerMemberId", payment.ReferrerMemberId),
                Parameter("@CityAgentMemberId", payment.CityAgentMemberId),
                Parameter("@LevelOneCommissionAmount", payment.LevelOneCommissionAmount),
                Parameter("@LevelTwoCommissionAmount", payment.LevelTwoCommissionAmount),
                Parameter("@PointsReward", payment.PointsReward),
                Parameter("@PromotionSettlementStatus", payment.PromotionSettlementStatus),
                Parameter("@WalletUsedAmount", payment.WalletUsedAmount),
                Parameter("@ExternalPayAmount", payment.ExternalPayAmount),
                Parameter("@WalletPaymentSelected", payment.WalletPaymentSelected),
                Parameter("@PaymentChannel", payment.PaymentChannel),
                Parameter("@WechatOutTradeNo", payment.WechatOutTradeNo),
                Parameter("@WechatPrepayId", payment.WechatPrepayId),
                Parameter("@WechatTransactionId", payment.WechatTransactionId),
                Parameter("@WechatPayStatus", payment.WechatPayStatus),
                Parameter("@WechatPaidAt", payment.WechatPaidAt),
                Parameter("@Status", payment.Status),
                Parameter("@CreatedAt", payment.CreatedAt),
                Parameter("@PaidAt", payment.PaidAt)
            ]);
        }

        foreach (var fulfillment in state.FulfillmentOrders)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.FulfillmentOrders (
                    Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                    MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                    LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                    WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                    PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                    [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                )
                VALUES (
                    @Id, @SessionId, @PaymentId, @MemberId, @PayableAmount, @ActualAmount, @AdjustmentAmount, @OriginalAmount, @DiscountAmount, @MemberLevelKey, @MemberLevelLabel,
                    @MemberPromotionRole, @MemberPromotionRoleLabel, @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @ReferrerMemberId, @CityAgentMemberId,
                    @LevelOneCommissionAmount, @LevelTwoCommissionAmount, @PointsReward, @PromotionSettlementStatus,
                    @WalletUsedAmount, @ExternalPayAmount, @WalletPaymentSelected,
                    @PaymentChannel, @WechatOutTradeNo, @WechatPrepayId, @WechatTransactionId, @WechatPayStatus, @WechatPaidAt,
                    @Status, @Carrier, @TrackingNo, @ShippedAt, @DeliveredAt, @CreatedAt
                )
                """, [
                Parameter("@Id", fulfillment.Id),
                Parameter("@SessionId", fulfillment.SessionId),
                Parameter("@PaymentId", fulfillment.PaymentId),
                Parameter("@MemberId", fulfillment.MemberId),
                Parameter("@PayableAmount", fulfillment.PayableAmount),
                Parameter("@ActualAmount", fulfillment.ActualAmount),
                Parameter("@AdjustmentAmount", fulfillment.AdjustmentAmount),
                Parameter("@OriginalAmount", fulfillment.OriginalAmount),
                Parameter("@DiscountAmount", fulfillment.DiscountAmount),
                Parameter("@MemberLevelKey", fulfillment.MemberLevelKey),
                Parameter("@MemberLevelLabel", fulfillment.MemberLevelLabel),
                Parameter("@MemberPromotionRole", fulfillment.MemberPromotionRole),
                Parameter("@MemberPromotionRoleLabel", fulfillment.MemberPromotionRoleLabel),
                Parameter("@ProvinceCode", fulfillment.ProvinceCode),
                Parameter("@ProvinceName", fulfillment.ProvinceName),
                Parameter("@CityCode", fulfillment.CityCode),
                Parameter("@CityName", fulfillment.CityName),
                Parameter("@DistrictCode", fulfillment.DistrictCode),
                Parameter("@DistrictName", fulfillment.DistrictName),
                Parameter("@ReferrerMemberId", fulfillment.ReferrerMemberId),
                Parameter("@CityAgentMemberId", fulfillment.CityAgentMemberId),
                Parameter("@LevelOneCommissionAmount", fulfillment.LevelOneCommissionAmount),
                Parameter("@LevelTwoCommissionAmount", fulfillment.LevelTwoCommissionAmount),
                Parameter("@PointsReward", fulfillment.PointsReward),
                Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                Parameter("@WalletUsedAmount", fulfillment.WalletUsedAmount),
                Parameter("@ExternalPayAmount", fulfillment.ExternalPayAmount),
                Parameter("@WalletPaymentSelected", fulfillment.WalletPaymentSelected),
                Parameter("@PaymentChannel", fulfillment.PaymentChannel),
                Parameter("@WechatOutTradeNo", fulfillment.WechatOutTradeNo),
                Parameter("@WechatPrepayId", fulfillment.WechatPrepayId),
                Parameter("@WechatTransactionId", fulfillment.WechatTransactionId),
                Parameter("@WechatPayStatus", fulfillment.WechatPayStatus),
                Parameter("@WechatPaidAt", fulfillment.WechatPaidAt),
                Parameter("@Status", fulfillment.Status),
                Parameter("@Carrier", fulfillment.Carrier),
                Parameter("@TrackingNo", fulfillment.TrackingNo),
                Parameter("@ShippedAt", fulfillment.ShippedAt),
                Parameter("@DeliveredAt", fulfillment.DeliveredAt),
                Parameter("@CreatedAt", fulfillment.CreatedAt)
            ]);
        }

        foreach (var application in state.PromotionApplications)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.PromotionApplications (Id, MemberId, ApplicationType, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, Reason, [Status], ReviewedBy, ReviewNote, CreatedAt, ReviewedAt)
                VALUES (@Id, @MemberId, @ApplicationType, @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName, @Reason, @Status, @ReviewedBy, @ReviewNote, @CreatedAt, @ReviewedAt)
                """, [
                Parameter("@Id", application.Id),
                Parameter("@MemberId", application.MemberId),
                Parameter("@ApplicationType", application.ApplicationType),
                Parameter("@ProvinceCode", application.ProvinceCode),
                Parameter("@ProvinceName", application.ProvinceName),
                Parameter("@CityCode", application.CityCode),
                Parameter("@CityName", application.CityName),
                Parameter("@DistrictCode", application.DistrictCode),
                Parameter("@DistrictName", application.DistrictName),
                Parameter("@Reason", application.Reason),
                Parameter("@Status", application.Status),
                Parameter("@ReviewedBy", application.ReviewedBy),
                Parameter("@ReviewNote", application.ReviewNote),
                Parameter("@CreatedAt", application.CreatedAt),
                Parameter("@ReviewedAt", application.ReviewedAt)
            ]);
        }

        foreach (var settlement in state.CommissionSettlements)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.CommissionSettlements (Id, BeneficiaryMemberId, TotalAmount, [Status], TransferredToWallet, WalletTransferredAt, WalletTransferRecordId, CreatedAt, CompletedAt)
                VALUES (@Id, @BeneficiaryMemberId, @TotalAmount, @Status, @TransferredToWallet, @WalletTransferredAt, @WalletTransferRecordId, @CreatedAt, @CompletedAt)
                """, [
                Parameter("@Id", settlement.Id),
                Parameter("@BeneficiaryMemberId", settlement.BeneficiaryMemberId),
                Parameter("@TotalAmount", settlement.TotalAmount),
                Parameter("@Status", settlement.Status),
                Parameter("@TransferredToWallet", settlement.TransferredToWallet),
                Parameter("@WalletTransferredAt", settlement.WalletTransferredAt),
                Parameter("@WalletTransferRecordId", settlement.WalletTransferRecordId),
                Parameter("@CreatedAt", settlement.CreatedAt),
                Parameter("@CompletedAt", settlement.CompletedAt)
            ]);
        }

        foreach (var account in state.WalletAccounts)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WalletAccounts (Id, MemberId, AvailableBalance, TotalInAmount, TotalOutAmount, CreatedAt, UpdatedAt)
                VALUES (@Id, @MemberId, @AvailableBalance, @TotalInAmount, @TotalOutAmount, @CreatedAt, @UpdatedAt)
                """, [
                Parameter("@Id", account.Id),
                Parameter("@MemberId", account.MemberId),
                Parameter("@AvailableBalance", account.AvailableBalance),
                Parameter("@TotalInAmount", account.TotalInAmount),
                Parameter("@TotalOutAmount", account.TotalOutAmount),
                Parameter("@CreatedAt", account.CreatedAt),
                Parameter("@UpdatedAt", account.UpdatedAt)
            ]);
        }

        foreach (var record in state.WalletTransferRecords)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WalletTransferRecords (Id, SettlementId, MemberId, WalletAccountId, WalletTransactionId, Amount, CreatedAt)
                VALUES (@Id, @SettlementId, @MemberId, @WalletAccountId, @WalletTransactionId, @Amount, @CreatedAt)
                """, [
                Parameter("@Id", record.Id),
                Parameter("@SettlementId", record.SettlementId),
                Parameter("@MemberId", record.MemberId),
                Parameter("@WalletAccountId", record.WalletAccountId),
                Parameter("@WalletTransactionId", record.WalletTransactionId),
                Parameter("@Amount", record.Amount),
                Parameter("@CreatedAt", record.CreatedAt)
            ]);
        }

        foreach (var record in state.WalletTransactions)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WalletTransactions (Id, WalletAccountId, MemberId, [Type], Amount, BalanceAfter, Direction, ReferenceType, ReferenceId, Remark, CreatedAt)
                VALUES (@Id, @WalletAccountId, @MemberId, @Type, @Amount, @BalanceAfter, @Direction, @ReferenceType, @ReferenceId, @Remark, @CreatedAt)
                """, [
                Parameter("@Id", record.Id),
                Parameter("@WalletAccountId", record.WalletAccountId),
                Parameter("@MemberId", record.MemberId),
                Parameter("@Type", record.Type),
                Parameter("@Amount", record.Amount),
                Parameter("@BalanceAfter", record.BalanceAfter),
                Parameter("@Direction", record.Direction),
                Parameter("@ReferenceType", record.ReferenceType),
                Parameter("@ReferenceId", record.ReferenceId),
                Parameter("@Remark", record.Remark),
                Parameter("@CreatedAt", record.CreatedAt)
            ]);
        }

        foreach (var commission in state.CommissionRecords)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.CommissionRecords (
                    Id, PaymentId, FulfillmentId, SessionId, SourceMemberId, BeneficiaryMemberId, [Level], BeneficiaryRole,
                    ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName,
                    Amount, [Status], CreatedAt, AvailableAt, SettledAt, SettlementId
                )
                VALUES (
                    @Id, @PaymentId, @FulfillmentId, @SessionId, @SourceMemberId, @BeneficiaryMemberId, @Level, @BeneficiaryRole,
                    @ProvinceCode, @ProvinceName, @CityCode, @CityName, @DistrictCode, @DistrictName,
                    @Amount, @Status, @CreatedAt, @AvailableAt, @SettledAt, @SettlementId
                )
                """, [
                Parameter("@Id", commission.Id),
                Parameter("@PaymentId", commission.PaymentId),
                Parameter("@FulfillmentId", commission.FulfillmentId),
                Parameter("@SessionId", commission.SessionId),
                Parameter("@SourceMemberId", commission.SourceMemberId),
                Parameter("@BeneficiaryMemberId", commission.BeneficiaryMemberId),
                Parameter("@Level", commission.Level),
                Parameter("@BeneficiaryRole", commission.BeneficiaryRole),
                Parameter("@ProvinceCode", commission.ProvinceCode),
                Parameter("@ProvinceName", commission.ProvinceName),
                Parameter("@CityCode", commission.CityCode),
                Parameter("@CityName", commission.CityName),
                Parameter("@DistrictCode", commission.DistrictCode),
                Parameter("@DistrictName", commission.DistrictName),
                Parameter("@Amount", commission.Amount),
                Parameter("@Status", commission.Status),
                Parameter("@CreatedAt", commission.CreatedAt),
                Parameter("@AvailableAt", commission.AvailableAt),
                Parameter("@SettledAt", commission.SettledAt),
                Parameter("@SettlementId", commission.SettlementId)
            ]);
        }

        foreach (var point in state.PointRecords)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.PointRecords (Id, PaymentId, SourceMemberId, BeneficiaryMemberId, Points, [Status], CreatedAt, AvailableAt)
                VALUES (@Id, @PaymentId, @SourceMemberId, @BeneficiaryMemberId, @Points, @Status, @CreatedAt, @AvailableAt)
                """, [
                Parameter("@Id", point.Id),
                Parameter("@PaymentId", point.PaymentId),
                Parameter("@SourceMemberId", point.SourceMemberId),
                Parameter("@BeneficiaryMemberId", point.BeneficiaryMemberId),
                Parameter("@Points", point.Points),
                Parameter("@Status", point.Status),
                Parameter("@CreatedAt", point.CreatedAt),
                Parameter("@AvailableAt", point.AvailableAt)
            ]);
        }

        foreach (var asset in state.MediaAssets)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.MediaAssets (Id, SessionId, [Type], StorageUrl, CapturedAt, OperatorId)
                VALUES (@Id, @SessionId, @Type, @StorageUrl, @CapturedAt, @OperatorId)
                """, [
                Parameter("@Id", asset.Id),
                Parameter("@SessionId", asset.SessionId),
                Parameter("@Type", asset.Type),
                Parameter("@StorageUrl", asset.StorageUrl),
                Parameter("@CapturedAt", asset.CapturedAt),
                Parameter("@OperatorId", asset.OperatorId)
            ]);
        }

        foreach (var post in state.TherapyDiaryPosts)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TherapyDiaryPosts (Id, MemberId, SessionId, ContentText, Visibility, [Status], CreatedAt, UpdatedAt, DeletedAt)
                VALUES (@Id, @MemberId, @SessionId, @ContentText, @Visibility, @Status, @CreatedAt, @UpdatedAt, @DeletedAt)
                """, [
                Parameter("@Id", post.Id),
                Parameter("@MemberId", post.MemberId),
                Parameter("@SessionId", post.SessionId),
                Parameter("@ContentText", post.ContentText),
                Parameter("@Visibility", post.Visibility),
                Parameter("@Status", post.Status),
                Parameter("@CreatedAt", post.CreatedAt),
                Parameter("@UpdatedAt", post.UpdatedAt),
                Parameter("@DeletedAt", post.DeletedAt)
            ]);
        }

        foreach (var attachment in state.TherapyDiaryAttachments)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TherapyDiaryAttachments (Id, PostId, [Type], StorageUrl, SortOrder, DurationSeconds, CreatedAt)
                VALUES (@Id, @PostId, @Type, @StorageUrl, @SortOrder, @DurationSeconds, @CreatedAt)
                """, [
                Parameter("@Id", attachment.Id),
                Parameter("@PostId", attachment.PostId),
                Parameter("@Type", attachment.Type),
                Parameter("@StorageUrl", attachment.StorageUrl),
                Parameter("@SortOrder", attachment.SortOrder),
                Parameter("@DurationSeconds", attachment.DurationSeconds),
                Parameter("@CreatedAt", attachment.CreatedAt)
            ]);
        }

        foreach (var comment in state.TherapyDiaryComments)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TherapyDiaryComments (Id, PostId, AuthorRole, AuthorId, ContentText, [Status], CreatedAt, DeletedAt)
                VALUES (@Id, @PostId, @AuthorRole, @AuthorId, @ContentText, @Status, @CreatedAt, @DeletedAt)
                """, [
                Parameter("@Id", comment.Id),
                Parameter("@PostId", comment.PostId),
                Parameter("@AuthorRole", comment.AuthorRole),
                Parameter("@AuthorId", comment.AuthorId),
                Parameter("@ContentText", comment.ContentText),
                Parameter("@Status", comment.Status),
                Parameter("@CreatedAt", comment.CreatedAt),
                Parameter("@DeletedAt", comment.DeletedAt)
            ]);
        }

        foreach (var signal in state.SignalMessages)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SignalMessages (Id, Seq, SessionId, FromRole, ToRole, [Type], PayloadJson, CreatedAt)
                VALUES (@Id, @Seq, @SessionId, @FromRole, @ToRole, @Type, @PayloadJson, @CreatedAt)
                """, [
                Parameter("@Id", signal.Id),
                Parameter("@Seq", signal.Seq),
                Parameter("@SessionId", signal.SessionId),
                Parameter("@FromRole", EnsureDbText(signal.FromRole, 32, "信令发送方角色")),
                Parameter("@ToRole", EnsureDbText(signal.ToRole, 32, "信令接收方角色")),
                Parameter("@Type", EnsureDbText(signal.Type, 32, "信令类型")),
                Parameter("@PayloadJson", JsonSerializer.Serialize(signal.Payload, _jsonOptions)),
                Parameter("@CreatedAt", signal.CreatedAt)
            ]);
        }

        foreach (var log in state.ActionLogs)
        {
            var action = EnsureRequiredDbText(log.Action, 60, "操作类型");
            var payloadJson = JsonSerializer.Serialize(log.Payload, _jsonOptions);
            if (payloadJson.Length > 2000)
            {
                throw new InvalidOperationException("操作日志内容最多2000个字符。");
            }

            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ActionLogs (Id, [Action], PayloadJson, CreatedAt)
                VALUES (@Id, @Action, @PayloadJson, @CreatedAt)
                """, [
                Parameter("@Id", log.Id),
                Parameter("@Action", action),
                Parameter("@PayloadJson", payloadJson),
                Parameter("@CreatedAt", log.CreatedAt)
            ]);
        }
    }

    private static async Task ClearNormalizedTablesAsync(SqlConnection connection, SqlTransaction transaction)
    {
        var deleteOrder = new[]
        {
            "dbo.TherapyDiaryComments",
            "dbo.TherapyDiaryAttachments",
            "dbo.TherapyDiaryPosts",
            "dbo.PointRecords",
            "dbo.CommissionRecords",
            "dbo.WalletTransactions",
            "dbo.WalletTransferRecords",
            "dbo.WalletAccounts",
            "dbo.CommissionSettlements",
            "dbo.PromotionApplications",
            "dbo.PromotionSettings",
            "dbo.SearchHotKeywords",
            "dbo.CustomerFeedbackSymptomLinks",
            "dbo.CustomerFeedbacks",
            "dbo.SessionChatAttachments",
            "dbo.SessionChatMessages",
            "dbo.SubmittedSymptomRecordItems",
            "dbo.SubmittedSymptomRecords",
            "dbo.PlanItems",
            "dbo.ProductMedia",
            "dbo.ProductExtraSymptoms",
            "dbo.MemberCategoryDiscounts",
            "dbo.ExtraSymptoms",
            "dbo.CommonSymptoms",
            "dbo.MediaAssets",
            "dbo.SignalMessages",
            "dbo.ActionLogs",
            "dbo.FulfillmentOrders",
            "dbo.PaymentOrders",
            "dbo.TherapyPlans",
            "dbo.DiagnosisRecords",
            "dbo.ConsultationSessions",
            "dbo.ProductTags",
            "dbo.Products",
            "dbo.MembershipLevels",
            "dbo.SyndromeChildCategories",
            "dbo.SyndromeCategories",
            "dbo.AdminUsers",
            "dbo.Consultants",
            "dbo.Members"
        };

        foreach (var table in deleteOrder)
        {
            await ExecuteAsync(connection, transaction, $"DELETE FROM {table}", []);
        }
    }

    private static SqlParameter Parameter(string name, object? value)
        => new(name, value ?? DBNull.Value);

    private sealed record RegionSelection(
        string ProvinceCode,
        string ProvinceName,
        string CityCode,
        string CityName,
        string DistrictCode,
        string DistrictName);

    private static async Task<RegionSelection> ResolveRegionAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        string? provinceCode,
        string? cityCode,
        string? districtCode,
        bool requireCity)
    {
        var normalizedProvinceCode = provinceCode?.Trim() ?? string.Empty;
        var normalizedCityCode = cityCode?.Trim() ?? string.Empty;
        var normalizedDistrictCode = districtCode?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(normalizedProvinceCode) &&
            string.IsNullOrWhiteSpace(normalizedCityCode) &&
            string.IsNullOrWhiteSpace(normalizedDistrictCode))
        {
            if (requireCity)
            {
                throw new InvalidOperationException("请选择所属省市。");
            }

            return new RegionSelection("", "", "", "", "", "");
        }

        if (string.IsNullOrWhiteSpace(normalizedProvinceCode) || string.IsNullOrWhiteSpace(normalizedCityCode))
        {
            throw new InvalidOperationException("省份和城市必须同时选择。");
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT p.Code, p.Name, c.Code, c.Name,
                   COALESCE(d.Code, N''), COALESCE(d.Name, N'')
            FROM dbo.RegionProvinces p
            INNER JOIN dbo.RegionCities c ON c.ProvinceCode = p.Code
            LEFT JOIN dbo.RegionDistricts d ON d.CityCode = c.Code AND d.Code = @DistrictCode
            WHERE p.Code = @ProvinceCode
              AND c.Code = @CityCode
              AND p.Active = 1
              AND c.Active = 1
            """;
        command.Parameters.Add(Parameter("@ProvinceCode", normalizedProvinceCode));
        command.Parameters.Add(Parameter("@CityCode", normalizedCityCode));
        command.Parameters.Add(Parameter("@DistrictCode", normalizedDistrictCode));

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("省市区信息不存在或已停用。");
        }

        var resolvedDistrictCode = reader.GetString(4);
        if (!string.IsNullOrWhiteSpace(normalizedDistrictCode) &&
            !string.Equals(normalizedDistrictCode, resolvedDistrictCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("区县不属于所选城市或已停用。");
        }

        return new RegionSelection(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            resolvedDistrictCode,
            reader.GetString(5));
    }

    private static string EnsureRequiredDbText(string? value, int maxLength, string fieldName)
    {
        var normalized = EnsureDbText(value, maxLength, fieldName);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new InvalidOperationException($"{fieldName}不能为空。");
        }

        return normalized;
    }

    private static string EnsureDbText(string? value, int maxLength, string fieldName)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length > maxLength)
        {
            throw new InvalidOperationException($"{fieldName}最多{maxLength}个字符。");
        }

        return normalized;
    }

    private static string NormalizeInviteCode(string? inviteCode)
        => string.IsNullOrWhiteSpace(inviteCode)
            ? string.Empty
            : new string(inviteCode.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static string GenerateInviteCode()
        => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<string> GenerateUniqueInviteCodeAsync(SqlConnection connection, SqlTransaction transaction)
    {
        while (true)
        {
            var inviteCode = GenerateInviteCode();
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT COUNT(1) FROM dbo.Members WHERE InviteCode = @InviteCode";
            command.Parameters.Add(Parameter("@InviteCode", inviteCode));
            var count = Convert.ToInt32(await command.ExecuteScalarAsync());
            if (count == 0)
            {
                return inviteCode;
            }
        }
    }

    private async Task<WalletAccount> GetOrCreateWalletAccountAsync(SqlConnection connection, SqlTransaction transaction, string memberId, DateTime now)
    {
        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = """
            SELECT Id, MemberId, AvailableBalance, TotalInAmount, TotalOutAmount, CreatedAt, UpdatedAt
            FROM dbo.WalletAccounts
            WHERE MemberId = @MemberId
            """;
        query.Parameters.Add(Parameter("@MemberId", memberId));

        await using var reader = await query.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new WalletAccount
            {
                Id = reader.GetString(0),
                MemberId = reader.GetString(1),
                AvailableBalance = reader.GetDecimal(2),
                TotalInAmount = reader.GetDecimal(3),
                TotalOutAmount = reader.GetDecimal(4),
                CreatedAt = reader.GetDateTime(5),
                UpdatedAt = reader.GetDateTime(6)
            };
        }

        await reader.DisposeAsync();

        var account = new WalletAccount
        {
            Id = await GetNextEntityIdAsync(connection, transaction, "dbo.WalletAccounts", "Id", "wallet-account-"),
            MemberId = memberId,
            AvailableBalance = 0m,
            TotalInAmount = 0m,
            TotalOutAmount = 0m,
            CreatedAt = now,
            UpdatedAt = now
        };

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.WalletAccounts (Id, MemberId, AvailableBalance, TotalInAmount, TotalOutAmount, CreatedAt, UpdatedAt)
            VALUES (@Id, @MemberId, @AvailableBalance, @TotalInAmount, @TotalOutAmount, @CreatedAt, @UpdatedAt)
            """, [
            Parameter("@Id", account.Id),
            Parameter("@MemberId", account.MemberId),
            Parameter("@AvailableBalance", account.AvailableBalance),
            Parameter("@TotalInAmount", account.TotalInAmount),
            Parameter("@TotalOutAmount", account.TotalOutAmount),
            Parameter("@CreatedAt", account.CreatedAt),
            Parameter("@UpdatedAt", account.UpdatedAt)
        ]);

        return account;
    }

    private async Task<WalletTransaction> AppendWalletTransactionAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        WalletAccount account,
        string type,
        decimal amount,
        string direction,
        string referenceType,
        string referenceId,
        string remark,
        DateTime createdAt)
    {
        var record = new WalletTransaction
        {
            Id = await GetNextEntityIdAsync(connection, transaction, "dbo.WalletTransactions", "Id", "wallet-transaction-"),
            WalletAccountId = account.Id,
            MemberId = account.MemberId,
            Type = EnsureDbText(type, 32, "钱包流水类型"),
            Amount = decimal.Round(amount, 2),
            BalanceAfter = account.AvailableBalance,
            Direction = EnsureDbText(direction, 32, "钱包流水方向"),
            ReferenceType = EnsureDbText(referenceType, 32, "钱包关联类型"),
            ReferenceId = referenceId,
            Remark = EnsureDbText(remark, 300, "钱包流水备注"),
            CreatedAt = createdAt
        };

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.WalletTransactions (Id, WalletAccountId, MemberId, [Type], Amount, BalanceAfter, Direction, ReferenceType, ReferenceId, Remark, CreatedAt)
            VALUES (@Id, @WalletAccountId, @MemberId, @Type, @Amount, @BalanceAfter, @Direction, @ReferenceType, @ReferenceId, @Remark, @CreatedAt)
            """, [
            Parameter("@Id", record.Id),
            Parameter("@WalletAccountId", record.WalletAccountId),
            Parameter("@MemberId", record.MemberId),
            Parameter("@Type", record.Type),
            Parameter("@Amount", record.Amount),
            Parameter("@BalanceAfter", record.BalanceAfter),
            Parameter("@Direction", record.Direction),
            Parameter("@ReferenceType", record.ReferenceType),
            Parameter("@ReferenceId", record.ReferenceId),
            Parameter("@Remark", record.Remark),
            Parameter("@CreatedAt", record.CreatedAt)
        ]);

        return record;
    }

    public async Task<FulfillmentOrder> DeliverDirectAsync(string fulfillmentId)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var fulfillment = await QuerySingleFulfillmentAsync(connection, transaction, """
                SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                       PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                       RefundReason,
                       [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                FROM dbo.FulfillmentOrders
                WHERE Id = @FulfillmentId
                """, [Parameter("@FulfillmentId", fulfillmentId)]) ?? throw new KeyNotFoundException();

            if (string.Equals(fulfillment.Status, "paid_pending_ship", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("订单尚未发货，暂不能标记签收。");
            }

            if (!string.Equals(fulfillment.Status, "delivered", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(fulfillment.Status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                fulfillment.Status = "delivered";
                fulfillment.DeliveredAt = DateTime.UtcNow;
            }
            else if (!fulfillment.DeliveredAt.HasValue)
            {
                fulfillment.DeliveredAt = DateTime.UtcNow;
            }

            var hasPromotionRewards = fulfillment.LevelOneCommissionAmount > 0 || fulfillment.LevelTwoCommissionAmount > 0 || fulfillment.PointsReward > 0;
            fulfillment.PromotionSettlementStatus = hasPromotionRewards ? "settleable" : fulfillment.PromotionSettlementStatus;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.FulfillmentOrders
                SET [Status] = @Status,
                    DeliveredAt = @DeliveredAt,
                    PromotionSettlementStatus = @PromotionSettlementStatus
                WHERE Id = @Id
                """, [
                Parameter("@Status", fulfillment.Status),
                Parameter("@DeliveredAt", fulfillment.DeliveredAt),
                Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                Parameter("@Id", fulfillment.Id)
            ]);

            if (fulfillment.LevelOneCommissionAmount > 0 || fulfillment.LevelTwoCommissionAmount > 0)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.CommissionRecords
                    SET FulfillmentId = @FulfillmentId,
                        [Status] = @Status,
                        AvailableAt = COALESCE(AvailableAt, @AvailableAt)
                    WHERE PaymentId = @PaymentId AND [Status] <> 'settled' AND [Status] <> 'invalid'
                    """, [
                    Parameter("@FulfillmentId", fulfillment.Id),
                    Parameter("@Status", "settleable"),
                    Parameter("@AvailableAt", fulfillment.DeliveredAt),
                    Parameter("@PaymentId", fulfillment.PaymentId)
                ]);
            }

            if (fulfillment.PointsReward > 0)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.PointRecords
                    SET [Status] = @Status,
                        AvailableAt = COALESCE(AvailableAt, @AvailableAt)
                    WHERE PaymentId = @PaymentId AND [Status] <> 'invalid'
                    """, [
                    Parameter("@Status", "available"),
                    Parameter("@AvailableAt", fulfillment.DeliveredAt),
                    Parameter("@PaymentId", fulfillment.PaymentId)
                ]);
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.PaymentOrders
                SET PromotionSettlementStatus = @PromotionSettlementStatus
                WHERE Id = @Id
                """, [
                Parameter("@PromotionSettlementStatus", hasPromotionRewards ? "settleable" : fulfillment.PromotionSettlementStatus),
                Parameter("@Id", fulfillment.PaymentId)
            ]);

            await InsertActionLogAsync(connection, transaction, "fulfillment.deliver", new Dictionary<string, string>
            {
                ["fulfillmentId"] = fulfillment.Id
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return fulfillment;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<(PaymentOrder Payment, FulfillmentOrder? Fulfillment, WalletAccount WalletAccount, WalletTransaction WalletTransaction)> RefundPaymentDirectAsync(string paymentId, string? refundReason)
    {
        await EnsureTablesAsync();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            var now = DateTime.UtcNow;
            var normalizedRefundReason = EnsureDbText(refundReason, 300, "退款原因");
            var payment = await QuerySinglePaymentAsync(connection, transaction, """
                SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected, RefundReason,
                       [Status], CreatedAt, PaidAt
                FROM dbo.PaymentOrders
                WHERE Id = @PaymentId
                """, [Parameter("@PaymentId", paymentId)]) ?? throw new KeyNotFoundException();

            if (!string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(payment.Status, "refunded", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("该订单已经退款，无需重复操作。");
                }

                throw new InvalidOperationException("当前只有已支付订单支持退款。");
            }

            var fulfillment = await QuerySingleFulfillmentAsync(connection, transaction, """
                SELECT Id, SessionId, PaymentId, MemberId, PayableAmount, ActualAmount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                       MemberPromotionRole, MemberPromotionRoleLabel, CityName, ReferrerMemberId, CityAgentMemberId,
                       LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                       WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected, RefundReason,
                       [Status], Carrier, TrackingNo, ShippedAt, DeliveredAt, CreatedAt
                FROM dbo.FulfillmentOrders
                WHERE PaymentId = @PaymentId
                """, [Parameter("@PaymentId", payment.Id)]);

            var walletAccount = await GetOrCreateWalletAccountAsync(connection, transaction, payment.MemberId, now);
            var refundAmount = decimal.Round(payment.Amount, 2);

            walletAccount.AvailableBalance = decimal.Round(walletAccount.AvailableBalance + refundAmount, 2);
            walletAccount.TotalInAmount = decimal.Round(walletAccount.TotalInAmount + refundAmount, 2);
            walletAccount.UpdatedAt = now;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WalletAccounts
                SET AvailableBalance = @AvailableBalance,
                    TotalInAmount = @TotalInAmount,
                    UpdatedAt = @UpdatedAt
                WHERE Id = @Id
                """, [
                Parameter("@AvailableBalance", walletAccount.AvailableBalance),
                Parameter("@TotalInAmount", walletAccount.TotalInAmount),
                Parameter("@UpdatedAt", walletAccount.UpdatedAt),
                Parameter("@Id", walletAccount.Id)
            ]);

            var walletTransaction = await AppendWalletTransactionAsync(
                connection,
                transaction,
                walletAccount,
                "order_refund_in",
                refundAmount,
                "in",
                "payment_order",
                payment.Id,
                string.IsNullOrWhiteSpace(normalizedRefundReason)
                    ? "订单退款退回钱包"
                    : $"订单退款退回钱包：{normalizedRefundReason}",
                now);

            payment.Status = "refunded";
            payment.PromotionSettlementStatus = "invalid";
            payment.RefundReason = normalizedRefundReason;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.PaymentOrders
                SET [Status] = @Status,
                    PromotionSettlementStatus = @PromotionSettlementStatus,
                    RefundReason = @RefundReason
                WHERE Id = @Id
                """, [
                Parameter("@Status", payment.Status),
                Parameter("@PromotionSettlementStatus", payment.PromotionSettlementStatus),
                Parameter("@RefundReason", payment.RefundReason),
                Parameter("@Id", payment.Id)
            ]);

            if (fulfillment is not null)
            {
                fulfillment.Status = "closed";
                fulfillment.PromotionSettlementStatus = "invalid";
                fulfillment.RefundReason = normalizedRefundReason;

                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.FulfillmentOrders
                    SET [Status] = @Status,
                        PromotionSettlementStatus = @PromotionSettlementStatus,
                        RefundReason = @RefundReason
                    WHERE Id = @Id
                    """, [
                    Parameter("@Status", fulfillment.Status),
                    Parameter("@PromotionSettlementStatus", fulfillment.PromotionSettlementStatus),
                    Parameter("@RefundReason", fulfillment.RefundReason),
                    Parameter("@Id", fulfillment.Id)
                ]);
            }

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.CommissionRecords
                SET [Status] = @Status
                WHERE PaymentId = @PaymentId AND [Status] <> 'settled' AND [Status] <> 'invalid'
                """, [
                Parameter("@Status", "invalid"),
                Parameter("@PaymentId", payment.Id)
            ]);

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.PointRecords
                SET [Status] = @Status
                WHERE PaymentId = @PaymentId AND [Status] <> 'invalid'
                """, [
                Parameter("@Status", "invalid"),
                Parameter("@PaymentId", payment.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "payment.refund", new Dictionary<string, string>
            {
                ["paymentId"] = payment.Id,
                ["memberId"] = payment.MemberId,
                ["walletTransactionId"] = walletTransaction.Id,
                ["refundReason"] = payment.RefundReason
            });

            await transaction.CommitAsync();
            InvalidateCache();
            return (payment, fulfillment, walletAccount, walletTransaction);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task<Member?> QuerySingleMemberAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        if (reader.FieldCount >= 26)
        {
            return new Member
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Phone = reader.GetString(2),
                Password = reader.GetString(3),
                Gender = reader.GetString(4),
                Birthday = reader.GetString(5),
                LevelKey = reader.GetString(6),
                PromotionRole = reader.GetString(7),
                PromotionStatus = reader.GetString(8),
                ProvinceCode = reader.GetString(9),
                ProvinceName = reader.GetString(10),
                CityCode = reader.GetString(11),
                CityName = reader.GetString(12),
                DistrictCode = reader.GetString(13),
                DistrictName = reader.GetString(14),
                AddressDetail = reader.GetString(15),
                InviteCode = reader.GetString(16),
                ReferrerMemberId = reader.GetString(17),
                CityAgentMemberId = reader.GetString(18),
                WechatOpenId = reader.GetString(19),
                WechatUnionId = reader.GetString(20),
                WechatNickname = reader.GetString(21),
                WechatAvatarUrl = reader.GetString(22),
                WechatBoundAt = !reader.IsDBNull(23) ? reader.GetDateTime(23) : null,
                CreatedAt = reader.GetDateTime(24),
                Role = reader.GetString(25)
            };
        }

        return new Member
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Phone = reader.GetString(2),
            Password = reader.GetString(3),
            Gender = reader.GetString(4),
            Birthday = reader.GetString(5),
            LevelKey = reader.GetString(6),
            PromotionRole = reader.GetString(7),
            PromotionStatus = reader.GetString(8),
            CityName = reader.GetString(9),
            InviteCode = reader.GetString(10),
            ReferrerMemberId = reader.GetString(11),
            CityAgentMemberId = reader.GetString(12),
            WechatOpenId = reader.FieldCount > 17 ? reader.GetString(13) : string.Empty,
            WechatUnionId = reader.FieldCount > 17 ? reader.GetString(14) : string.Empty,
            WechatNickname = reader.FieldCount > 17 ? reader.GetString(15) : string.Empty,
            WechatAvatarUrl = reader.FieldCount > 17 ? reader.GetString(16) : string.Empty,
            WechatBoundAt = reader.FieldCount > 17 && !reader.IsDBNull(17) ? reader.GetDateTime(17) : null,
            CreatedAt = reader.FieldCount > 17 ? reader.GetDateTime(18) : reader.GetDateTime(13),
            Role = reader.FieldCount > 17 ? reader.GetString(19) : reader.GetString(14)
        };
    }

    private async Task<ConsultationSession?> QuerySingleSessionAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new ConsultationSession
        {
            Id = reader.GetString(0),
            SessionNo = reader.GetString(1),
            MemberId = reader.GetString(2),
            ConsultantId = GetNullableString(reader, 3),
            ServiceMode = reader.GetString(4),
            IntakeNotes = reader.GetString(5),
            Status = reader.GetString(6),
            QueuedAt = reader.GetDateTime(7),
            LastMemberHeartbeatAt = GetNullableDateTime(reader, 8),
            AcceptedAt = GetNullableDateTime(reader, 9),
            EndedAt = GetNullableDateTime(reader, 10),
            WaitDurationSeconds = reader.GetInt32(11),
            CallDurationSeconds = reader.GetInt32(12),
            RecordingStatus = reader.GetString(13),
            PlanId = GetNullableString(reader, 14),
            PaymentId = GetNullableString(reader, 15),
            FulfillmentId = GetNullableString(reader, 16)
        };
    }

    private async Task<Consultant?> QuerySingleConsultantByIdAsync(SqlConnection connection, SqlTransaction? transaction, string consultantId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT Id, Name, Account, [Password], [Role], [Status]
            FROM dbo.Consultants
            WHERE Id = @Id
            """;
        command.Parameters.Add(Parameter("@Id", consultantId));

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new Consultant
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Account = reader.GetString(2),
            Password = reader.GetString(3),
            Role = reader.GetString(4),
            Status = reader.GetString(5)
        };
    }

    private async Task<Product?> QuerySingleProductAsync(SqlConnection connection, SqlTransaction? transaction, string productId)
    {
        string id;
        string sku;
        string name;
        string line;
        decimal price;
        int baseSalesCount;
        int sortOrder;
        string primaryCategoryId;
        string secondaryCategoryId;
        string suitableFor;
        string contraindications;
        bool homeRecommended;
        int homeRecommendSortOrder;
        string homeRecommendBadge;
        string homeRecommendText;
        bool active;
        DateTime createdAt;

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT Id, Sku, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
                       HomeRecommended, HomeRecommendSortOrder, HomeRecommendBadge, HomeRecommendText,
                       Active, CreatedAt
                FROM dbo.Products
                WHERE Id = @Id
                """;
            command.Parameters.Add(Parameter("@Id", productId));

            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
            {
                return null;
            }

            id = reader.GetString(0);
            sku = reader.GetString(1);
            name = reader.GetString(2);
            line = reader.GetString(3);
            price = reader.GetDecimal(4);
            baseSalesCount = reader.GetInt32(5);
            sortOrder = reader.GetInt32(6);
            primaryCategoryId = reader.GetString(7);
            secondaryCategoryId = reader.GetString(8);
            suitableFor = reader.GetString(9);
            contraindications = reader.GetString(10);
            homeRecommended = reader.GetBoolean(11);
            homeRecommendSortOrder = reader.GetInt32(12);
            homeRecommendBadge = reader.GetString(13);
            homeRecommendText = reader.GetString(14);
            active = reader.GetBoolean(15);
            createdAt = reader.GetDateTime(16);
        }

        return new Product
        {
            Id = id,
            Sku = sku,
            Name = name,
            Line = line,
            Price = price,
            BaseSalesCount = baseSalesCount,
            SortOrder = sortOrder,
            PrimaryCategoryId = primaryCategoryId,
            SecondaryCategoryId = secondaryCategoryId,
            SuitableFor = suitableFor,
            Contraindications = contraindications,
            HomeRecommended = homeRecommended,
            HomeRecommendSortOrder = homeRecommendSortOrder,
            HomeRecommendBadge = homeRecommendBadge,
            HomeRecommendText = homeRecommendText,
            Active = active,
            CreatedAt = createdAt,
            ExtraSymptomIds = await LoadProductExtraSymptomIdsAsync(connection, transaction, productId)
        };
    }

    private async Task<List<string>> LoadProductExtraSymptomIdsAsync(SqlConnection connection, SqlTransaction? transaction, string productId)
    {
        var ids = new List<string>();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT ExtraSymptomId
            FROM dbo.ProductExtraSymptoms
            WHERE ProductId = @ProductId
            ORDER BY Id
            """;
        command.Parameters.Add(Parameter("@ProductId", productId));

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private async Task<DiagnosisRecord?> QuerySingleDiagnosisAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new DiagnosisRecord
        {
            Id = reader.GetString(0),
            SessionId = reader.GetString(1),
            PrimaryCategoryId = reader.GetString(2),
            SecondaryCategoryId = reader.GetString(3),
            ExtraSymptoms = reader.GetString(4),
            OtherIssues = reader.GetString(5),
            ConsultantNotes = reader.GetString(6),
            UpdatedAt = reader.GetDateTime(7)
        };
    }

    private async Task<TherapyPlan?> QuerySinglePlanAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new TherapyPlan
        {
            Id = reader.GetString(0),
            SessionId = reader.GetString(1),
            DailyPrice = reader.GetDecimal(2),
            Days = reader.GetInt32(3),
            TotalPrice = reader.GetDecimal(4),
            Precautions = reader.GetString(5),
            PaymentDeadline = reader.GetDateTime(6),
            CreatedAt = reader.GetDateTime(7),
            UpdatedAt = GetNullableDateTime(reader, 8)
        };
    }

    private async Task<PaymentOrder?> QuerySinglePaymentAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        var index = 0;
        var hasRegionSnapshot = reader.FieldCount >= 38;
        var payment = new PaymentOrder
        {
            Id = reader.GetString(index++),
            SessionId = reader.GetString(index++),
            MemberId = reader.GetString(index++),
            PlanId = reader.GetString(index++),
            PayableAmount = reader.GetDecimal(index++),
            Amount = reader.GetDecimal(index++),
            AdjustmentAmount = reader.GetDecimal(index++),
            OriginalAmount = reader.GetDecimal(index++),
            DiscountAmount = reader.GetDecimal(index++),
            MemberLevelKey = reader.GetString(index++),
            MemberLevelLabel = reader.GetString(index++),
            MemberPromotionRole = reader.GetString(index++),
            MemberPromotionRoleLabel = reader.GetString(index++)
        };
        if (hasRegionSnapshot)
        {
            payment.ProvinceCode = reader.GetString(index++);
            payment.ProvinceName = reader.GetString(index++);
            payment.CityCode = reader.GetString(index++);
            payment.CityName = reader.GetString(index++);
            payment.DistrictCode = reader.GetString(index++);
            payment.DistrictName = reader.GetString(index++);
        }
        else
        {
            payment.CityName = reader.GetString(index++);
        }

        payment.ReferrerMemberId = reader.GetString(index++);
        payment.CityAgentMemberId = reader.GetString(index++);
        payment.LevelOneCommissionAmount = reader.GetDecimal(index++);
        payment.LevelTwoCommissionAmount = reader.GetDecimal(index++);
        payment.PointsReward = reader.GetInt32(index++);
        payment.PromotionSettlementStatus = reader.GetString(index++);
        payment.WalletUsedAmount = reader.GetDecimal(index++);
        payment.ExternalPayAmount = reader.GetDecimal(index++);
        payment.WalletPaymentSelected = reader.GetBoolean(index++);
        var hasWechatFields = reader.FieldCount - index >= 10;
        if (hasWechatFields)
        {
            payment.PaymentChannel = reader.GetString(index++);
            payment.WechatOutTradeNo = reader.GetString(index++);
            payment.WechatPrepayId = reader.GetString(index++);
            payment.WechatTransactionId = reader.GetString(index++);
            payment.WechatPayStatus = reader.GetString(index++);
            payment.WechatPaidAt = GetNullableDateTime(reader, index++);
        }
        payment.RefundReason = reader.GetString(index++);
        payment.Status = reader.GetString(index++);
        payment.CreatedAt = reader.GetDateTime(index++);
        payment.PaidAt = GetNullableDateTime(reader, index);
        return payment;
    }

    private async Task<PaymentOrder?> QueryPaymentByIdAsync(SqlConnection connection, SqlTransaction? transaction, string paymentId)
        => await QuerySinglePaymentAsync(connection, transaction, """
            SELECT Id, SessionId, MemberId, PlanId, PayableAmount, Amount, AdjustmentAmount, OriginalAmount, DiscountAmount, MemberLevelKey, MemberLevelLabel,
                   MemberPromotionRole, MemberPromotionRoleLabel, ProvinceCode, ProvinceName, CityCode, CityName, DistrictCode, DistrictName, ReferrerMemberId, CityAgentMemberId,
                   LevelOneCommissionAmount, LevelTwoCommissionAmount, PointsReward, PromotionSettlementStatus,
                   WalletUsedAmount, ExternalPayAmount, WalletPaymentSelected,
                   PaymentChannel, WechatOutTradeNo, WechatPrepayId, WechatTransactionId, WechatPayStatus, WechatPaidAt,
                   RefundReason,
                   [Status], CreatedAt, PaidAt
            FROM dbo.PaymentOrders
            WHERE Id = @PaymentId
            """, [Parameter("@PaymentId", paymentId)]);

    private async Task<FulfillmentOrder?> QuerySingleFulfillmentAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        var index = 0;
        var hasRegionSnapshot = reader.FieldCount >= 35;
        var fulfillment = new FulfillmentOrder
        {
            Id = reader.GetString(index++),
            SessionId = reader.GetString(index++),
            PaymentId = reader.GetString(index++),
            MemberId = reader.GetString(index++),
            PayableAmount = reader.GetDecimal(index++),
            ActualAmount = reader.GetDecimal(index++),
            AdjustmentAmount = reader.GetDecimal(index++),
            OriginalAmount = reader.GetDecimal(index++),
            DiscountAmount = reader.GetDecimal(index++),
            MemberLevelKey = reader.GetString(index++),
            MemberLevelLabel = reader.GetString(index++),
            MemberPromotionRole = reader.GetString(index++),
            MemberPromotionRoleLabel = reader.GetString(index++)
        };
        if (hasRegionSnapshot)
        {
            fulfillment.ProvinceCode = reader.GetString(index++);
            fulfillment.ProvinceName = reader.GetString(index++);
            fulfillment.CityCode = reader.GetString(index++);
            fulfillment.CityName = reader.GetString(index++);
            fulfillment.DistrictCode = reader.GetString(index++);
            fulfillment.DistrictName = reader.GetString(index++);
        }
        else
        {
            fulfillment.CityName = reader.GetString(index++);
        }

        fulfillment.ReferrerMemberId = reader.GetString(index++);
        fulfillment.CityAgentMemberId = reader.GetString(index++);
        fulfillment.LevelOneCommissionAmount = reader.GetDecimal(index++);
        fulfillment.LevelTwoCommissionAmount = reader.GetDecimal(index++);
        fulfillment.PointsReward = reader.GetInt32(index++);
        fulfillment.PromotionSettlementStatus = reader.GetString(index++);
        fulfillment.WalletUsedAmount = reader.GetDecimal(index++);
        fulfillment.ExternalPayAmount = reader.GetDecimal(index++);
        fulfillment.WalletPaymentSelected = reader.GetBoolean(index++);
        fulfillment.RefundReason = reader.GetString(index++);
        fulfillment.Status = reader.GetString(index++);
        fulfillment.Carrier = reader.GetString(index++);
        fulfillment.TrackingNo = reader.GetString(index++);
        fulfillment.ShippedAt = GetNullableDateTime(reader, index++);
        fulfillment.DeliveredAt = GetNullableDateTime(reader, index++);
        fulfillment.CreatedAt = reader.GetDateTime(index);
        return fulfillment;
    }

    private async Task<CommissionSettlement?> QuerySingleCommissionSettlementAsync(SqlConnection connection, SqlTransaction? transaction, string settlementId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT Id, BeneficiaryMemberId, TotalAmount, [Status], TransferredToWallet, WalletTransferredAt, WalletTransferRecordId, CreatedAt, CompletedAt
            FROM dbo.CommissionSettlements
            WHERE Id = @SettlementId
            """;
        command.Parameters.Add(Parameter("@SettlementId", settlementId));

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new CommissionSettlement
        {
            Id = reader.GetString(0),
            BeneficiaryMemberId = reader.GetString(1),
            TotalAmount = reader.GetDecimal(2),
            Status = reader.GetString(3),
            TransferredToWallet = reader.GetBoolean(4),
            WalletTransferredAt = GetNullableDateTime(reader, 5),
            WalletTransferRecordId = reader.GetString(6),
            CreatedAt = reader.GetDateTime(7),
            CompletedAt = GetNullableDateTime(reader, 8)
        };
    }

    private static async Task<bool> HasValidCategoryPathAsync(SqlConnection connection, SqlTransaction transaction, string primaryCategoryId, string secondaryCategoryId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COUNT(1)
            FROM dbo.SyndromeCategories parent
            INNER JOIN dbo.SyndromeChildCategories child ON child.CategoryId = parent.Id
            WHERE parent.Id = @PrimaryCategoryId AND child.Id = @SecondaryCategoryId
            """;
        command.Parameters.Add(Parameter("@PrimaryCategoryId", primaryCategoryId));
        command.Parameters.Add(Parameter("@SecondaryCategoryId", secondaryCategoryId));

        var result = await command.ExecuteScalarAsync();
        return result is not null && result != DBNull.Value && Convert.ToInt32(result) > 0;
    }

    private async Task InsertActionLogAsync(SqlConnection connection, SqlTransaction transaction, string action, Dictionary<string, string> payload)
    {
        var normalizedAction = EnsureRequiredDbText(action, 60, "操作类型");
        var payloadJson = JsonSerializer.Serialize(payload, _jsonOptions);
        if (payloadJson.Length > 2000)
        {
            throw new InvalidOperationException("操作日志内容最多2000个字符。");
        }

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.ActionLogs (Id, [Action], PayloadJson, CreatedAt)
            VALUES (@Id, @Action, @PayloadJson, @CreatedAt)
            """, [
            Parameter("@Id", Guid.NewGuid().ToString("N")[..18]),
            Parameter("@Action", normalizedAction),
            Parameter("@PayloadJson", payloadJson),
            Parameter("@CreatedAt", DateTime.UtcNow)
        ]);
    }

    private static async Task<string> GetNextEntityIdAsync(SqlConnection connection, SqlTransaction transaction, string tableName, string columnName, string prefix)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {columnName} FROM {tableName} WHERE {columnName} LIKE @Prefix";
        command.Parameters.Add(Parameter("@Prefix", $"{prefix}%"));

        var max = 0;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = reader.GetString(0);
            if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (int.TryParse(id[prefix.Length..], out var value) && value > max)
            {
                max = value;
            }
        }

        return $"{prefix}{max + 1}";
    }

    private static async Task<string> GetNextNumericMemberIdAsync(SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Id FROM dbo.Members";

        var max = 0;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = reader.GetString(0).Trim();
            var numericPart = id.StartsWith("member-", StringComparison.OrdinalIgnoreCase)
                ? id["member-".Length..]
                : id;

            if (numericPart.All(char.IsDigit) && int.TryParse(numericPart, out var value) && value > max)
            {
                max = value;
            }
        }

        return (max + 1).ToString();
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }
}


