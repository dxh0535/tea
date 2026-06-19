using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class StateStore(IConfiguration configuration, ILogger<StateStore> logger)
{
    private const string DefaultOnlineChatWelcomeMessage = "您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。";
    private readonly string _connectionString =
        configuration["Database:SqlServer:ConnectionString"]
        ?? configuration.GetConnectionString("TeaHealth")
        ?? throw new InvalidOperationException("Missing TeaHealth connection string.");
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private readonly object _cacheLock = new();
    private PlatformState? _cachedState;
    private bool _schemaReady;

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
            var shouldPersistFoodMedicineMaterialDefaults = normalized.FoodMedicineMaterials.Count == 0;
            EnsureMembershipDefaults(normalized);
            EnsureSearchHotKeywordDefaults(normalized);
            EnsurePromotionSettlementConsistency(normalized);
            EnsureMemberHomeSettingsDefaults(normalized);
            EnsureConsultationSettingsDefaults(normalized);
            EnsurePaymentSettingsDefaults(normalized);
            EnsureTreatmentCycleSettingsDefaults(normalized);
            EnsureMallBulkDiscountSettingsDefaults(normalized);
            EnsureTeaAddonGiftSettingsDefaults(normalized);
            EnsureFoodMedicineMaterialDefaults(normalized);
            EnsureProductNumbers(normalized);
            if (shouldPersistFoodMedicineMaterialDefaults)
            {
                await SaveAsync(normalized);
                return normalized;
            }

            SetCachedState(normalized);
            return normalized;
        }

        logger.LogInformation("StateStore.LoadAsync no persisted state found. Seeding defaults.");
        var seed = SeedData.Create();
        EnsureMembershipDefaults(seed);
        EnsureSearchHotKeywordDefaults(seed);
        EnsurePromotionSettlementConsistency(seed);
        EnsureMemberHomeSettingsDefaults(seed);
        EnsureConsultationSettingsDefaults(seed);
        EnsurePaymentSettingsDefaults(seed);
        EnsureTreatmentCycleSettingsDefaults(seed);
        EnsureMallBulkDiscountSettingsDefaults(seed);
        EnsureTeaAddonGiftSettingsDefaults(seed);
        EnsureFoodMedicineMaterialDefaults(seed);
        EnsureProductNumbers(seed);
        await SaveAsync(seed);
        return seed;
    }

    public async Task SaveAsync(PlatformState state)
    {
        await EnsureTablesAsync();
        EnsureMemberHomeSettingsDefaults(state);
        EnsureConsultationSettingsDefaults(state);
        EnsurePaymentSettingsDefaults(state);
        EnsureTreatmentCycleSettingsDefaults(state);
        EnsureMallBulkDiscountSettingsDefaults(state);
        EnsureTeaAddonGiftSettingsDefaults(state);
        EnsureFoodMedicineMaterialDefaults(state);
        EnsureProductNumbers(state);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var dbTransaction = await connection.BeginTransactionAsync();
        var transaction = (SqlTransaction)dbTransaction;

        try
        {
            await PreserveCredentialFieldsAsync(connection, transaction, state);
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

    public async Task<SessionChatMessage?> EnsureOnlineChatWelcomeMessageAsync(string sessionId, string? welcomeMessage, string senderId)
    {
        await EnsureTablesAsync();

        var normalizedText = EnsureDbText(welcomeMessage, 500, "在线客服欢迎语");
        if (string.IsNullOrWhiteSpace(normalizedText))
        {
            return null;
        }

        var normalizedSenderId = EnsureRequiredDbText(senderId, 50, "自动回复发送方编号");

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

            if (!string.Equals(session.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会话不是在线客服会话。");
            }

            await using (var existsCommand = connection.CreateCommand())
            {
                existsCommand.Transaction = transaction;
                existsCommand.CommandText = """
                    SELECT COUNT(1)
                    FROM dbo.SessionChatMessages
                    WHERE SessionId = @SessionId
                      AND SenderRole = 'system'
                      AND SenderId = @SenderId
                    """;
                existsCommand.Parameters.Add(Parameter("@SessionId", session.Id));
                existsCommand.Parameters.Add(Parameter("@SenderId", normalizedSenderId));
                if (Convert.ToInt32(await existsCommand.ExecuteScalarAsync()) > 0)
                {
                    await transaction.CommitAsync();
                    return null;
                }
            }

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
                SenderRole = "system",
                SenderId = normalizedSenderId,
                MessageType = "text",
                TextContent = normalizedText,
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

            await transaction.CommitAsync();
            return message;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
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

        var isLiveVideoHeartbeat = string.Equals(serviceMode, "live_video", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase);
        var isOnlineChatHeartbeat = string.Equals(serviceMode, "online_chat", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "active", StringComparison.OrdinalIgnoreCase));

        if (!isLiveVideoHeartbeat && !isOnlineChatHeartbeat)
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
        if (affected > 0)
        {
            InvalidateCache();
        }
        return affected > 0;
    }

    public async Task<ConsultationSession?> MarkOnlineChatOfflineAsync(string sessionId, string memberId)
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
                """, [Parameter("@SessionId", sessionId)]);

            if (session is null ||
                !string.Equals(session.MemberId, memberId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(session.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase) ||
                session.Status is not ("queued" or "active"))
            {
                await transaction.CommitAsync();
                return null;
            }

            session.LastMemberHeartbeatAt = null;

            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.ConsultationSessions
                SET LastMemberHeartbeatAt = NULL
                WHERE Id = @SessionId
                """, [
                Parameter("@SessionId", session.Id)
            ]);

            await InsertActionLogAsync(connection, transaction, "session.online_chat.offline", new Dictionary<string, string>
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
                    SELECT Id, MemberId, ServiceMode
                    FROM dbo.ConsultationSessions
                    WHERE (
                        ServiceMode = 'live_video'
                        AND [Status] = 'queued'
                        AND ISNULL(LastMemberHeartbeatAt, QueuedAt) < @ExpireBefore
                    )
                    OR (
                        ServiceMode = 'online_chat'
                        AND [Status] IN ('queued', 'active')
                        AND LastMemberHeartbeatAt IS NOT NULL
                        AND LastMemberHeartbeatAt < @ExpireBefore
                    )
                    """;
                selectCommand.Parameters.Add(Parameter("@ExpireBefore", expireBefore));

                await using var reader = await selectCommand.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    staleSessions.Add(new ExpiredQueuedSessionInfo
                    {
                        SessionId = reader.GetString(0),
                        MemberId = reader.GetString(1),
                        ServiceMode = reader.GetString(2)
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
                if (string.Equals(staleSession.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase))
                {
                    await ExecuteAsync(connection, transaction, """
                        UPDATE dbo.ConsultationSessions
                        SET LastMemberHeartbeatAt = NULL
                        WHERE Id = @SessionId
                        """, [
                        Parameter("@SessionId", staleSession.SessionId)
                    ]);

                    await InsertActionLogAsync(connection, transaction, "session.online_chat.presence_expire", new Dictionary<string, string>
                    {
                        ["sessionId"] = staleSession.SessionId,
                        ["memberId"] = staleSession.MemberId
                    });
                    continue;
                }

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

            foreach (var item in items)
            {
                NormalizePlanItemPricing(item);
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
                            PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate,
                            PackageSize, PackageCount, BulkDiscountRate, Quantity, Days, DiscountAmount, Subtotal
                        )
                        VALUES (
                            @PlanId, @ProductId, @ProductName, @Sku, @Line, @ProductRole, @OriginalUnitPrice, @UnitPrice, @DiscountRate,
                            @PackageSize, @PackageCount, @BulkDiscountRate, @Quantity, @Days, @DiscountAmount, @Subtotal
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
                        Parameter("@PackageSize", item.PackageSize <= 0 ? 1 : item.PackageSize),
                        Parameter("@PackageCount", item.PackageCount <= 0 ? item.Quantity : item.PackageCount),
                        Parameter("@BulkDiscountRate", item.BulkDiscountRate <= 0 ? 100m : item.BulkDiscountRate),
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

            await ValidateRequiredSchemaAsync(connection);

            _schemaReady = true;
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private static async Task ValidateRequiredSchemaAsync(SqlConnection connection)
    {
        var issues = new List<string>();

        foreach (var table in new[]
                 {
                     "Members",
                     "Consultants",
                     "AdminUsers",
                     "HomeCategorySections",
                     "SyndromeCategories",
                     "SyndromeChildCategories",
                     "Products",
                     "ProductFoodMedicineIngredients",
                     "ProductMedia",
                     "CustomerFeedbacks",
                     "CustomerFeedbackMedia",
                     "ConsultationSessions",
                     "DiagnosisRecords",
                     "TherapyPlans",
                     "PaymentOrders",
                     "FulfillmentOrders",
                     "MemberHomeSettings",
                     "ConsultationSettings",
                     "PaymentSettings",
                     "TreatmentCycleSettings",
                     "TreatmentCycleOptions",
                     "MallBulkDiscountSettings",
                     "MallBulkDiscountOptions",
                     "TeaAddonGiftSettings",
                     "TeaTreatmentSolutions",
                     "FoodMedicineMaterials",
                     "FoodMedicineMaterialTags",
                     "SearchHotKeywords",
                     "RegionProvinces",
                     "RegionCities",
                     "RegionDistricts"
                 })
        {
            if (!await TableExistsAsync(connection, "dbo", table))
            {
                issues.Add($"缺少数据表 dbo.{table}");
            }
        }

        foreach (var (table, column) in new[]
                 {
                     ("Products", "ProductNumber"),
                     ("HomeCategorySections", "Id"),
                     ("HomeCategorySections", "Code"),
                     ("HomeCategorySections", "Title"),
                     ("HomeCategorySections", "Subtitle"),
                     ("HomeCategorySections", "MoreLabel"),
                     ("HomeCategorySections", "RouteType"),
                     ("HomeCategorySections", "SortOrder"),
                     ("HomeCategorySections", "Active"),
                     ("SyndromeCategories", "HomeSectionId"),
                     ("Products", "TeaAddonGiftEnabled"),
                     ("CustomerFeedbacks", "StartTreatmentAt"),
                     ("SyndromeChildCategories", "LogoImageUrl"),
                     ("SyndromeChildCategories", "TongueImageIsUniqueDiagnosis"),
                     ("CommonSymptoms", "IsUniqueDiagnosis"),
                     ("CustomerFeedbackMedia", "Id"),
                     ("CustomerFeedbackMedia", "FeedbackId"),
                     ("CustomerFeedbackMedia", "MediaType"),
                     ("CustomerFeedbackMedia", "MediaStage"),
                     ("CustomerFeedbackMedia", "StorageUrl"),
                     ("CustomerFeedbackMedia", "SortOrder"),
                     ("CustomerFeedbackMedia", "CreatedAt"),
                     ("MemberHomeSettings", "Id"),
                     ("MemberHomeSettings", "BackgroundImageUrl"),
                     ("MemberHomeSettings", "BrandLogoImageUrl"),
                     ("MemberHomeSettings", "BrandName"),
                     ("MemberHomeSettings", "BrandDescription"),
                     ("MemberHomeSettings", "UpdatedAt"),
                     ("ConsultationSettings", "Id"),
                     ("ConsultationSettings", "LiveVideoEnabled"),
                     ("ConsultationSettings", "OnlineChatWelcomeMessage"),
                     ("ConsultationSettings", "UpdatedAt"),
                     ("PaymentSettings", "Id"),
                     ("PaymentSettings", "WalletPaymentEnabled"),
                     ("PaymentSettings", "UpdatedAt"),
                     ("TreatmentCycleSettings", "Id"),
                     ("TreatmentCycleSettings", "DefaultDays"),
                     ("TreatmentCycleSettings", "PromptText"),
                     ("TreatmentCycleSettings", "UpdatedAt"),
                     ("TreatmentCycleOptions", "Id"),
                     ("TreatmentCycleOptions", "Days"),
                     ("TreatmentCycleOptions", "Label"),
                     ("TreatmentCycleOptions", "SortOrder"),
                     ("TreatmentCycleOptions", "Active"),
                     ("TreatmentCycleOptions", "UpdatedAt"),
                     ("MallBulkDiscountSettings", "Id"),
                     ("MallBulkDiscountSettings", "UpdatedAt"),
                     ("MallBulkDiscountOptions", "Id"),
                     ("MallBulkDiscountOptions", "PackageSize"),
                     ("MallBulkDiscountOptions", "Label"),
                     ("MallBulkDiscountOptions", "DiscountRate"),
                     ("MallBulkDiscountOptions", "SortOrder"),
                     ("MallBulkDiscountOptions", "Active"),
                     ("MallBulkDiscountOptions", "Recommended"),
                     ("MallBulkDiscountOptions", "UpdatedAt"),
                     ("TeaAddonGiftSettings", "Id"),
                     ("TeaAddonGiftSettings", "GlobalFreeEnabled"),
                     ("TeaAddonGiftSettings", "UpdatedAt"),
                     ("TeaTreatmentSolutions", "Id"),
                     ("TeaTreatmentSolutions", "SecondaryCategoryId"),
                     ("TeaTreatmentSolutions", "ProductId"),
                     ("TeaTreatmentSolutions", "ImageUrl"),
                     ("TeaTreatmentSolutions", "Name"),
                     ("TeaTreatmentSolutions", "Description"),
                     ("TeaTreatmentSolutions", "Days"),
                     ("TeaTreatmentSolutions", "Price"),
                     ("TeaTreatmentSolutions", "Tags"),
                     ("TeaTreatmentSolutions", "SortOrder"),
                     ("TeaTreatmentSolutions", "Active"),
                     ("TeaTreatmentSolutions", "CreatedAt"),
                     ("TeaTreatmentSolutions", "UpdatedAt"),
                     ("PlanItems", "PackageSize"),
                     ("PlanItems", "PackageCount"),
                     ("PlanItems", "BulkDiscountRate"),
                     ("FoodMedicineMaterials", "Id"),
                     ("FoodMedicineMaterials", "Name"),
                     ("FoodMedicineMaterials", "AliasNames"),
                     ("FoodMedicineMaterials", "OfficialSourceBatch"),
                     ("FoodMedicineMaterials", "Category"),
                     ("FoodMedicineMaterials", "ImageUrl"),
                     ("FoodMedicineMaterials", "NatureFlavor"),
                     ("FoodMedicineMaterials", "TraditionalDirection"),
                     ("FoodMedicineMaterials", "PlainEffectSummary"),
                     ("FoodMedicineMaterials", "SuitableFor"),
                     ("FoodMedicineMaterials", "UsageSuggestion"),
                     ("FoodMedicineMaterials", "Cautions"),
                     ("FoodMedicineMaterials", "NotForMedicalClaim"),
                     ("FoodMedicineMaterials", "SortOrder"),
                     ("FoodMedicineMaterials", "Active"),
                     ("FoodMedicineMaterials", "UpdatedAt"),
                     ("FoodMedicineMaterialTags", "MaterialId"),
                     ("FoodMedicineMaterialTags", "Tag"),
                     ("ProductFoodMedicineIngredients", "Id"),
                     ("ProductFoodMedicineIngredients", "ProductId"),
                     ("ProductFoodMedicineIngredients", "MaterialId"),
                     ("ProductFoodMedicineIngredients", "AmountGrams"),
                     ("ProductFoodMedicineIngredients", "SortOrder"),
                     ("ProductFoodMedicineIngredients", "CreatedAt"),
                     ("ProductFoodMedicineIngredients", "UpdatedAt")
                 })
        {
            if (!await ColumnExistsAsync(connection, "dbo", table, column))
            {
                issues.Add($"缺少字段 dbo.{table}.{column}");
            }
        }

        if (await TableExistsAsync(connection, "dbo", "AppState"))
        {
            issues.Add("dbo.AppState 仍然存在，应通过迁移脚本删除");
        }

        if (await ColumnExistsAsync(connection, "dbo", "CustomerFeedbacks", "CoverImageUrl"))
        {
            issues.Add("dbo.CustomerFeedbacks.CoverImageUrl 仍然存在，应通过迁移脚本删除");
        }

        if (await ColumnExistsAsync(connection, "dbo", "CustomerFeedbacks", "VideoUrl"))
        {
            issues.Add("dbo.CustomerFeedbacks.VideoUrl 仍然存在，应通过迁移脚本删除");
        }

        if (await ColumnExistsAsync(connection, "dbo", "Products", "ProductNumber") &&
            await ColumnIsNullableAsync(connection, "dbo", "Products", "ProductNumber"))
        {
            issues.Add("dbo.Products.ProductNumber 仍允许 NULL，应通过迁移脚本改为 NOT NULL");
        }

        if (!await IndexExistsAsync(connection, "dbo", "Products", "IX_Products_ProductNumber"))
        {
            issues.Add("缺少索引 dbo.Products.IX_Products_ProductNumber");
        }

        if (!await IndexExistsAsync(connection, "dbo", "CustomerFeedbackMedia", "IX_CustomerFeedbackMedia_Feedback"))
        {
            issues.Add("缺少索引 dbo.CustomerFeedbackMedia.IX_CustomerFeedbackMedia_Feedback");
        }

        if (!await IndexExistsAsync(connection, "dbo", "FoodMedicineMaterials", "IX_FoodMedicineMaterials_Name"))
        {
            issues.Add("缺少索引 dbo.FoodMedicineMaterials.IX_FoodMedicineMaterials_Name");
        }

        if (!await IndexExistsAsync(connection, "dbo", "FoodMedicineMaterialTags", "IX_FoodMedicineMaterialTags_Tag"))
        {
            issues.Add("缺少索引 dbo.FoodMedicineMaterialTags.IX_FoodMedicineMaterialTags_Tag");
        }

        if (!await IndexExistsAsync(connection, "dbo", "ProductFoodMedicineIngredients", "IX_ProductFoodMedicineIngredients_Product"))
        {
            issues.Add("缺少索引 dbo.ProductFoodMedicineIngredients.IX_ProductFoodMedicineIngredients_Product");
        }

        if (!await IndexExistsAsync(connection, "dbo", "TeaTreatmentSolutions", "IX_TeaTreatmentSolutions_SecondaryCategory"))
        {
            issues.Add("缺少索引 dbo.TeaTreatmentSolutions.IX_TeaTreatmentSolutions_SecondaryCategory");
        }

        if (issues.Count > 0)
        {
            throw new InvalidOperationException(
                "数据库结构未完成迁移，API 启动已停止。请先备份数据库并执行：powershell -ExecutionPolicy Bypass -File .\\database\\sqlserver\\migrate.ps1。问题：" +
                string.Join("；", issues));
        }
    }

    private static async Task<bool> TableExistsAsync(SqlConnection connection, string schemaName, string tableName)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(1)
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_SCHEMA = @SchemaName
              AND TABLE_NAME = @TableName
              AND TABLE_TYPE = 'BASE TABLE'
            """;
        command.Parameters.Add(Parameter("@SchemaName", schemaName));
        command.Parameters.Add(Parameter("@TableName", tableName));
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    private static async Task<bool> ColumnExistsAsync(SqlConnection connection, string schemaName, string tableName, string columnName)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(1)
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @SchemaName
              AND TABLE_NAME = @TableName
              AND COLUMN_NAME = @ColumnName
            """;
        command.Parameters.Add(Parameter("@SchemaName", schemaName));
        command.Parameters.Add(Parameter("@TableName", tableName));
        command.Parameters.Add(Parameter("@ColumnName", columnName));
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    private static async Task<bool> ColumnIsNullableAsync(SqlConnection connection, string schemaName, string tableName, string columnName)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT IS_NULLABLE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @SchemaName
              AND TABLE_NAME = @TableName
              AND COLUMN_NAME = @ColumnName
            """;
        command.Parameters.Add(Parameter("@SchemaName", schemaName));
        command.Parameters.Add(Parameter("@TableName", tableName));
        command.Parameters.Add(Parameter("@ColumnName", columnName));
        var result = await command.ExecuteScalarAsync();
        return string.Equals(result?.ToString(), "YES", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> IndexExistsAsync(SqlConnection connection, string schemaName, string tableName, string indexName)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(1)
            FROM sys.indexes index_info
            INNER JOIN sys.tables table_info ON table_info.object_id = index_info.object_id
            INNER JOIN sys.schemas schema_info ON schema_info.schema_id = table_info.schema_id
            WHERE schema_info.name = @SchemaName
              AND table_info.name = @TableName
              AND index_info.name = @IndexName
            """;
        command.Parameters.Add(Parameter("@SchemaName", schemaName));
        command.Parameters.Add(Parameter("@TableName", tableName));
        command.Parameters.Add(Parameter("@IndexName", indexName));
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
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

    private async Task<PlatformState> LoadNormalizedStateAsync(SqlConnection connection)
    {
        var state = new PlatformState
        {
            Members = await LoadMembersAsync(connection),
            MembershipLevels = await LoadMembershipLevelsAsync(connection),
            Consultants = await LoadConsultantsAsync(connection),
            Admins = await LoadAdminsAsync(connection),
            HomeCategorySections = await LoadHomeCategorySectionsAsync(connection),
            Categories = await LoadCategoriesAsync(connection),
            Products = await LoadProductsAsync(connection),
            Sessions = await LoadSessionsAsync(connection),
            DiagnosisRecords = await LoadDiagnosisRecordsAsync(connection),
            TherapyPlans = await LoadPlansAsync(connection),
            PaymentOrders = await LoadPaymentOrdersAsync(connection),
            FulfillmentOrders = await LoadFulfillmentOrdersAsync(connection),
            MemberHomeSettings = await LoadMemberHomeSettingsAsync(connection),
            ConsultationSettings = await LoadConsultationSettingsAsync(connection),
            PaymentSettings = await LoadPaymentSettingsAsync(connection),
            TreatmentCycleSettings = await LoadTreatmentCycleSettingsAsync(connection),
            TreatmentCycleOptions = await LoadTreatmentCycleOptionsAsync(connection),
            ConstitutionTypes = await LoadConstitutionTypesAsync(connection),
            SyndromeChildConstitutionPlans = await LoadSyndromeChildConstitutionPlansAsync(connection),
            MallBulkDiscountSettings = await LoadMallBulkDiscountSettingsAsync(connection),
            MallBulkDiscountOptions = await LoadMallBulkDiscountOptionsAsync(connection),
            TeaAddonGiftSettings = await LoadTeaAddonGiftSettingsAsync(connection),
            TeaTreatmentSolutions = await LoadTeaTreatmentSolutionsAsync(connection),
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
            FoodMedicineMaterials = await LoadFoodMedicineMaterialsAsync(connection),
            FoodMedicineMaterialTags = await LoadFoodMedicineMaterialTagsAsync(connection),
            CustomerFeedbacks = await LoadCustomerFeedbacksAsync(connection),
            CustomerFeedbackMedia = await LoadCustomerFeedbackMediaAsync(connection),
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

    private async Task<List<HomeCategorySection>> LoadHomeCategorySectionsAsync(SqlConnection connection)
    {
        var sections = new List<HomeCategorySection>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Code, Title, Subtitle, MoreLabel, RouteType, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.HomeCategorySections
            ORDER BY SortOrder, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            sections.Add(new HomeCategorySection
            {
                Id = reader.GetString(0),
                Code = reader.GetString(1),
                Title = reader.GetString(2),
                Subtitle = reader.GetString(3),
                MoreLabel = reader.GetString(4),
                RouteType = reader.GetString(5),
                SortOrder = reader.GetInt32(6),
                Active = reader.GetBoolean(7),
                CreatedAt = reader.GetDateTime(8),
                UpdatedAt = reader.GetDateTime(9)
            });
        }

        return sections;
    }

    private async Task<List<SyndromeCategory>> LoadCategoriesAsync(SqlConnection connection)
    {
        var categories = new List<SyndromeCategory>();
        var lookup = new Dictionary<string, SyndromeCategory>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, HomeSectionId, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active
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
                    HomeSectionId = reader.GetString(6),
                    FunctionDescriptionEnabled = reader.GetBoolean(7),
                    FunctionDescriptionHtml = reader.GetString(8),
                    Active = reader.GetBoolean(9)
                };
                categories.Add(category);
                lookup[category.Id] = category;
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, CategoryId, Name, SortOrder, Description, LogoImageUrl, TongueImageUrl, TongueDescription, TongueImageIsUniqueDiagnosis, Active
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
                    LogoImageUrl = reader.GetString(5),
                    TongueImageUrl = reader.GetString(6),
                    TongueDescription = reader.GetString(7),
                    TongueImageIsUniqueDiagnosis = reader.GetBoolean(8),
                    Active = reader.GetBoolean(9)
                });
            }
        }

        var childLookup = categories
            .SelectMany(item => item.Children)
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, SecondaryCategoryId, Name, Active, SortOrder, Remark, IsUniqueDiagnosis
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
                    Remark = reader.GetString(5),
                    IsUniqueDiagnosis = reader.GetBoolean(6)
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

    private async Task<List<ConstitutionType>> LoadConstitutionTypesAsync(SqlConnection connection)
    {
        var items = new List<ConstitutionType>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Code, Name, NickName, CoreFeatures, ExternalSigns, CommonProblems,
                   UserFriendlySummary, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.ConstitutionTypes
            ORDER BY SortOrder, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new ConstitutionType
            {
                Id = reader.GetString(0),
                Code = reader.GetString(1),
                Name = reader.GetString(2),
                NickName = reader.GetString(3),
                CoreFeatures = reader.GetString(4),
                ExternalSigns = reader.GetString(5),
                CommonProblems = reader.GetString(6),
                UserFriendlySummary = reader.GetString(7),
                SortOrder = reader.GetInt32(8),
                Active = reader.GetBoolean(9),
                CreatedAt = reader.GetDateTime(10),
                UpdatedAt = reader.GetDateTime(11)
            });
        }

        return items;
    }

    private async Task<List<SyndromeChildConstitutionPlan>> LoadSyndromeChildConstitutionPlansAsync(SqlConnection connection)
    {
        var items = new List<SyndromeChildConstitutionPlan>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SecondaryCategoryId, ConstitutionTypeId, ConstitutionPatternName, MainFeatures,
                   TeaTherapyPrinciple, TeaTreatmentSolutionId, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.SyndromeChildConstitutionPlans
            ORDER BY SecondaryCategoryId, SortOrder, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new SyndromeChildConstitutionPlan
            {
                Id = reader.GetString(0),
                SecondaryCategoryId = reader.GetString(1),
                ConstitutionTypeId = reader.GetString(2),
                ConstitutionPatternName = reader.GetString(3),
                MainFeatures = reader.GetString(4),
                TeaTherapyPrinciple = reader.GetString(5),
                TeaTreatmentSolutionId = reader.IsDBNull(6) ? null : reader.GetString(6),
                SortOrder = reader.GetInt32(7),
                Active = reader.GetBoolean(8),
                CreatedAt = reader.GetDateTime(9),
                UpdatedAt = reader.GetDateTime(10)
            });
        }

        return items;
    }

    private async Task<List<Product>> LoadProductsAsync(SqlConnection connection)
    {
        var products = new List<Product>();
        var lookup = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT Id, Sku, ProductNumber, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
                       HomeRecommended, HomeRecommendSortOrder, HomeRecommendBadge, HomeRecommendText,
                       TeaAddonGiftEnabled, Active, CreatedAt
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
                    ProductNumber = reader.GetString(2),
                    Name = reader.GetString(3),
                    Line = reader.GetString(4),
                    Price = reader.GetDecimal(5),
                    BaseSalesCount = reader.GetInt32(6),
                    SortOrder = reader.GetInt32(7),
                    PrimaryCategoryId = reader.GetString(8),
                    SecondaryCategoryId = reader.GetString(9),
                    SuitableFor = reader.GetString(10),
                    Contraindications = reader.GetString(11),
                    HomeRecommended = reader.GetBoolean(12),
                    HomeRecommendSortOrder = reader.GetInt32(13),
                    HomeRecommendBadge = reader.GetString(14),
                    HomeRecommendText = reader.GetString(15),
                    TeaAddonGiftEnabled = reader.GetBoolean(16),
                    Active = reader.GetBoolean(17),
                    CreatedAt = reader.GetDateTime(18)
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

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT ingredient.Id, ingredient.ProductId, ingredient.MaterialId,
                       material.Name, material.Category, material.OfficialSourceBatch,
                       ingredient.AmountGrams, ingredient.SortOrder, ingredient.CreatedAt, ingredient.UpdatedAt
                FROM dbo.ProductFoodMedicineIngredients ingredient
                INNER JOIN dbo.FoodMedicineMaterials material ON material.Id = ingredient.MaterialId
                ORDER BY ingredient.ProductId, ingredient.SortOrder, ingredient.Id
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (lookup.TryGetValue(reader.GetString(1), out var product))
                {
                    product.Ingredients.Add(new ProductFoodMedicineIngredient
                    {
                        Id = reader.GetString(0),
                        ProductId = reader.GetString(1),
                        MaterialId = reader.GetString(2),
                        MaterialName = reader.GetString(3),
                        MaterialCategory = reader.GetString(4),
                        MaterialOfficialSourceBatch = reader.GetString(5),
                        AmountGrams = reader.GetDecimal(6),
                        SortOrder = reader.GetInt32(7),
                        CreatedAt = reader.GetDateTime(8),
                        UpdatedAt = reader.GetDateTime(9)
                    });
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
                SELECT PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate,
                       PackageSize, PackageCount, BulkDiscountRate, Quantity, Days, DiscountAmount, Subtotal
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

                var planItem = new PlanItem
                {
                    ProductId = reader.GetString(1),
                    ProductName = reader.GetString(2),
                    Sku = reader.GetString(3),
                    Line = reader.GetString(4),
                    ProductRole = reader.GetString(5),
                    OriginalUnitPrice = reader.GetDecimal(6),
                    UnitPrice = reader.GetDecimal(7),
                    DiscountRate = reader.GetDecimal(8),
                    PackageSize = reader.GetInt32(9),
                    PackageCount = reader.GetInt32(10),
                    BulkDiscountRate = reader.GetDecimal(11),
                    Quantity = reader.GetInt32(12),
                    Days = reader.GetInt32(13),
                    DiscountAmount = reader.GetDecimal(14),
                    Subtotal = reader.GetDecimal(15)
                };
                NormalizePlanItemPricing(planItem);
                plan.PlanItems.Add(planItem);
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

    private async Task<MemberHomeSettings> LoadMemberHomeSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) BackgroundImageUrl, BrandLogoImageUrl, BrandName, BrandDescription, UpdatedAt
            FROM dbo.MemberHomeSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new MemberHomeSettings();
        }

        return new MemberHomeSettings
        {
            BackgroundImageUrl = reader.GetString(0),
            BrandLogoImageUrl = reader.GetString(1),
            BrandName = reader.GetString(2),
            BrandDescription = reader.GetString(3),
            UpdatedAt = reader.GetDateTime(4)
        };
    }

    private async Task<ConsultationSettings> LoadConsultationSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) LiveVideoEnabled, OnlineChatWelcomeMessage, UpdatedAt
            FROM dbo.ConsultationSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new ConsultationSettings();
        }

        return new ConsultationSettings
        {
            LiveVideoEnabled = reader.GetBoolean(0),
            OnlineChatWelcomeMessage = reader.IsDBNull(1) ? DefaultOnlineChatWelcomeMessage : reader.GetString(1),
            UpdatedAt = reader.GetDateTime(2)
        };
    }

    private async Task<PaymentSettings> LoadPaymentSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) WalletPaymentEnabled, UpdatedAt
            FROM dbo.PaymentSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new PaymentSettings();
        }

        return new PaymentSettings
        {
            WalletPaymentEnabled = reader.GetBoolean(0),
            UpdatedAt = reader.GetDateTime(1)
        };
    }

    private async Task<TreatmentCycleSettings> LoadTreatmentCycleSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) DefaultDays, PromptText, UpdatedAt
            FROM dbo.TreatmentCycleSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new TreatmentCycleSettings();
        }

        return new TreatmentCycleSettings
        {
            DefaultDays = reader.GetInt32(0),
            PromptText = reader.GetString(1),
            UpdatedAt = reader.GetDateTime(2)
        };
    }

    private async Task<List<TreatmentCycleOption>> LoadTreatmentCycleOptionsAsync(SqlConnection connection)
    {
        var options = new List<TreatmentCycleOption>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Days, Label, SortOrder, Active, UpdatedAt
            FROM dbo.TreatmentCycleOptions
            ORDER BY SortOrder, Days
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            options.Add(new TreatmentCycleOption
            {
                Id = reader.GetString(0),
                Days = reader.GetInt32(1),
                Label = reader.GetString(2),
                SortOrder = reader.GetInt32(3),
                Active = reader.GetBoolean(4),
                UpdatedAt = reader.GetDateTime(5)
            });
        }

        return options;
    }

    private async Task<MallBulkDiscountSettings> LoadMallBulkDiscountSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) UpdatedAt
            FROM dbo.MallBulkDiscountSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new MallBulkDiscountSettings();
        }

        return new MallBulkDiscountSettings
        {
            UpdatedAt = reader.GetDateTime(0)
        };
    }

    private async Task<List<MallBulkDiscountOption>> LoadMallBulkDiscountOptionsAsync(SqlConnection connection)
    {
        var options = new List<MallBulkDiscountOption>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PackageSize, Label, DiscountRate, SortOrder, Active, Recommended, UpdatedAt
            FROM dbo.MallBulkDiscountOptions
            ORDER BY SortOrder, PackageSize
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            options.Add(new MallBulkDiscountOption
            {
                Id = reader.GetString(0),
                PackageSize = reader.GetInt32(1),
                Label = reader.GetString(2),
                DiscountRate = reader.GetDecimal(3),
                SortOrder = reader.GetInt32(4),
                Active = reader.GetBoolean(5),
                Recommended = reader.GetBoolean(6),
                UpdatedAt = reader.GetDateTime(7)
            });
        }

        return options;
    }

    private async Task<TeaAddonGiftSettings> LoadTeaAddonGiftSettingsAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT TOP (1) GlobalFreeEnabled, UpdatedAt
            FROM dbo.TeaAddonGiftSettings
            ORDER BY Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return new TeaAddonGiftSettings();
        }

        return new TeaAddonGiftSettings
        {
            GlobalFreeEnabled = reader.GetBoolean(0),
            UpdatedAt = reader.GetDateTime(1)
        };
    }

    private async Task<List<TeaTreatmentSolution>> LoadTeaTreatmentSolutionsAsync(SqlConnection connection)
    {
        var solutions = new List<TeaTreatmentSolution>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, SecondaryCategoryId, ProductId, ImageUrl, Name, [Description],
                   Days, Price, Tags, SortOrder, Active, CreatedAt, UpdatedAt
            FROM dbo.TeaTreatmentSolutions
            ORDER BY SecondaryCategoryId, SortOrder, CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            solutions.Add(new TeaTreatmentSolution
            {
                Id = reader.GetString(0),
                SecondaryCategoryId = reader.GetString(1),
                ProductId = reader.GetString(2),
                ImageUrl = reader.GetString(3),
                Name = reader.GetString(4),
                Description = reader.GetString(5),
                Days = reader.GetInt32(6),
                Price = reader.GetDecimal(7),
                Tags = SplitDelimitedValues(reader.GetString(8)),
                SortOrder = reader.GetInt32(9),
                Active = reader.GetBoolean(10),
                CreatedAt = reader.GetDateTime(11),
                UpdatedAt = reader.GetDateTime(12)
            });
        }

        return solutions;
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

    private async Task<List<FoodMedicineMaterial>> LoadFoodMedicineMaterialsAsync(SqlConnection connection)
    {
        var materials = new List<FoodMedicineMaterial>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, AliasNames, OfficialSourceBatch, Category, NatureFlavor,
                   TraditionalDirection, PlainEffectSummary, SuitableFor, UsageSuggestion,
                   Cautions, NotForMedicalClaim, SortOrder, Active, UpdatedAt, ImageUrl
            FROM dbo.FoodMedicineMaterials
            ORDER BY SortOrder, Name
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            materials.Add(new FoodMedicineMaterial
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                AliasNames = reader.GetString(2),
                OfficialSourceBatch = reader.GetString(3),
                Category = reader.GetString(4),
                NatureFlavor = reader.GetString(5),
                TraditionalDirection = reader.GetString(6),
                PlainEffectSummary = reader.GetString(7),
                SuitableFor = reader.GetString(8),
                UsageSuggestion = reader.GetString(9),
                Cautions = reader.GetString(10),
                NotForMedicalClaim = reader.GetString(11),
                SortOrder = reader.GetInt32(12),
                Active = reader.GetBoolean(13),
                UpdatedAt = reader.GetDateTime(14),
                ImageUrl = reader.GetString(15)
            });
        }

        return materials;
    }

    private async Task<List<FoodMedicineMaterialTag>> LoadFoodMedicineMaterialTagsAsync(SqlConnection connection)
    {
        var tags = new List<FoodMedicineMaterialTag>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT MaterialId, Tag
            FROM dbo.FoodMedicineMaterialTags
            ORDER BY MaterialId, Tag
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tags.Add(new FoodMedicineMaterialTag
            {
                MaterialId = reader.GetString(0),
                Tag = reader.GetString(1)
            });
        }

        return tags;
    }

    private async Task<List<CustomerFeedback>> LoadCustomerFeedbacksAsync(SqlConnection connection)
    {
        var feedbacks = new List<CustomerFeedback>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PrimaryCategoryId, SecondaryCategoryId, AnonymousName, AgeRange, DirectionText, CycleText,
                   StartTreatmentAt, Title, Summary, Content, EffectTags, SortOrder, Featured, Active, CreatedAt, UpdatedAt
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
                    StartTreatmentAt = reader.IsDBNull(7) ? null : reader.GetDateTime(7),
                    Title = reader.GetString(8),
                    Summary = reader.GetString(9),
                    Content = reader.GetString(10),
                    EffectTags = reader.GetString(11),
                    SortOrder = reader.GetInt32(12),
                    Featured = reader.GetBoolean(13),
                    Active = reader.GetBoolean(14),
                    CreatedAt = reader.GetDateTime(15),
                    UpdatedAt = reader.GetDateTime(16),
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

    private async Task<List<CustomerFeedbackMedia>> LoadCustomerFeedbackMediaAsync(SqlConnection connection)
    {
        var media = new List<CustomerFeedbackMedia>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, FeedbackId, MediaType, MediaStage, StorageUrl, SortOrder, CreatedAt
            FROM dbo.CustomerFeedbackMedia
            ORDER BY FeedbackId, SortOrder, CreatedAt, Id
            """;

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            media.Add(new CustomerFeedbackMedia
            {
                Id = reader.GetString(0),
                FeedbackId = reader.GetString(1),
                MediaType = reader.GetString(2),
                MediaStage = reader.GetString(3),
                StorageUrl = reader.GetString(4),
                SortOrder = reader.GetInt32(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }

        return media;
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
                ["customerFeedbackMedia"] = NextNumber(state.CustomerFeedbackMedia.Select(item => item.Id), "feedback-media-"),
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
                ["product"] = NextNumber(state.Products.Select(item => item.Id), "product-"),
                ["productMedia"] = NextNumber(state.ProductMedia.Select(item => item.Id), "product-media-"),
                ["productIngredient"] = NextNumber(state.Products.SelectMany(item => item.Ingredients).Select(item => item.Id), "product-ingredient-"),
                ["teaTreatmentSolution"] = NextNumber(state.TeaTreatmentSolutions.Select(item => item.Id), "tea-solution-"),
                ["wellnessClassArticle"] = NextNumber(state.WellnessClassArticles.Select(item => item.Id), "wellness-class-"),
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
    {
        var clone = JsonSerializer.Deserialize<PlatformState>(
                JsonSerializer.Serialize(state, _jsonOptions),
                _jsonOptions)
            ?? throw new InvalidOperationException("Failed to clone platform state.");

        RestoreSensitiveFields(state, clone);
        return clone;
    }

    private static void RestoreSensitiveFields(PlatformState source, PlatformState clone)
    {
        var memberPasswords = source.Members.ToDictionary(item => item.Id, item => item.Password, StringComparer.OrdinalIgnoreCase);
        foreach (var member in clone.Members)
        {
            if (memberPasswords.TryGetValue(member.Id, out var password))
            {
                member.Password = password;
            }
        }

        var consultantPasswords = source.Consultants.ToDictionary(item => item.Id, item => item.Password, StringComparer.OrdinalIgnoreCase);
        foreach (var consultant in clone.Consultants)
        {
            if (consultantPasswords.TryGetValue(consultant.Id, out var password))
            {
                consultant.Password = password;
            }
        }

        var adminPasswords = source.Admins.ToDictionary(item => item.Id, item => item.Password, StringComparer.OrdinalIgnoreCase);
        foreach (var admin in clone.Admins)
        {
            if (adminPasswords.TryGetValue(admin.Id, out var password))
            {
                admin.Password = password;
            }
        }

        var ingredientsByProduct = source.Products.ToDictionary(
            item => item.Id,
            item => item.Ingredients
                .Select(ingredient => new ProductFoodMedicineIngredient
                {
                    Id = ingredient.Id,
                    ProductId = ingredient.ProductId,
                    MaterialId = ingredient.MaterialId,
                    MaterialName = ingredient.MaterialName,
                    MaterialCategory = ingredient.MaterialCategory,
                    MaterialOfficialSourceBatch = ingredient.MaterialOfficialSourceBatch,
                    AmountGrams = ingredient.AmountGrams,
                    SortOrder = ingredient.SortOrder,
                    CreatedAt = ingredient.CreatedAt,
                    UpdatedAt = ingredient.UpdatedAt
                })
                .ToList(),
            StringComparer.OrdinalIgnoreCase);

        foreach (var product in clone.Products)
        {
            if (ingredientsByProduct.TryGetValue(product.Id, out var ingredients))
            {
                product.Ingredients = ingredients;
            }
        }
    }

    private static void EnsureProductNumbers(PlatformState state)
    {
        var needsNumber = new List<Product>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var product in state.Products.OrderBy(item => item.SortOrder).ThenBy(item => item.CreatedAt).ThenBy(item => item.Id))
        {
            var normalized = product.ProductNumber?.Trim() ?? string.Empty;
            if (IsValidProductNumber(normalized) && used.Add(normalized))
            {
                product.ProductNumber = normalized;
                continue;
            }

            product.ProductNumber = string.Empty;
            needsNumber.Add(product);
        }

        foreach (var product in needsNumber)
        {
            product.ProductNumber = NextProductNumber(state);
            used.Add(product.ProductNumber);
        }
    }

    private static string NextProductNumber(PlatformState state)
    {
        var used = state.Products
            .Select(item => item.ProductNumber?.Trim() ?? string.Empty)
            .Where(IsValidProductNumber)
            .ToHashSet(StringComparer.Ordinal);

        for (var value = 1; value <= 9999; value++)
        {
            var candidate = value.ToString("0000");
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("产品编号已用尽，请清理无效产品后再试。");
    }

    private static bool IsValidProductNumber(string value)
        => value.Length == 4 && value.All(char.IsDigit);

    private static void EnsureConsultationSettingsDefaults(PlatformState state)
    {
        state.ConsultationSettings ??= new ConsultationSettings();
        state.ConsultationSettings.OnlineChatWelcomeMessage ??= DefaultOnlineChatWelcomeMessage;
        if (state.ConsultationSettings.UpdatedAt == default)
        {
            state.ConsultationSettings.UpdatedAt = DateTime.UtcNow;
        }
    }

    private static void EnsurePaymentSettingsDefaults(PlatformState state)
    {
        state.PaymentSettings ??= new PaymentSettings();
        if (state.PaymentSettings.UpdatedAt == default)
        {
            state.PaymentSettings.UpdatedAt = DateTime.UtcNow;
        }
    }

    private static void EnsureTreatmentCycleSettingsDefaults(PlatformState state)
    {
        state.TreatmentCycleSettings ??= new TreatmentCycleSettings();
        if (state.TreatmentCycleSettings.DefaultDays <= 0)
        {
            state.TreatmentCycleSettings.DefaultDays = 20;
        }

        if (string.IsNullOrWhiteSpace(state.TreatmentCycleSettings.PromptText))
        {
            state.TreatmentCycleSettings.PromptText = "客服将根据您的情况给您联系，调整调理周期。";
        }

        if (state.TreatmentCycleSettings.UpdatedAt == default)
        {
            state.TreatmentCycleSettings.UpdatedAt = DateTime.UtcNow;
        }

        if (state.TreatmentCycleOptions.Count == 0)
        {
            var now = DateTime.UtcNow;
            state.TreatmentCycleOptions =
            [
                new() { Id = "cycle-option-10", Days = 10, Label = "尝试体验装", SortOrder = 1, Active = true, UpdatedAt = now },
                new() { Id = "cycle-option-20", Days = 20, Label = "精准调理周期", SortOrder = 2, Active = true, UpdatedAt = now },
                new() { Id = "cycle-option-30", Days = 30, Label = "慢性调理大周期", SortOrder = 3, Active = true, UpdatedAt = now }
            ];
        }

        if (!state.TreatmentCycleOptions.Any(item => item.Active && item.Days == state.TreatmentCycleSettings.DefaultDays))
        {
            state.TreatmentCycleSettings.DefaultDays = state.TreatmentCycleOptions
                .Where(item => item.Active)
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Days)
                .Select(item => item.Days)
                .FirstOrDefault(20);
        }
    }

    private static void EnsureMallBulkDiscountSettingsDefaults(PlatformState state)
    {
        state.MallBulkDiscountSettings ??= new MallBulkDiscountSettings();
        if (state.MallBulkDiscountSettings.UpdatedAt == default)
        {
            state.MallBulkDiscountSettings.UpdatedAt = DateTime.UtcNow;
        }

        if (state.MallBulkDiscountOptions.Count == 0)
        {
            state.MallBulkDiscountOptions = DefaultMallBulkDiscountOptions();
        }
        else
        {
            state.MallBulkDiscountOptions = state.MallBulkDiscountOptions
                .Where(item => item.PackageSize > 0)
                .GroupBy(item => item.PackageSize)
                .Select(group => group.OrderBy(item => item.SortOrder).First())
                .OrderBy(item => item.SortOrder <= 0 ? 999 : item.SortOrder)
                .ThenBy(item => item.PackageSize)
                .ToList();
        }

        if (!state.MallBulkDiscountOptions.Any(item => item.Active))
        {
            var first = state.MallBulkDiscountOptions.OrderBy(item => item.SortOrder).FirstOrDefault();
            if (first is not null)
            {
                first.Active = true;
            }
        }
    }

    private static void EnsureTeaAddonGiftSettingsDefaults(PlatformState state)
    {
        state.TeaAddonGiftSettings ??= new TeaAddonGiftSettings();
        if (state.TeaAddonGiftSettings.UpdatedAt == default)
        {
            state.TeaAddonGiftSettings.UpdatedAt = DateTime.UtcNow;
        }
    }

    private static List<MallBulkDiscountOption> DefaultMallBulkDiscountOptions()
    {
        var now = DateTime.UtcNow;
        return
        [
            new() { Id = "mall-bulk-1", PackageSize = 1, Label = "1份装", DiscountRate = 98m, SortOrder = 1, Active = true, Recommended = false, UpdatedAt = now },
            new() { Id = "mall-bulk-3", PackageSize = 3, Label = "3份装", DiscountRate = 92m, SortOrder = 2, Active = true, Recommended = false, UpdatedAt = now },
            new() { Id = "mall-bulk-5", PackageSize = 5, Label = "5份装", DiscountRate = 88m, SortOrder = 3, Active = true, Recommended = true, UpdatedAt = now }
        ];
    }

    private static void EnsureFoodMedicineMaterialDefaults(PlatformState state)
    {
        if (state.FoodMedicineMaterials.Count == 0)
        {
            state.FoodMedicineMaterials = FoodMedicineMaterialSeedData.BuildMaterials();
        }

        if (state.FoodMedicineMaterialTags.Count == 0)
        {
            state.FoodMedicineMaterialTags = FoodMedicineMaterialSeedData.BuildTags();
        }

        var activeMaterialIds = state.FoodMedicineMaterials
            .Select(item => item.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        state.FoodMedicineMaterialTags = state.FoodMedicineMaterialTags
            .Where(item => activeMaterialIds.Contains(item.MaterialId) && !string.IsNullOrWhiteSpace(item.Tag))
            .GroupBy(item => $"{item.MaterialId}::{item.Tag}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        foreach (var material in state.FoodMedicineMaterials)
        {
            material.AliasNames ??= string.Empty;
            material.ImageUrl = string.IsNullOrWhiteSpace(material.ImageUrl)
                ? $"/assets/food-medicine-materials/{material.Id}.png"
                : material.ImageUrl;
            material.NatureFlavor ??= string.Empty;
            material.NotForMedicalClaim = string.IsNullOrWhiteSpace(material.NotForMedicalClaim)
                ? "本信息仅作食疗科普，不替代诊疗建议"
                : material.NotForMedicalClaim;
            if (material.UpdatedAt == default)
            {
                material.UpdatedAt = DateTime.UtcNow;
            }
        }
    }

    private static void EnsureMemberHomeSettingsDefaults(PlatformState state)
    {
        state.MemberHomeSettings ??= new MemberHomeSettings();
        if (string.IsNullOrWhiteSpace(state.MemberHomeSettings.BackgroundImageUrl))
        {
            state.MemberHomeSettings.BackgroundImageUrl = "/assets/member-home-bg.svg";
        }

        state.MemberHomeSettings.BrandLogoImageUrl ??= "";

        if (string.IsNullOrWhiteSpace(state.MemberHomeSettings.BrandName))
        {
            state.MemberHomeSettings.BrandName = "一方食养馆";
        }

        if (string.IsNullOrWhiteSpace(state.MemberHomeSettings.BrandDescription))
        {
            state.MemberHomeSettings.BrandDescription = "一人一方 · 药膳食养会员制";
        }

        if (state.MemberHomeSettings.UpdatedAt == default)
        {
            state.MemberHomeSettings.UpdatedAt = DateTime.UtcNow;
        }
    }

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
            child.LogoImageUrl ??= string.Empty;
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
        state.CustomerFeedbackMedia ??= [];
        state.WellnessClassArticles ??= [];
        foreach (var article in state.WellnessClassArticles)
        {
            article.Title ??= string.Empty;
            article.Summary ??= string.Empty;
            article.CoverImageUrl ??= string.Empty;
            article.VideoUrl ??= string.Empty;
            article.ContentHtml ??= string.Empty;
            article.PrimaryCategoryId ??= string.Empty;
            article.SecondaryCategoryId ??= string.Empty;
            article.RelatedSolutionIds ??= [];
            article.AuthorName ??= string.Empty;
            article.Tags ??= [];
            article.PublishedAt = article.PublishedAt == default ? DateTime.UtcNow : article.PublishedAt;
            article.CreatedAt = article.CreatedAt == default ? article.PublishedAt : article.CreatedAt;
            article.UpdatedAt = article.UpdatedAt == default ? article.CreatedAt : article.UpdatedAt;
        }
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

    private static void NormalizePlanItemPricing(PlanItem item)
    {
        if (item.Days <= 0)
        {
            item.OriginalUnitPrice = decimal.Round(item.OriginalUnitPrice, 2);
            item.UnitPrice = decimal.Round(item.UnitPrice, 2);
            item.DiscountAmount = decimal.Round(Math.Max(0m, item.DiscountAmount), 2);
            item.Subtotal = decimal.Round(Math.Max(0m, item.Subtotal), 2);
            return;
        }

        var subtotal = decimal.Round(Math.Max(0m, item.Subtotal), 2);
        var discountAmount = decimal.Round(Math.Max(0m, item.DiscountAmount), 2);
        var originalAmount = decimal.Round(subtotal + discountAmount, 2);
        if (originalAmount <= 0m)
        {
            return;
        }

        var days = Math.Max(1, item.Days);
        var quantity = Math.Max(1, item.Quantity);
        var aggregateDailySubtotal = decimal.Round(item.UnitPrice * days, 2);
        var denominator = Math.Abs(aggregateDailySubtotal - subtotal) <= 0.2m
            ? days
            : checked(quantity * days);

        item.OriginalUnitPrice = decimal.Round(originalAmount / denominator, 2);
        item.UnitPrice = decimal.Round(subtotal / denominator, 2);
        item.DiscountAmount = discountAmount;
        item.Subtotal = subtotal;
        item.DiscountRate = item.OriginalUnitPrice > 0m
            ? decimal.Round(item.UnitPrice / item.OriginalUnitPrice * 100m, 2)
            : 100m;
    }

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

    private static async Task PreserveCredentialFieldsAsync(SqlConnection connection, SqlTransaction transaction, PlatformState state)
    {
        var memberPasswords = await LoadCredentialMapAsync(connection, transaction, "dbo.Members");
        foreach (var member in state.Members)
        {
            if (string.IsNullOrWhiteSpace(member.Password) &&
                memberPasswords.TryGetValue(member.Id, out var password) &&
                !string.IsNullOrWhiteSpace(password))
            {
                member.Password = password;
            }
        }

        var consultantPasswords = await LoadCredentialMapAsync(connection, transaction, "dbo.Consultants");
        foreach (var consultant in state.Consultants)
        {
            if (string.IsNullOrWhiteSpace(consultant.Password) &&
                consultantPasswords.TryGetValue(consultant.Id, out var password) &&
                !string.IsNullOrWhiteSpace(password))
            {
                consultant.Password = password;
            }
        }

        var adminPasswords = await LoadCredentialMapAsync(connection, transaction, "dbo.AdminUsers");
        foreach (var admin in state.Admins)
        {
            if (string.IsNullOrWhiteSpace(admin.Password) &&
                adminPasswords.TryGetValue(admin.Id, out var password) &&
                !string.IsNullOrWhiteSpace(password))
            {
                admin.Password = password;
            }
        }

        EnsureCredentialFieldsPresent(state);
    }

    private static async Task<Dictionary<string, string>> LoadCredentialMapAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string tableName)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT Id, [Password] FROM {tableName}";

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values[reader.GetString(0)] = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
        }

        return values;
    }

    private static void EnsureCredentialFieldsPresent(PlatformState state)
    {
        var emptyMember = state.Members.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Password));
        if (emptyMember is not null)
        {
            throw new InvalidOperationException($"会员 {emptyMember.Id} 的密码为空，已拒绝保存以避免覆盖数据库密码。");
        }

        var emptyConsultant = state.Consultants.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Password));
        if (emptyConsultant is not null)
        {
            throw new InvalidOperationException($"顾问 {emptyConsultant.Id} 的密码为空，已拒绝保存以避免覆盖数据库密码。");
        }

        var emptyAdmin = state.Admins.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Password));
        if (emptyAdmin is not null)
        {
            throw new InvalidOperationException($"管理员 {emptyAdmin.Id} 的密码为空，已拒绝保存以避免覆盖数据库密码。");
        }
    }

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

        foreach (var section in state.HomeCategorySections.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.HomeCategorySections (Id, Code, Title, Subtitle, MoreLabel, RouteType, SortOrder, Active, CreatedAt, UpdatedAt)
                VALUES (@Id, @Code, @Title, @Subtitle, @MoreLabel, @RouteType, @SortOrder, @Active, @CreatedAt, @UpdatedAt)
                """, [
                Parameter("@Id", section.Id),
                Parameter("@Code", section.Code),
                Parameter("@Title", section.Title),
                Parameter("@Subtitle", section.Subtitle ?? string.Empty),
                Parameter("@MoreLabel", string.IsNullOrWhiteSpace(section.MoreLabel) ? "查看更多" : section.MoreLabel),
                Parameter("@RouteType", string.IsNullOrWhiteSpace(section.RouteType) ? "search" : section.RouteType),
                Parameter("@SortOrder", section.SortOrder),
                Parameter("@Active", section.Active),
                Parameter("@CreatedAt", section.CreatedAt == default ? DateTime.UtcNow : section.CreatedAt),
                Parameter("@UpdatedAt", section.UpdatedAt == default ? DateTime.UtcNow : section.UpdatedAt)
            ]);
        }

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.MemberHomeSettings (Id, BackgroundImageUrl, BrandLogoImageUrl, BrandName, BrandDescription, UpdatedAt)
            VALUES (1, @BackgroundImageUrl, @BrandLogoImageUrl, @BrandName, @BrandDescription, @UpdatedAt)
            """, [
            Parameter("@BackgroundImageUrl", state.MemberHomeSettings.BackgroundImageUrl),
            Parameter("@BrandLogoImageUrl", state.MemberHomeSettings.BrandLogoImageUrl),
            Parameter("@BrandName", state.MemberHomeSettings.BrandName),
            Parameter("@BrandDescription", state.MemberHomeSettings.BrandDescription),
            Parameter("@UpdatedAt", state.MemberHomeSettings.UpdatedAt)
        ]);

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.ConsultationSettings (Id, LiveVideoEnabled, OnlineChatWelcomeMessage, UpdatedAt)
            VALUES (1, @LiveVideoEnabled, @OnlineChatWelcomeMessage, @UpdatedAt)
            """, [
            Parameter("@LiveVideoEnabled", state.ConsultationSettings.LiveVideoEnabled),
            Parameter("@OnlineChatWelcomeMessage", state.ConsultationSettings.OnlineChatWelcomeMessage ?? string.Empty),
            Parameter("@UpdatedAt", state.ConsultationSettings.UpdatedAt)
        ]);

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.PaymentSettings (Id, WalletPaymentEnabled, UpdatedAt)
            VALUES (1, @WalletPaymentEnabled, @UpdatedAt)
            """, [
            Parameter("@WalletPaymentEnabled", state.PaymentSettings.WalletPaymentEnabled),
            Parameter("@UpdatedAt", state.PaymentSettings.UpdatedAt)
        ]);

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.TreatmentCycleSettings (Id, DefaultDays, PromptText, UpdatedAt)
            VALUES (1, @DefaultDays, @PromptText, @UpdatedAt)
            """, [
            Parameter("@DefaultDays", state.TreatmentCycleSettings.DefaultDays),
            Parameter("@PromptText", state.TreatmentCycleSettings.PromptText),
            Parameter("@UpdatedAt", state.TreatmentCycleSettings.UpdatedAt)
        ]);

        foreach (var option in state.TreatmentCycleOptions.OrderBy(item => item.SortOrder).ThenBy(item => item.Days))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TreatmentCycleOptions (Id, Days, Label, SortOrder, Active, UpdatedAt)
                VALUES (@Id, @Days, @Label, @SortOrder, @Active, @UpdatedAt)
                """, [
                Parameter("@Id", option.Id),
                Parameter("@Days", option.Days),
                Parameter("@Label", option.Label),
                Parameter("@SortOrder", option.SortOrder),
                Parameter("@Active", option.Active),
                Parameter("@UpdatedAt", option.UpdatedAt)
            ]);
        }

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.MallBulkDiscountSettings (Id, UpdatedAt)
            VALUES (1, @UpdatedAt)
            """, [
            Parameter("@UpdatedAt", state.MallBulkDiscountSettings.UpdatedAt)
        ]);

        foreach (var option in state.MallBulkDiscountOptions.OrderBy(item => item.SortOrder).ThenBy(item => item.PackageSize))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.MallBulkDiscountOptions (Id, PackageSize, Label, DiscountRate, SortOrder, Active, Recommended, UpdatedAt)
                VALUES (@Id, @PackageSize, @Label, @DiscountRate, @SortOrder, @Active, @Recommended, @UpdatedAt)
                """, [
                Parameter("@Id", option.Id),
                Parameter("@PackageSize", option.PackageSize),
                Parameter("@Label", option.Label),
                Parameter("@DiscountRate", option.DiscountRate),
                Parameter("@SortOrder", option.SortOrder),
                Parameter("@Active", option.Active),
                Parameter("@Recommended", option.Recommended),
                Parameter("@UpdatedAt", option.UpdatedAt)
            ]);
        }

        await ExecuteAsync(connection, transaction, """
            INSERT INTO dbo.TeaAddonGiftSettings (Id, GlobalFreeEnabled, UpdatedAt)
            VALUES (1, @GlobalFreeEnabled, @UpdatedAt)
            """, [
            Parameter("@GlobalFreeEnabled", state.TeaAddonGiftSettings.GlobalFreeEnabled),
            Parameter("@UpdatedAt", state.TeaAddonGiftSettings.UpdatedAt)
        ]);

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

        foreach (var material in state.FoodMedicineMaterials.OrderBy(item => item.SortOrder).ThenBy(item => item.Name))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.FoodMedicineMaterials (
                    Id, Name, AliasNames, OfficialSourceBatch, Category, NatureFlavor,
                    TraditionalDirection, PlainEffectSummary, SuitableFor, UsageSuggestion,
                    Cautions, NotForMedicalClaim, SortOrder, Active, UpdatedAt, ImageUrl)
                VALUES (
                    @Id, @Name, @AliasNames, @OfficialSourceBatch, @Category, @NatureFlavor,
                    @TraditionalDirection, @PlainEffectSummary, @SuitableFor, @UsageSuggestion,
                    @Cautions, @NotForMedicalClaim, @SortOrder, @Active, @UpdatedAt, @ImageUrl)
                """, [
                Parameter("@Id", material.Id),
                Parameter("@Name", material.Name),
                Parameter("@AliasNames", material.AliasNames ?? string.Empty),
                Parameter("@OfficialSourceBatch", material.OfficialSourceBatch),
                Parameter("@Category", material.Category),
                Parameter("@NatureFlavor", material.NatureFlavor ?? string.Empty),
                Parameter("@TraditionalDirection", material.TraditionalDirection),
                Parameter("@PlainEffectSummary", material.PlainEffectSummary),
                Parameter("@SuitableFor", material.SuitableFor),
                Parameter("@UsageSuggestion", material.UsageSuggestion),
                Parameter("@Cautions", material.Cautions),
                Parameter("@NotForMedicalClaim", material.NotForMedicalClaim),
                Parameter("@SortOrder", material.SortOrder),
                Parameter("@Active", material.Active),
                Parameter("@UpdatedAt", material.UpdatedAt),
                Parameter("@ImageUrl", material.ImageUrl ?? string.Empty)
            ]);
        }

        var validMaterialIds = state.FoodMedicineMaterials.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in state.FoodMedicineMaterialTags
                     .Where(item => validMaterialIds.Contains(item.MaterialId) && !string.IsNullOrWhiteSpace(item.Tag))
                     .DistinctBy(item => $"{item.MaterialId}::{item.Tag}", StringComparer.OrdinalIgnoreCase)
                     .OrderBy(item => item.MaterialId)
                     .ThenBy(item => item.Tag))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.FoodMedicineMaterialTags (MaterialId, Tag)
                VALUES (@MaterialId, @Tag)
                """, [
                Parameter("@MaterialId", tag.MaterialId),
                Parameter("@Tag", tag.Tag)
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

        foreach (var constitution in state.ConstitutionTypes.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ConstitutionTypes (
                    Id, Code, Name, NickName, CoreFeatures, ExternalSigns, CommonProblems,
                    UserFriendlySummary, SortOrder, Active, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @Code, @Name, @NickName, @CoreFeatures, @ExternalSigns, @CommonProblems,
                    @UserFriendlySummary, @SortOrder, @Active, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", constitution.Id),
                Parameter("@Code", constitution.Code),
                Parameter("@Name", constitution.Name),
                Parameter("@NickName", constitution.NickName ?? string.Empty),
                Parameter("@CoreFeatures", constitution.CoreFeatures ?? string.Empty),
                Parameter("@ExternalSigns", constitution.ExternalSigns ?? string.Empty),
                Parameter("@CommonProblems", constitution.CommonProblems ?? string.Empty),
                Parameter("@UserFriendlySummary", constitution.UserFriendlySummary ?? string.Empty),
                Parameter("@SortOrder", constitution.SortOrder),
                Parameter("@Active", constitution.Active),
                Parameter("@CreatedAt", constitution.CreatedAt == default ? DateTime.UtcNow : constitution.CreatedAt),
                Parameter("@UpdatedAt", constitution.UpdatedAt == default ? DateTime.UtcNow : constitution.UpdatedAt)
            ]);
        }

        foreach (var category in state.Categories)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SyndromeCategories (Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, HomeSectionId, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active)
                VALUES (@Id, @Name, @SortOrder, @Description, @LogoImageUrl, @HomeGroup, @HomeSectionId, @FunctionDescriptionEnabled, @FunctionDescriptionHtml, @Active)
                """, [
                Parameter("@Id", category.Id),
                Parameter("@Name", category.Name),
                Parameter("@SortOrder", category.SortOrder),
                Parameter("@Description", category.Description ?? string.Empty),
                Parameter("@LogoImageUrl", category.LogoImageUrl ?? string.Empty),
                Parameter("@HomeGroup", string.IsNullOrWhiteSpace(category.HomeGroup) ? "common_disease" : category.HomeGroup),
                Parameter("@HomeSectionId", string.IsNullOrWhiteSpace(category.HomeSectionId) ? "home-section-common" : category.HomeSectionId),
                Parameter("@FunctionDescriptionEnabled", category.FunctionDescriptionEnabled),
                Parameter("@FunctionDescriptionHtml", category.FunctionDescriptionHtml ?? string.Empty),
                Parameter("@Active", category.Active)
            ]);

            foreach (var child in category.Children)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.SyndromeChildCategories (Id, CategoryId, Name, SortOrder, Description, LogoImageUrl, TongueImageUrl, TongueDescription, TongueImageIsUniqueDiagnosis, Active)
                    VALUES (@Id, @CategoryId, @Name, @SortOrder, @Description, @LogoImageUrl, @TongueImageUrl, @TongueDescription, @TongueImageIsUniqueDiagnosis, @Active)
                    """, [
                    Parameter("@Id", child.Id),
                    Parameter("@CategoryId", category.Id),
                    Parameter("@Name", child.Name),
                    Parameter("@SortOrder", child.SortOrder),
                    Parameter("@Description", child.Description ?? string.Empty),
                    Parameter("@LogoImageUrl", child.LogoImageUrl ?? string.Empty),
                    Parameter("@TongueImageUrl", child.TongueImageUrl ?? string.Empty),
                    Parameter("@TongueDescription", child.TongueDescription ?? string.Empty),
                    Parameter("@TongueImageIsUniqueDiagnosis", child.TongueImageIsUniqueDiagnosis),
                    Parameter("@Active", child.Active)
                ]);

                foreach (var commonSymptom in child.CommonSymptoms.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
                {
                    await ExecuteAsync(connection, transaction, """
                        INSERT INTO dbo.CommonSymptoms (Id, SecondaryCategoryId, Name, Active, SortOrder, Remark, IsUniqueDiagnosis)
                        VALUES (@Id, @SecondaryCategoryId, @Name, @Active, @SortOrder, @Remark, @IsUniqueDiagnosis)
                        """, [
                        Parameter("@Id", commonSymptom.Id),
                        Parameter("@SecondaryCategoryId", child.Id),
                        Parameter("@Name", commonSymptom.Name),
                        Parameter("@Active", commonSymptom.Active),
                        Parameter("@SortOrder", commonSymptom.SortOrder),
                        Parameter("@Remark", commonSymptom.Remark),
                        Parameter("@IsUniqueDiagnosis", commonSymptom.IsUniqueDiagnosis)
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
                    StartTreatmentAt, Title, Summary, Content, EffectTags, SortOrder, Featured, Active, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @PrimaryCategoryId, @SecondaryCategoryId, @AnonymousName, @AgeRange, @DirectionText, @CycleText,
                    @StartTreatmentAt, @Title, @Summary, @Content, @EffectTags, @SortOrder, @Featured, @Active, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", feedback.Id),
                Parameter("@PrimaryCategoryId", feedback.PrimaryCategoryId),
                Parameter("@SecondaryCategoryId", feedback.SecondaryCategoryId),
                Parameter("@AnonymousName", feedback.AnonymousName),
                Parameter("@AgeRange", feedback.AgeRange ?? string.Empty),
                Parameter("@DirectionText", feedback.DirectionText ?? string.Empty),
                Parameter("@CycleText", feedback.CycleText ?? string.Empty),
                Parameter("@StartTreatmentAt", feedback.StartTreatmentAt),
                Parameter("@Title", feedback.Title),
                Parameter("@Summary", feedback.Summary ?? string.Empty),
                Parameter("@Content", feedback.Content),
                Parameter("@EffectTags", feedback.EffectTags ?? string.Empty),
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

        foreach (var media in state.CustomerFeedbackMedia.OrderBy(item => item.FeedbackId).ThenBy(item => item.SortOrder).ThenBy(item => item.CreatedAt))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.CustomerFeedbackMedia (Id, FeedbackId, MediaType, MediaStage, StorageUrl, SortOrder, CreatedAt)
                VALUES (@Id, @FeedbackId, @MediaType, @MediaStage, @StorageUrl, @SortOrder, @CreatedAt)
                """, [
                Parameter("@Id", media.Id),
                Parameter("@FeedbackId", media.FeedbackId),
                Parameter("@MediaType", media.MediaType),
                Parameter("@MediaStage", string.IsNullOrWhiteSpace(media.MediaStage) ? "before" : media.MediaStage),
                Parameter("@StorageUrl", media.StorageUrl),
                Parameter("@SortOrder", media.SortOrder),
                Parameter("@CreatedAt", media.CreatedAt == default ? DateTime.UtcNow : media.CreatedAt)
            ]);
        }

        foreach (var product in state.Products)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.Products (
                    Id, Sku, ProductNumber, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
                    HomeRecommended, HomeRecommendSortOrder, HomeRecommendBadge, HomeRecommendText,
                    TeaAddonGiftEnabled, Active, CreatedAt
                )
                VALUES (
                    @Id, @Sku, @ProductNumber, @Name, @Line, @Price, @BaseSalesCount, @SortOrder, @PrimaryCategoryId, @SecondaryCategoryId, @SuitableFor, @Contraindications,
                    @HomeRecommended, @HomeRecommendSortOrder, @HomeRecommendBadge, @HomeRecommendText,
                    @TeaAddonGiftEnabled, @Active, @CreatedAt
                )
                """, [
                Parameter("@Id", product.Id),
                Parameter("@Sku", product.Sku),
                Parameter("@ProductNumber", product.ProductNumber),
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
                Parameter("@TeaAddonGiftEnabled", product.TeaAddonGiftEnabled),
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

            foreach (var ingredient in product.Ingredients.OrderBy(item => item.SortOrder).ThenBy(item => item.Id))
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.ProductFoodMedicineIngredients (
                        Id, ProductId, MaterialId, AmountGrams, SortOrder, CreatedAt, UpdatedAt
                    )
                    VALUES (
                        @Id, @ProductId, @MaterialId, @AmountGrams, @SortOrder, @CreatedAt, @UpdatedAt
                    )
                    """, [
                    Parameter("@Id", ingredient.Id),
                    Parameter("@ProductId", product.Id),
                    Parameter("@MaterialId", ingredient.MaterialId),
                    Parameter("@AmountGrams", ingredient.AmountGrams),
                    Parameter("@SortOrder", ingredient.SortOrder),
                    Parameter("@CreatedAt", ingredient.CreatedAt == default ? DateTime.UtcNow : ingredient.CreatedAt),
                    Parameter("@UpdatedAt", ingredient.UpdatedAt == default ? DateTime.UtcNow : ingredient.UpdatedAt)
                ]);
            }
        }

        foreach (var solution in state.TeaTreatmentSolutions
                     .OrderBy(item => item.SecondaryCategoryId)
                     .ThenBy(item => item.SortOrder)
                     .ThenBy(item => item.CreatedAt)
                     .ThenBy(item => item.Id))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.TeaTreatmentSolutions (
                    Id, SecondaryCategoryId, ProductId, ImageUrl, Name, [Description],
                    Days, Price, Tags, SortOrder, Active, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @SecondaryCategoryId, @ProductId, @ImageUrl, @Name, @Description,
                    @Days, @Price, @Tags, @SortOrder, @Active, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", solution.Id),
                Parameter("@SecondaryCategoryId", solution.SecondaryCategoryId),
                Parameter("@ProductId", solution.ProductId),
                Parameter("@ImageUrl", solution.ImageUrl ?? string.Empty),
                Parameter("@Name", solution.Name),
                Parameter("@Description", solution.Description ?? string.Empty),
                Parameter("@Days", solution.Days),
                Parameter("@Price", solution.Price),
                Parameter("@Tags", string.Join('、', solution.Tags.Where(item => !string.IsNullOrWhiteSpace(item)))),
                Parameter("@SortOrder", solution.SortOrder),
                Parameter("@Active", solution.Active),
                Parameter("@CreatedAt", solution.CreatedAt == default ? DateTime.UtcNow : solution.CreatedAt),
                Parameter("@UpdatedAt", solution.UpdatedAt == default ? DateTime.UtcNow : solution.UpdatedAt)
            ]);
        }

        foreach (var plan in state.SyndromeChildConstitutionPlans
                     .OrderBy(item => item.SecondaryCategoryId)
                     .ThenBy(item => item.SortOrder)
                     .ThenBy(item => item.Id))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.SyndromeChildConstitutionPlans (
                    Id, SecondaryCategoryId, ConstitutionTypeId, ConstitutionPatternName, MainFeatures,
                    TeaTherapyPrinciple, TeaTreatmentSolutionId, SortOrder, Active, CreatedAt, UpdatedAt
                )
                VALUES (
                    @Id, @SecondaryCategoryId, @ConstitutionTypeId, @ConstitutionPatternName, @MainFeatures,
                    @TeaTherapyPrinciple, @TeaTreatmentSolutionId, @SortOrder, @Active, @CreatedAt, @UpdatedAt
                )
                """, [
                Parameter("@Id", plan.Id),
                Parameter("@SecondaryCategoryId", plan.SecondaryCategoryId),
                Parameter("@ConstitutionTypeId", plan.ConstitutionTypeId),
                Parameter("@ConstitutionPatternName", plan.ConstitutionPatternName ?? string.Empty),
                Parameter("@MainFeatures", plan.MainFeatures ?? string.Empty),
                Parameter("@TeaTherapyPrinciple", plan.TeaTherapyPrinciple ?? string.Empty),
                Parameter("@TeaTreatmentSolutionId", string.IsNullOrWhiteSpace(plan.TeaTreatmentSolutionId) ? null : plan.TeaTreatmentSolutionId),
                Parameter("@SortOrder", plan.SortOrder),
                Parameter("@Active", plan.Active),
                Parameter("@CreatedAt", plan.CreatedAt == default ? DateTime.UtcNow : plan.CreatedAt),
                Parameter("@UpdatedAt", plan.UpdatedAt == default ? DateTime.UtcNow : plan.UpdatedAt)
            ]);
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
                        PlanId, ProductId, ProductName, Sku, [Line], ProductRole, OriginalUnitPrice, UnitPrice, DiscountRate,
                        PackageSize, PackageCount, BulkDiscountRate, Quantity, Days, DiscountAmount, Subtotal
                    )
                    VALUES (
                        @PlanId, @ProductId, @ProductName, @Sku, @Line, @ProductRole, @OriginalUnitPrice, @UnitPrice, @DiscountRate,
                        @PackageSize, @PackageCount, @BulkDiscountRate, @Quantity, @Days, @DiscountAmount, @Subtotal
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
                    Parameter("@PackageSize", item.PackageSize <= 0 ? 1 : item.PackageSize),
                    Parameter("@PackageCount", item.PackageCount <= 0 ? item.Quantity : item.PackageCount),
                    Parameter("@BulkDiscountRate", item.BulkDiscountRate <= 0 ? 100m : item.BulkDiscountRate),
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
            "dbo.MemberHomeSettings",
            "dbo.ConsultationSettings",
            "dbo.PaymentSettings",
            "dbo.TeaAddonGiftSettings",
            "dbo.MallBulkDiscountOptions",
            "dbo.MallBulkDiscountSettings",
            "dbo.TreatmentCycleOptions",
            "dbo.TreatmentCycleSettings",
            "dbo.PromotionSettings",
            "dbo.SearchHotKeywords",
            "dbo.SyndromeChildConstitutionPlans",
            "dbo.TeaTreatmentSolutions",
            "dbo.ProductFoodMedicineIngredients",
            "dbo.FoodMedicineMaterialTags",
            "dbo.FoodMedicineMaterials",
            "dbo.CustomerFeedbackMedia",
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
            "dbo.HomeCategorySections",
            "dbo.ConstitutionTypes",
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

    private static List<string> SplitDelimitedValues(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value
                .Split(['、', '，', ',', '|', '/', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();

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
        string productNumber;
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
                SELECT Id, Sku, ProductNumber, Name, [Line], Price, BaseSalesCount, SortOrder, PrimaryCategoryId, SecondaryCategoryId, SuitableFor, Contraindications,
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
            productNumber = reader.GetString(2);
            name = reader.GetString(3);
            line = reader.GetString(4);
            price = reader.GetDecimal(5);
            baseSalesCount = reader.GetInt32(6);
            sortOrder = reader.GetInt32(7);
            primaryCategoryId = reader.GetString(8);
            secondaryCategoryId = reader.GetString(9);
            suitableFor = reader.GetString(10);
            contraindications = reader.GetString(11);
            homeRecommended = reader.GetBoolean(12);
            homeRecommendSortOrder = reader.GetInt32(13);
            homeRecommendBadge = reader.GetString(14);
            homeRecommendText = reader.GetString(15);
            active = reader.GetBoolean(16);
            createdAt = reader.GetDateTime(17);
        }

        return new Product
        {
            Id = id,
            Sku = sku,
            ProductNumber = productNumber,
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


