using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class WellnessClassroomService(IConfiguration configuration)
{
    private const string DefaultTenantId = "default";
    private readonly string _connectionString =
        configuration["Database:SqlServer:ConnectionString"]
        ?? configuration.GetConnectionString("TeaHealth")
        ?? throw new InvalidOperationException("Database:SqlServer:ConnectionString 未配置。");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record ClassroomPriceQuote(
        decimal OriginalAmount,
        decimal PayAmount,
        decimal DiscountAmount,
        bool LimitedFree,
        string ActivityId,
        string ActivityName,
        string ActivityType);

    public async Task<object> GetHomeAsync(string? memberId)
    {
        var categories = await GetCategoriesAsync();
        return new
        {
            Banner = (await QueryContentsAsync(new ContentQuery { Page = 1, PageSize = 1, Recommended = true, PublishedOnly = true }, memberId)).Items.FirstOrDefault(),
            Categories = categories,
            FeaturedVideos = (await QueryContentsAsync(new ContentQuery { Page = 1, PageSize = 6, Type = "video", Recommended = true, PublishedOnly = true }, memberId)).Items,
            RecommendedTopics = (await QueryTopicsAsync(new TopicQuery { Page = 1, PageSize = 5, Recommended = true, PublishedOnly = true }, memberId)).Items,
            LatestContents = (await QueryContentsAsync(new ContentQuery { Page = 1, PageSize = 8, Sort = "latest", PublishedOnly = true }, memberId)).Items
        };
    }

    public async Task<List<object>> GetCategoriesAsync()
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.Id, c.Name, c.Description, c.LogoImageUrl, c.Active,
                   COALESCE(s.SortOrder, c.SortOrder) AS ClassroomSortOrder
            FROM dbo.SyndromeCategories c
            LEFT JOIN dbo.WellnessClassroomCategorySettings s
                ON s.CategoryId = c.Id AND s.TenantId = @TenantId
            WHERE c.Active = 1
            ORDER BY COALESCE(s.SortOrder, c.SortOrder), c.SortOrder, c.Id
            """;
        command.Parameters.Add(Parameter("@TenantId", DefaultTenantId));

        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Description = ReadString(reader, "Description"),
                LogoImageUrl = ReadString(reader, "LogoImageUrl"),
                SortOrder = ReadInt(reader, "ClassroomSortOrder")
            });
        }

        return items;
    }

    public async Task<object> GetContentsAsync(string? categoryId, string? type, bool? isFree, string? keyword, string? sort, int page, int pageSize, string? memberId)
    {
        var result = await QueryContentsAsync(new ContentQuery
        {
            CategoryId = categoryId,
            Type = type,
            IsFree = isFree,
            Keyword = keyword,
            Sort = sort,
            Page = page,
            PageSize = pageSize,
            PublishedOnly = true
        }, memberId);
        return new { result.Items, result.Pagination };
    }

    public async Task<object> GetAdminContentsAsync(string? query, string? categoryId, string? type, bool? isFree, string? status, int page, int pageSize)
    {
        var result = await QueryContentsAsync(new ContentQuery
        {
            CategoryId = categoryId,
            Type = type,
            IsFree = isFree,
            Keyword = query,
            Status = status,
            Page = page,
            PageSize = pageSize,
            IncludeDeleted = false
        }, null, includeDetail: true);
        return new { result.Items, result.Pagination };
    }

    public async Task<object> GetContentDetailAsync(string contentId, string? memberId)
    {
        await using var connection = await OpenConnectionAsync();
        var item = await LoadContentAsync(connection, contentId, memberId, includeDetail: true, publishedOnly: true)
            ?? throw new KeyNotFoundException("课堂内容不存在或已下架。");
        return new
        {
            Content = item,
            Offers = await GetAvailableOffersAsync(connection, "content", contentId, memberId),
            PopupPromotion = await LoadPopupPromotionAsync(connection, "content", contentId, 0),
            Comments = await LoadCommentsAsync(connection, contentId, visibleOnly: true, page: 1, pageSize: 20)
        };
    }

    public async Task<object> CreateContentAsync(ClassroomContentUpsertRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var id = NewId("class-content");
            var normalized = await NormalizeContentRequestAsync(connection, transaction, request, existingStatus: null);
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomContents
                    (Id, TenantId, Title, Subtitle, ContentType, CoverUrl, VideoUrl, VideoDurationSeconds, RichContent, PreviewContent, RecommendationCopy, TagsJson,
                     IsFree, Price, MemberFree, IsRecommended, IsHot, IsTop, SortOrder, Status, PublishedAt, CreatedAt, UpdatedAt, IsDeleted)
                VALUES
                    (@Id, @TenantId, @Title, @Subtitle, @ContentType, @CoverUrl, @VideoUrl, @VideoDurationSeconds, @RichContent, @PreviewContent, @RecommendationCopy, @TagsJson,
                     @IsFree, @Price, @MemberFree, @IsRecommended, @IsHot, @IsTop, @SortOrder, @Status, @PublishedAt, SYSUTCDATETIME(), SYSUTCDATETIME(), 0)
                """, [
                Parameter("@Id", id),
                Parameter("@TenantId", DefaultTenantId),
                Parameter("@Title", normalized.Title),
                Parameter("@Subtitle", normalized.Subtitle),
                Parameter("@ContentType", normalized.ContentType),
                Parameter("@CoverUrl", normalized.CoverUrl),
                Parameter("@VideoUrl", normalized.VideoUrl),
                Parameter("@VideoDurationSeconds", normalized.VideoDurationSeconds),
                Parameter("@RichContent", normalized.RichContent),
                Parameter("@PreviewContent", normalized.PreviewContent),
                Parameter("@RecommendationCopy", normalized.RecommendationCopy),
                Parameter("@TagsJson", JsonSerializer.Serialize(normalized.Tags, JsonOptions)),
                Parameter("@IsFree", normalized.IsFree),
                Parameter("@Price", normalized.Price),
                Parameter("@MemberFree", normalized.MemberFree),
                Parameter("@IsRecommended", normalized.IsRecommended),
                Parameter("@IsHot", normalized.IsHot),
                Parameter("@IsTop", normalized.IsTop),
                Parameter("@SortOrder", normalized.SortOrder),
                Parameter("@Status", normalized.Status),
                Parameter("@PublishedAt", normalized.PublishedAt)
            ]);
            await ReplaceContentCategoriesAsync(connection, transaction, id, normalized.CategoryIds);
            await ReplaceContentRelationsAsync(connection, transaction, id, normalized.RelatedProductIds, normalized.RelatedSolutionIds);
            await transaction.CommitAsync();
            return (await LoadContentAsync(connection, id, null, includeDetail: true, publishedOnly: false))!;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> UpdateContentAsync(string contentId, ClassroomContentUpsertRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var currentStatus = await GetScalarStringAsync(connection, transaction, "SELECT Status FROM dbo.WellnessClassroomContents WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", contentId)])
                ?? throw new KeyNotFoundException("课堂内容不存在。");
            var normalized = await NormalizeContentRequestAsync(connection, transaction, request, currentStatus);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WellnessClassroomContents
                SET Title = @Title, Subtitle = @Subtitle, ContentType = @ContentType, CoverUrl = @CoverUrl, VideoUrl = @VideoUrl,
                    VideoDurationSeconds = @VideoDurationSeconds, RichContent = @RichContent, PreviewContent = @PreviewContent,
                    RecommendationCopy = @RecommendationCopy, TagsJson = @TagsJson, IsFree = @IsFree, Price = @Price, MemberFree = @MemberFree, IsRecommended = @IsRecommended,
                    IsHot = @IsHot, IsTop = @IsTop, SortOrder = @SortOrder, Status = @Status, PublishedAt = @PublishedAt,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND IsDeleted = 0
                """, [
                Parameter("@Id", contentId),
                Parameter("@Title", normalized.Title),
                Parameter("@Subtitle", normalized.Subtitle),
                Parameter("@ContentType", normalized.ContentType),
                Parameter("@CoverUrl", normalized.CoverUrl),
                Parameter("@VideoUrl", normalized.VideoUrl),
                Parameter("@VideoDurationSeconds", normalized.VideoDurationSeconds),
                Parameter("@RichContent", normalized.RichContent),
                Parameter("@PreviewContent", normalized.PreviewContent),
                Parameter("@RecommendationCopy", normalized.RecommendationCopy),
                Parameter("@TagsJson", JsonSerializer.Serialize(normalized.Tags, JsonOptions)),
                Parameter("@IsFree", normalized.IsFree),
                Parameter("@Price", normalized.Price),
                Parameter("@MemberFree", normalized.MemberFree),
                Parameter("@IsRecommended", normalized.IsRecommended),
                Parameter("@IsHot", normalized.IsHot),
                Parameter("@IsTop", normalized.IsTop),
                Parameter("@SortOrder", normalized.SortOrder),
                Parameter("@Status", normalized.Status),
                Parameter("@PublishedAt", normalized.PublishedAt)
            ]);
            await ReplaceContentCategoriesAsync(connection, transaction, contentId, normalized.CategoryIds);
            await ReplaceContentRelationsAsync(connection, transaction, contentId, normalized.RelatedProductIds, normalized.RelatedSolutionIds);
            await transaction.CommitAsync();
            return (await LoadContentAsync(connection, contentId, null, includeDetail: true, publishedOnly: false))!;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteContentAsync(string contentId)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomContents SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", contentId)]);
        if (rows == 0) throw new KeyNotFoundException("课堂内容不存在。");
    }

    public async Task<object> SetContentStatusAsync(string contentId, ClassroomToggleStatusRequest request)
    {
        var status = NormalizeStatus(request.Status);
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomContents SET Status = @Status, PublishedAt = CASE WHEN @Status = N'published' AND PublishedAt IS NULL THEN SYSUTCDATETIME() ELSE PublishedAt END, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", contentId), Parameter("@Status", status)]);
        if (rows == 0) throw new KeyNotFoundException("课堂内容不存在。");
        return (await LoadContentAsync(connection, contentId, null, includeDetail: true, publishedOnly: false))!;
    }

    public async Task<object> SetContentFlagAsync(string contentId, string flag, ClassroomFlagRequest request)
    {
        var column = flag switch
        {
            "recommended" => "IsRecommended",
            "hot" => "IsHot",
            "top" => "IsTop",
            "free" => "IsFree",
            _ => throw new InvalidOperationException("不支持的课堂内容标记。")
        };
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, $"UPDATE dbo.WellnessClassroomContents SET {column} = @Value, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", contentId), Parameter("@Value", request.Value)]);
        if (rows == 0) throw new KeyNotFoundException("课堂内容不存在。");
        return (await LoadContentAsync(connection, contentId, null, includeDetail: true, publishedOnly: false))!;
    }

    public async Task<object> PlayAsync(string contentId, string memberId, ClassroomPlayRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var exists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomContents WHERE Id = @Id AND Status = N'published' AND IsDeleted = 0", [Parameter("@Id", contentId)]);
            if (exists is null) throw new KeyNotFoundException("课堂内容不存在或已下架。");
            if (request.VideoPositionSeconds.GetValueOrDefault(0) <= 3)
            {
                await ExecuteAsync(connection, transaction, "UPDATE dbo.WellnessClassroomContents SET PlayCount = PlayCount + 1 WHERE Id = @Id", [Parameter("@Id", contentId)]);
            }
            await UpsertLearningRecordAsync(connection, transaction, memberId, contentId, request.TopicId, request.ProgressPercent, request.VideoPositionSeconds, request.IsFinished);
            await transaction.CommitAsync();
            return new { Message = "学习进度已记录。" };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> ToggleFavoriteAsync(string contentId, string memberId)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var favoriteId = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomFavorites WHERE MemberId = @MemberId AND ContentId = @ContentId", [Parameter("@MemberId", memberId), Parameter("@ContentId", contentId)]);
            var favorited = favoriteId is null;
            if (favorited)
            {
                await ExecuteAsync(connection, transaction, "INSERT INTO dbo.WellnessClassroomFavorites (Id, TenantId, MemberId, ContentId, CreatedAt) VALUES (@Id, @TenantId, @MemberId, @ContentId, SYSUTCDATETIME())", [Parameter("@Id", NewId("class-fav")), Parameter("@TenantId", DefaultTenantId), Parameter("@MemberId", memberId), Parameter("@ContentId", contentId)]);
                await ExecuteAsync(connection, transaction, "UPDATE dbo.WellnessClassroomContents SET FavoriteCount = FavoriteCount + 1 WHERE Id = @ContentId", [Parameter("@ContentId", contentId)]);
            }
            else
            {
                await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomFavorites WHERE Id = @Id", [Parameter("@Id", favoriteId)]);
                await ExecuteAsync(connection, transaction, "UPDATE dbo.WellnessClassroomContents SET FavoriteCount = CASE WHEN FavoriteCount > 0 THEN FavoriteCount - 1 ELSE 0 END WHERE Id = @ContentId", [Parameter("@ContentId", contentId)]);
            }
            await transaction.CommitAsync();
            return new { Favorited = favorited };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> GetTopicsAsync(string? categoryId, bool? isFree, string? keyword, string? sort, int page, int pageSize, string? memberId)
    {
        var result = await QueryTopicsAsync(new TopicQuery { CategoryId = categoryId, IsFree = isFree, Keyword = keyword, Sort = sort, Page = page, PageSize = pageSize, PublishedOnly = true }, memberId);
        return new { result.Items, result.Pagination };
    }

    public async Task<object> GetAdminTopicsAsync(string? query, string? categoryId, bool? isFree, string? status, int page, int pageSize)
    {
        var result = await QueryTopicsAsync(new TopicQuery { CategoryId = categoryId, IsFree = isFree, Keyword = query, Status = status, Page = page, PageSize = pageSize }, null, includeDetail: true);
        return new { result.Items, result.Pagination };
    }

    public async Task<object> GetTopicDetailAsync(string topicId, string? memberId)
    {
        await using var connection = await OpenConnectionAsync();
        var topic = await LoadTopicAsync(connection, topicId, memberId, includeDetail: true, publishedOnly: true)
            ?? throw new KeyNotFoundException("专题不存在或已下架。");
        var canAccess = (bool)topic.GetType().GetProperty("CanAccess")!.GetValue(topic)!;
        return new
        {
            Topic = topic,
            Offers = await GetAvailableOffersAsync(connection, "topic", topicId, memberId),
            PopupPromotion = await LoadPopupPromotionAsync(connection, "topic", topicId, 0),
            Catalog = await LoadTopicCatalogAsync(connection, topicId, memberId, canAccess),
            Progress = await LoadTopicLearningProgressAsync(connection, topicId, memberId)
        };
    }

    public async Task<object> CreateTopicAsync(ClassroomTopicUpsertRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var id = NewId("class-topic");
            var normalized = await NormalizeTopicRequestAsync(connection, transaction, request);
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomTopics
                    (Id, TenantId, Title, Subtitle, CoverUrl, Description, TagsJson, IsFree, Price, MemberFree, IsRecommended, IsHot, SortOrder, Status, CreatedAt, UpdatedAt, IsDeleted)
                VALUES
                    (@Id, @TenantId, @Title, @Subtitle, @CoverUrl, @Description, @TagsJson, @IsFree, @Price, @MemberFree, @IsRecommended, @IsHot, @SortOrder, @Status, SYSUTCDATETIME(), SYSUTCDATETIME(), 0)
                """, [
                Parameter("@Id", id),
                Parameter("@TenantId", DefaultTenantId),
                Parameter("@Title", normalized.Title),
                Parameter("@Subtitle", normalized.Subtitle),
                Parameter("@CoverUrl", normalized.CoverUrl),
                Parameter("@Description", normalized.Description),
                Parameter("@TagsJson", JsonSerializer.Serialize(normalized.Tags, JsonOptions)),
                Parameter("@IsFree", normalized.IsFree),
                Parameter("@Price", normalized.Price),
                Parameter("@MemberFree", normalized.MemberFree),
                Parameter("@IsRecommended", normalized.IsRecommended),
                Parameter("@IsHot", normalized.IsHot),
                Parameter("@SortOrder", normalized.SortOrder),
                Parameter("@Status", normalized.Status)
            ]);
            await ReplaceTopicCategoriesAsync(connection, transaction, id, normalized.CategoryIds);
            await transaction.CommitAsync();
            return (await LoadTopicAsync(connection, id, null, includeDetail: true, publishedOnly: false))!;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> UpdateTopicAsync(string topicId, ClassroomTopicUpsertRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var exists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomTopics WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId)])
                ?? throw new KeyNotFoundException("专题不存在。");
            _ = exists;
            var normalized = await NormalizeTopicRequestAsync(connection, transaction, request);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WellnessClassroomTopics
                SET Title = @Title, Subtitle = @Subtitle, CoverUrl = @CoverUrl, Description = @Description, TagsJson = @TagsJson,
                    IsFree = @IsFree, Price = @Price, MemberFree = @MemberFree, IsRecommended = @IsRecommended, IsHot = @IsHot,
                    SortOrder = @SortOrder, Status = @Status, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND IsDeleted = 0
                """, [
                Parameter("@Id", topicId),
                Parameter("@Title", normalized.Title),
                Parameter("@Subtitle", normalized.Subtitle),
                Parameter("@CoverUrl", normalized.CoverUrl),
                Parameter("@Description", normalized.Description),
                Parameter("@TagsJson", JsonSerializer.Serialize(normalized.Tags, JsonOptions)),
                Parameter("@IsFree", normalized.IsFree),
                Parameter("@Price", normalized.Price),
                Parameter("@MemberFree", normalized.MemberFree),
                Parameter("@IsRecommended", normalized.IsRecommended),
                Parameter("@IsHot", normalized.IsHot),
                Parameter("@SortOrder", normalized.SortOrder),
                Parameter("@Status", normalized.Status)
            ]);
            await ReplaceTopicCategoriesAsync(connection, transaction, topicId, normalized.CategoryIds);
            await transaction.CommitAsync();
            return (await LoadTopicAsync(connection, topicId, null, includeDetail: true, publishedOnly: false))!;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteTopicAsync(string topicId)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomTopics SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId)]);
        if (rows == 0) throw new KeyNotFoundException("专题不存在。");
    }

    public async Task<object> SetTopicStatusAsync(string topicId, ClassroomToggleStatusRequest request)
    {
        var status = NormalizeStatus(request.Status);
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomTopics SET Status = @Status, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId), Parameter("@Status", status)]);
        if (rows == 0) throw new KeyNotFoundException("专题不存在。");
        return (await LoadTopicAsync(connection, topicId, null, includeDetail: true, publishedOnly: false))!;
    }

    public async Task<object> SetTopicFlagAsync(string topicId, string flag, ClassroomFlagRequest request)
    {
        var column = flag switch
        {
            "recommended" => "IsRecommended",
            "hot" => "IsHot",
            "free" => "IsFree",
            _ => throw new InvalidOperationException("不支持的专题标记。")
        };
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, $"UPDATE dbo.WellnessClassroomTopics SET {column} = @Value, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId), Parameter("@Value", request.Value)]);
        if (rows == 0) throw new KeyNotFoundException("专题不存在。");
        return (await LoadTopicAsync(connection, topicId, null, includeDetail: true, publishedOnly: false))!;
    }

    public async Task<object> SaveTopicCatalogAsync(string topicId, ClassroomTopicCatalogRequest request)
    {
        var items = (request.Items ?? []).Where(item => !string.IsNullOrWhiteSpace(item.ContentId)).ToList();
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var exists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomTopics WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId)]);
            if (exists is null) throw new KeyNotFoundException("专题不存在。");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomTopicContents WHERE TopicId = @TopicId", [Parameter("@TopicId", topicId)]);
            var index = 1;
            foreach (var item in items)
            {
                var contentExists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomContents WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", item.ContentId.Trim())]);
                if (contentExists is null) throw new InvalidOperationException("专题目录中包含不存在的课堂内容。");
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
                    VALUES (@Id, @TenantId, @TopicId, @ContentId, @SortOrder, @IsTrial, SYSUTCDATETIME())
                    """, [
                    Parameter("@Id", NewId("class-catalog")),
                    Parameter("@TenantId", DefaultTenantId),
                    Parameter("@TopicId", topicId),
                    Parameter("@ContentId", item.ContentId.Trim()),
                    Parameter("@SortOrder", item.SortOrder.GetValueOrDefault(index)),
                    Parameter("@IsTrial", item.IsTrial.GetValueOrDefault(false))
                ]);
                index++;
            }
            await transaction.CommitAsync();
            return new { Catalog = await LoadTopicCatalogAsync(connection, topicId, null, canAccessAll: true) };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> CreatePurchaseOrderAsync(ClassroomPurchaseRequest request, string memberId)
    {
        var type = NormalizePurchaseType(request.PurchaseType);
        memberId = NormalizeOptionalText(memberId, 50);
        if (string.IsNullOrWhiteSpace(memberId)) throw new InvalidOperationException("请先登录后再购买课堂内容。");
        await using var connection = await OpenConnectionAsync();
        var targetId = type == "content" ? request.ContentId : request.TopicId;
        if (string.IsNullOrWhiteSpace(targetId)) throw new InvalidOperationException("请选择购买目标。");
        var quote = await QuotePurchaseAsync(connection, type, targetId, memberId);
        var price = quote.PayAmount;

        var existingPaidId = await GetScalarStringAsync(connection, null, $"""
            SELECT TOP 1 Id
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE MemberId = @MemberId
              AND PurchaseType = @PurchaseType
              AND {(type == "content" ? "ContentId" : "TopicId")} = @TargetId
              AND PaymentStatus = N'Paid'
            ORDER BY PaidAt DESC, CreatedAt DESC
            """, [
            Parameter("@MemberId", memberId),
            Parameter("@PurchaseType", type),
            Parameter("@TargetId", targetId.Trim())
        ]);
        if (!string.IsNullOrWhiteSpace(existingPaidId))
        {
            return await LoadPurchaseOrderSnapshotAsync(connection, existingPaidId) ?? throw new KeyNotFoundException("购买记录不存在。");
        }

        var existingPendingId = await GetScalarStringAsync(connection, null, $"""
            SELECT TOP 1 Id
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE MemberId = @MemberId
              AND PurchaseType = @PurchaseType
              AND {(type == "content" ? "ContentId" : "TopicId")} = @TargetId
              AND PaymentStatus = N'Pending'
              AND PayAmount = @PayAmount
            ORDER BY CreatedAt DESC
            """, [
            Parameter("@MemberId", memberId),
            Parameter("@PurchaseType", type),
            Parameter("@TargetId", targetId.Trim()),
            Parameter("@PayAmount", price)
        ]);
        if (!string.IsNullOrWhiteSpace(existingPendingId))
        {
            return await LoadPurchaseOrderSnapshotAsync(connection, existingPendingId) ?? throw new KeyNotFoundException("购买记录不存在。");
        }

        var id = NewId("class-order");
        var status = price <= 0 ? "Paid" : "Pending";
        await ExecuteAsync(connection, null, """
            INSERT INTO dbo.WellnessClassroomPurchaseOrders
                (Id, TenantId, MemberId, PurchaseType, OrderType, ContentId, TopicId, OriginalAmount, PayAmount, PaymentStatus, PaymentChannel, PaidAt, CreatedAt, UpdatedAt)
            VALUES
                (@Id, @TenantId, @MemberId, @PurchaseType, @OrderType, @ContentId, @TopicId, @OriginalAmount, @PayAmount, @PaymentStatus, @PaymentChannel, CASE WHEN @PaymentStatus = N'Paid' THEN SYSUTCDATETIME() ELSE NULL END, SYSUTCDATETIME(), SYSUTCDATETIME())
            """, [
            Parameter("@Id", id),
            Parameter("@TenantId", DefaultTenantId),
            Parameter("@MemberId", memberId),
            Parameter("@PurchaseType", type),
            Parameter("@OrderType", ToOrderType(type)),
            Parameter("@ContentId", type == "content" ? targetId : null),
            Parameter("@TopicId", type == "topic" ? targetId : null),
            Parameter("@OriginalAmount", quote.OriginalAmount),
            Parameter("@PayAmount", quote.PayAmount),
            Parameter("@PaymentStatus", status),
            Parameter("@PaymentChannel", price <= 0 ? "free" : "")
        ]);
        return await LoadPurchaseOrderSnapshotAsync(connection, id) ?? throw new KeyNotFoundException("购买记录不存在。");
    }

    public async Task<object> GetCommentsAsync(string? contentId, string? memberId, bool? visible, int page, int pageSize)
    {
        await using var connection = await OpenConnectionAsync();
        return new { Items = await LoadCommentsAsync(connection, contentId, visible.GetValueOrDefault(false), page, pageSize, memberId, visible) };
    }

    public async Task<object> AddCommentAsync(ClassroomCommentCreateRequest request, string memberId, string memberName)
    {
        if (string.IsNullOrWhiteSpace(request.ContentId)) throw new InvalidOperationException("请选择评论内容。");
        var content = NormalizeText(request.Content, 1000, "评论内容");
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var contentExists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomContents WHERE Id = @Id AND Status = N'published' AND IsDeleted = 0", [Parameter("@Id", request.ContentId)]);
            if (contentExists is null) throw new KeyNotFoundException("课堂内容不存在或已下架。");
            var id = NewId("class-comment");
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomComments
                    (Id, TenantId, ContentId, MemberId, MemberNickname, Content, CreatedAt, UpdatedAt, IsDeleted)
                VALUES
                    (@Id, @TenantId, @ContentId, @MemberId, @MemberNickname, @Content, SYSUTCDATETIME(), SYSUTCDATETIME(), 0)
                """, [Parameter("@Id", id), Parameter("@TenantId", DefaultTenantId), Parameter("@ContentId", request.ContentId), Parameter("@MemberId", memberId), Parameter("@MemberNickname", memberName), Parameter("@Content", content)]);
            await ExecuteAsync(connection, transaction, "UPDATE dbo.WellnessClassroomContents SET CommentCount = CommentCount + 1 WHERE Id = @ContentId", [Parameter("@ContentId", request.ContentId)]);
            await transaction.CommitAsync();
            return new { Id = id, request.ContentId, MemberId = memberId, MemberNickname = memberName, Content = content, LikeCount = 0, IsVisible = true, CreatedAt = DateTime.UtcNow };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> SetCommentVisibleAsync(string commentId, ClassroomCommentVisibilityRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomComments SET IsVisible = @IsVisible, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", commentId), Parameter("@IsVisible", request.IsVisible)]);
        if (rows == 0) throw new KeyNotFoundException("评论不存在。");
        return new { Id = commentId, request.IsVisible };
    }

    public async Task DeleteCommentAsync(string commentId)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomComments SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", commentId)]);
        if (rows == 0) throw new KeyNotFoundException("评论不存在。");
    }

    public async Task<object> GetLearningRecordsAsync(string? memberId, string? contentId, int page, int pageSize)
    {
        await using var connection = await OpenConnectionAsync();
        var where = "WHERE 1 = 1";
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(memberId)) { where += " AND r.MemberId = @MemberId"; parameters.Add(Parameter("@MemberId", memberId)); }
        if (!string.IsNullOrWhiteSpace(contentId)) { where += " AND r.ContentId = @ContentId"; parameters.Add(Parameter("@ContentId", contentId)); }
        return await QuerySimplePagedAsync(connection, $"""
            SELECT r.*, c.Title AS ContentTitle, t.Title AS TopicTitle
            FROM dbo.WellnessClassroomLearningRecords r
            INNER JOIN dbo.WellnessClassroomContents c ON c.Id = r.ContentId
            LEFT JOIN dbo.WellnessClassroomTopics t ON t.Id = r.TopicId
            {where}
            ORDER BY r.LastLearnedAt DESC
            """, parameters, page, pageSize, MapLearningRecord);
    }

    public async Task<object> GetPurchaseOrdersAsync(string? memberId, string? purchaseType, string? status, int page, int pageSize)
    {
        await using var connection = await OpenConnectionAsync();
        var where = "WHERE 1 = 1";
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(memberId)) { where += " AND o.MemberId = @MemberId"; parameters.Add(Parameter("@MemberId", memberId)); }
        if (!string.IsNullOrWhiteSpace(purchaseType)) { where += " AND o.PurchaseType = @PurchaseType"; parameters.Add(Parameter("@PurchaseType", NormalizePurchaseType(purchaseType))); }
        if (!string.IsNullOrWhiteSpace(status)) { where += " AND o.PaymentStatus = @Status"; parameters.Add(Parameter("@Status", NormalizePaymentStatus(status))); }
        return await QuerySimplePagedAsync(connection, $"""
            SELECT o.*, c.Title AS ContentTitle, t.Title AS TopicTitle
            FROM dbo.WellnessClassroomPurchaseOrders o
            LEFT JOIN dbo.WellnessClassroomContents c ON c.Id = o.ContentId
            LEFT JOIN dbo.WellnessClassroomTopics t ON t.Id = o.TopicId
            {where}
            ORDER BY o.CreatedAt DESC
            """, parameters, page, pageSize, MapPurchaseOrder);
    }

    public async Task<ClassroomPurchaseOrderSnapshot> PrepareWechatPurchaseAsync(string orderId, string memberId)
    {
        memberId = NormalizeOptionalText(memberId, 50);
        if (string.IsNullOrWhiteSpace(memberId)) throw new InvalidOperationException("请先登录后再支付课堂订单。");

        await using var connection = await OpenConnectionAsync();
        var order = await LoadPurchaseOrderSnapshotAsync(connection, orderId)
            ?? throw new KeyNotFoundException("课堂购买订单不存在。");
        if (!string.Equals(order.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("只能支付自己的课堂订单。");
        }

        if (string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
        {
            return order;
        }

        if (order.PayAmount <= 0)
        {
            return await MarkWechatPurchaseSucceededAsync(order.Id, "");
        }

        var outTradeNo = string.IsNullOrWhiteSpace(order.WechatOutTradeNo)
            ? CreateClassroomWechatOutTradeNo()
            : order.WechatOutTradeNo;
        await ExecuteAsync(connection, null, """
            UPDATE dbo.WellnessClassroomPurchaseOrders
            SET PaymentChannel = N'wechat',
                WechatOutTradeNo = @WechatOutTradeNo,
                WechatPayStatus = N'Prepaying',
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND PaymentStatus = N'Pending'
            """, [
            Parameter("@Id", order.Id),
            Parameter("@WechatOutTradeNo", outTradeNo)
        ]);

        return await LoadPurchaseOrderSnapshotAsync(connection, order.Id)
            ?? throw new KeyNotFoundException("课堂购买订单不存在。");
    }

    public async Task<ClassroomPurchaseOrderSnapshot> AttachWechatPrepayAsync(string orderId, string prepayId)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, """
            UPDATE dbo.WellnessClassroomPurchaseOrders
            SET WechatPrepayId = @WechatPrepayId,
                WechatPayStatus = N'PrepayCreated',
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id
            """, [
            Parameter("@Id", orderId),
            Parameter("@WechatPrepayId", NormalizeOptionalText(prepayId, 128))
        ]);
        if (rows == 0) throw new KeyNotFoundException("课堂购买订单不存在。");
        return await LoadPurchaseOrderSnapshotAsync(connection, orderId)
            ?? throw new KeyNotFoundException("课堂购买订单不存在。");
    }

    public async Task<ClassroomPurchaseOrderSnapshot?> FindPurchaseByWechatOutTradeNoAsync(string outTradeNo)
    {
        if (string.IsNullOrWhiteSpace(outTradeNo)) return null;
        await using var connection = await OpenConnectionAsync();
        var orderId = await GetScalarStringAsync(connection, null, """
            SELECT TOP 1 Id
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE WechatOutTradeNo = @WechatOutTradeNo
            """, [Parameter("@WechatOutTradeNo", outTradeNo.Trim())]);
        return string.IsNullOrWhiteSpace(orderId)
            ? null
            : await LoadPurchaseOrderSnapshotAsync(connection, orderId);
    }

    public async Task<ClassroomPurchaseOrderSnapshot> MarkWechatPurchaseSucceededAsync(string orderId, string transactionId)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var before = await LoadPurchaseOrderSnapshotAsync(connection, orderId, transaction)
                ?? throw new KeyNotFoundException("课堂购买订单不存在。");
            var normalizedTransactionId = NormalizeOptionalText(transactionId, 128);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WellnessClassroomPurchaseOrders
                SET PaymentStatus = N'Paid',
                    PaymentNo = CASE WHEN @TransactionId = N'' THEN PaymentNo ELSE @TransactionId END,
                    PaymentChannel = CASE WHEN PaymentChannel = N'' THEN N'wechat' ELSE PaymentChannel END,
                    WechatTransactionId = CASE WHEN @TransactionId = N'' THEN WechatTransactionId ELSE @TransactionId END,
                    WechatPayStatus = CASE WHEN @TransactionId = N'' THEN WechatPayStatus ELSE N'Success' END,
                    PaidAt = CASE WHEN PaidAt IS NULL THEN SYSUTCDATETIME() ELSE PaidAt END,
                    WechatPaidAt = CASE WHEN @TransactionId = N'' THEN WechatPaidAt WHEN WechatPaidAt IS NULL THEN SYSUTCDATETIME() ELSE WechatPaidAt END,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id
                """, [
                Parameter("@Id", orderId),
                Parameter("@TransactionId", normalizedTransactionId)
            ]);

            if (!string.Equals(before.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) && before.PurchaseType == "topic")
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE dbo.WellnessClassroomTopics
                    SET PurchaseCount = PurchaseCount + 1,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @TopicId
                    """, [Parameter("@TopicId", before.TopicId)]);
            }

            await transaction.CommitAsync();
            return await LoadPurchaseOrderSnapshotAsync(connection, orderId)
                ?? throw new KeyNotFoundException("课堂购买订单不存在。");
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> SaveCategorySettingsAsync(ClassroomCategorySettingsRequest request)
    {
        var items = request.Items ?? [];
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            foreach (var item in items.Where(item => !string.IsNullOrWhiteSpace(item.CategoryId)))
            {
                var categoryId = item.CategoryId.Trim();
                var existing = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomCategorySettings WHERE TenantId = @TenantId AND CategoryId = @CategoryId", [Parameter("@TenantId", DefaultTenantId), Parameter("@CategoryId", categoryId)]);
                if (existing is null)
                {
                    await ExecuteAsync(connection, transaction, "INSERT INTO dbo.WellnessClassroomCategorySettings (Id, TenantId, CategoryId, SortOrder, CreatedAt, UpdatedAt) VALUES (@Id, @TenantId, @CategoryId, @SortOrder, SYSUTCDATETIME(), SYSUTCDATETIME())", [Parameter("@Id", NewId("class-cat")), Parameter("@TenantId", DefaultTenantId), Parameter("@CategoryId", categoryId), Parameter("@SortOrder", item.SortOrder)]);
                }
                else
                {
                    await ExecuteAsync(connection, transaction, "UPDATE dbo.WellnessClassroomCategorySettings SET SortOrder = @SortOrder, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id", [Parameter("@Id", existing), Parameter("@SortOrder", item.SortOrder)]);
                }
            }
            await transaction.CommitAsync();
            return new { Categories = await GetCategoriesAsync() };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<object> GetAdminDashboardAsync()
    {
        await using var connection = await OpenConnectionAsync();
        var totalContents = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomContents WHERE TenantId = @TenantId AND IsDeleted = 0", [Parameter("@TenantId", DefaultTenantId)]);
        var videoContents = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomContents WHERE TenantId = @TenantId AND IsDeleted = 0 AND ContentType IN (N'video', N'mixed')", [Parameter("@TenantId", DefaultTenantId)]);
        var totalTopics = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomTopics WHERE TenantId = @TenantId AND IsDeleted = 0", [Parameter("@TenantId", DefaultTenantId)]);
        var totalPlays = await CountAsync(connection, null, "SELECT COALESCE(SUM(PlayCount), 0) FROM dbo.WellnessClassroomContents WHERE TenantId = @TenantId AND IsDeleted = 0", [Parameter("@TenantId", DefaultTenantId)]);
        var totalPurchases = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomPurchaseOrders WHERE TenantId = @TenantId AND PaymentStatus = N'Paid'", [Parameter("@TenantId", DefaultTenantId)]);
        var consultClicks = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomConversionEvents WHERE TenantId = @TenantId AND EventType = N'consult'", [Parameter("@TenantId", DefaultTenantId)]);
        var planClicks = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomConversionEvents WHERE TenantId = @TenantId AND EventType = N'plan'", [Parameter("@TenantId", DefaultTenantId)]);
        return new
        {
            Stats = new { TotalContents = totalContents, VideoContents = videoContents, TotalTopics = totalTopics, TotalPlays = totalPlays, TotalPurchases = totalPurchases, ConsultClicks = consultClicks, PlanClicks = planClicks },
            HotContents = await LoadHotContentsAsync(connection)
        };
    }

    public async Task<object> GetAdminOptionsAsync()
    {
        await using var connection = await OpenConnectionAsync();
        return new
        {
            Products = await LoadProductOptionsAsync(connection),
            Solutions = await LoadSolutionOptionsAsync(connection)
        };
    }

    public async Task<object> GetOffersAsync(string? contentId, string? topicId, string? memberId)
    {
        var type = !string.IsNullOrWhiteSpace(contentId) ? "content" : "topic";
        var targetId = type == "content" ? contentId : topicId;
        if (string.IsNullOrWhiteSpace(targetId)) throw new InvalidOperationException("请选择课堂内容或专题。");
        await using var connection = await OpenConnectionAsync();
        return new { Offers = await GetAvailableOffersAsync(connection, type, targetId, memberId) };
    }

    public async Task<object> GetPopupPromotionAsync(string? contentId, string? topicId, int positionSeconds)
    {
        var type = !string.IsNullOrWhiteSpace(contentId) ? "content" : "topic";
        var targetId = type == "content" ? contentId : topicId;
        if (string.IsNullOrWhiteSpace(targetId)) throw new InvalidOperationException("请选择课堂内容或专题。");
        await using var connection = await OpenConnectionAsync();
        return new { Promotion = await LoadPopupPromotionAsync(connection, type, targetId, positionSeconds) };
    }

    public async Task<object> GetMarketingActivitiesAsync(string? targetType, string? activityType, string? status)
    {
        await using var connection = await OpenConnectionAsync();
        var where = "WHERE TenantId = @TenantId AND IsDeleted = 0";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        if (!string.IsNullOrWhiteSpace(targetType)) { where += " AND TargetType = @TargetType"; parameters.Add(Parameter("@TargetType", NormalizeMarketingTargetType(targetType))); }
        if (!string.IsNullOrWhiteSpace(activityType)) { where += " AND ActivityType = @ActivityType"; parameters.Add(Parameter("@ActivityType", NormalizeMarketingActivityType(activityType))); }
        if (!string.IsNullOrWhiteSpace(status)) { where += " AND Status = @Status"; parameters.Add(Parameter("@Status", NormalizeMarketingStatus(status))); }
        return await QuerySimplePagedAsync(connection, $"""
            SELECT *
            FROM dbo.WellnessClassroomMarketingActivities
            {where}
            ORDER BY SortOrder, CreatedAt DESC
            """, parameters, 1, 200, MapMarketingActivity);
    }

    public async Task<object> CreateMarketingActivityAsync(ClassroomMarketingActivityRequest request)
    {
        var id = NewId("class-market");
        await using var connection = await OpenConnectionAsync();
        await SaveMarketingActivityAsync(connection, id, request, isCreate: true);
        return await LoadMarketingActivityAsync(connection, id) ?? throw new KeyNotFoundException("营销活动不存在。");
    }

    public async Task<object> UpdateMarketingActivityAsync(string activityId, ClassroomMarketingActivityRequest request)
    {
        await using var connection = await OpenConnectionAsync();
        var existing = await LoadMarketingActivityAsync(connection, activityId);
        if (existing is null) throw new KeyNotFoundException("营销活动不存在。");
        await SaveMarketingActivityAsync(connection, activityId, request, isCreate: false);
        return await LoadMarketingActivityAsync(connection, activityId) ?? throw new KeyNotFoundException("营销活动不存在。");
    }

    public async Task DeleteMarketingActivityAsync(string activityId)
    {
        await using var connection = await OpenConnectionAsync();
        var rows = await ExecuteAsync(connection, null, "UPDATE dbo.WellnessClassroomMarketingActivities SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id", [Parameter("@Id", activityId)]);
        if (rows == 0) throw new KeyNotFoundException("营销活动不存在。");
    }

    public async Task<object> GetStatisticsAsync(string? categoryId, string? tag, DateTime? from, DateTime? to)
    {
        await using var connection = await OpenConnectionAsync();
        return new
        {
            ContentStats = await LoadContentStatisticsAsync(connection, categoryId, tag, from, to),
            TopicStats = await LoadTopicStatisticsAsync(connection, categoryId, tag, from, to),
            BehaviorStats = await LoadBehaviorStatisticsAsync(connection, from, to)
        };
    }

    public async Task<byte[]> ExportStatisticsCsvAsync(string? categoryId, string? tag, DateTime? from, DateTime? to)
    {
        await using var connection = await OpenConnectionAsync();
        var contentStats = await LoadContentStatisticsAsync(connection, categoryId, tag, from, to);
        var topicStats = await LoadTopicStatisticsAsync(connection, categoryId, tag, from, to);
        var lines = new List<string>
        {
            "Type,Id,Title,Views,Plays,BuyClicks,Favorites,Comments,Purchases,ConversionRate"
        };
        lines.AddRange(contentStats.Select(item => string.Join(",", Csv("content"), Csv(ReadObjectString(item, "Id")), Csv(ReadObjectString(item, "Title")), ReadObjectDecimal(item, "ViewCount"), ReadObjectDecimal(item, "PlayCount"), ReadObjectDecimal(item, "BuyClicks"), ReadObjectDecimal(item, "FavoriteCount"), ReadObjectDecimal(item, "CommentCount"), ReadObjectDecimal(item, "PurchaseCount"), ReadObjectDecimal(item, "ConversionRate"))));
        lines.AddRange(topicStats.Select(item => string.Join(",", Csv("topic"), Csv(ReadObjectString(item, "Id")), Csv(ReadObjectString(item, "Title")), ReadObjectDecimal(item, "LearnCount"), 0, ReadObjectDecimal(item, "BuyClicks"), 0, 0, ReadObjectDecimal(item, "PurchaseCount"), ReadObjectDecimal(item, "ConversionRate"))));
        return System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", lines))).ToArray();
    }

    public async Task<object> TrackConversionEventAsync(ClassroomConversionEventRequest request, string? currentMemberId)
    {
        var eventType = NormalizeConversionEventType(request.EventType);
        await using var connection = await OpenConnectionAsync();
        var contentId = NormalizeOptionalText(request.ContentId, 50);
        var topicId = NormalizeOptionalText(request.TopicId, 50);
        if (string.IsNullOrWhiteSpace(contentId) && string.IsNullOrWhiteSpace(topicId)) throw new InvalidOperationException("请选择课堂内容或专题。");
        if (!string.IsNullOrWhiteSpace(contentId))
        {
            var exists = await GetScalarStringAsync(connection, null, "SELECT Id FROM dbo.WellnessClassroomContents WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", contentId)]);
            if (exists is null) throw new KeyNotFoundException("课堂内容不存在。");
        }
        if (!string.IsNullOrWhiteSpace(topicId))
        {
            var exists = await GetScalarStringAsync(connection, null, "SELECT Id FROM dbo.WellnessClassroomTopics WHERE Id = @Id AND IsDeleted = 0", [Parameter("@Id", topicId)]);
            if (exists is null) throw new KeyNotFoundException("课堂专题不存在。");
        }

        var id = NewId("class-event");
        await ExecuteAsync(connection, null, """
            INSERT INTO dbo.WellnessClassroomConversionEvents
                (Id, TenantId, MemberId, ContentId, TopicId, EventType, TargetId, CreatedAt)
            VALUES
                (@Id, @TenantId, @MemberId, @ContentId, @TopicId, @EventType, @TargetId, SYSUTCDATETIME())
            """, [
            Parameter("@Id", id),
            Parameter("@TenantId", DefaultTenantId),
            Parameter("@MemberId", NormalizeOptionalText(currentMemberId ?? request.MemberId, 50)),
            Parameter("@ContentId", string.IsNullOrWhiteSpace(contentId) ? null : contentId),
            Parameter("@TopicId", string.IsNullOrWhiteSpace(topicId) ? null : topicId),
            Parameter("@EventType", eventType),
            Parameter("@TargetId", NormalizeOptionalText(request.TargetId, 50))
        ]);
        return new { Id = id, EventType = eventType };
    }

    public async Task<object> GetMyClassroomAsync(string memberId)
    {
        if (string.IsNullOrWhiteSpace(memberId)) throw new InvalidOperationException("请先登录。");
        await using var connection = await OpenConnectionAsync();
        return new
        {
            LearningRecords = await LoadMemberLearningRecordsAsync(connection, memberId, 20),
            PurchasedContents = await LoadMemberPurchasedContentsAsync(connection, memberId, 20),
            PurchasedTopics = await LoadMemberPurchasedTopicsAsync(connection, memberId, 20),
            Favorites = await LoadMemberFavoritesAsync(connection, memberId, 20),
            ContinueLearning = (await LoadMemberLearningRecordsAsync(connection, memberId, 1)).FirstOrDefault()
        };
    }

    public async Task<object> SetPurchaseStatusAsync(string orderId, ClassroomPurchaseStatusRequest request)
    {
        var status = NormalizePaymentStatus(request.PaymentStatus);
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            var before = await LoadPurchaseOrderSnapshotAsync(connection, orderId, transaction)
                ?? throw new KeyNotFoundException("购买记录不存在。");
            var rows = await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WellnessClassroomPurchaseOrders
                SET PaymentStatus = @Status,
                    PaymentNo = CASE WHEN @PaymentNo = N'' THEN PaymentNo ELSE @PaymentNo END,
                    PaymentChannel = CASE WHEN @Status = N'Paid' AND PaymentChannel = N'' THEN N'manual' ELSE PaymentChannel END,
                    PaidAt = CASE WHEN @Status = N'Paid' AND PaidAt IS NULL THEN SYSUTCDATETIME() WHEN @Status <> N'Paid' THEN NULL ELSE PaidAt END,
                    WechatPayStatus = CASE WHEN @Status = N'Refunded' THEN N'Refunded' ELSE WechatPayStatus END,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id
                """, [
                Parameter("@Id", orderId),
                Parameter("@Status", status),
                Parameter("@PaymentNo", NormalizeOptionalText(request.PaymentNo, 100))
            ]);
            if (rows == 0) throw new KeyNotFoundException("购买记录不存在。");
            if (status == "Paid" && !string.Equals(before.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE t
                    SET PurchaseCount = PurchaseCount + 1, UpdatedAt = SYSUTCDATETIME()
                    FROM dbo.WellnessClassroomTopics t
                    INNER JOIN dbo.WellnessClassroomPurchaseOrders o ON o.TopicId = t.Id
                    WHERE o.Id = @Id AND o.PurchaseType = N'topic'
                    """, [Parameter("@Id", orderId)]);
            }
            await transaction.CommitAsync();
            return new { Id = orderId, PaymentStatus = status };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task<(List<object> Items, object Pagination)> QueryContentsAsync(ContentQuery query, string? memberId, bool includeDetail = false)
    {
        query.Page = Math.Max(1, query.Page);
        query.PageSize = Math.Clamp(query.PageSize <= 0 ? 20 : query.PageSize, 1, 50);
        await using var connection = await OpenConnectionAsync();
        var where = "WHERE c.TenantId = @TenantId AND c.IsDeleted = 0";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        if (query.PublishedOnly) where += " AND c.Status = N'published'";
        else if (!string.IsNullOrWhiteSpace(query.Status)) { where += " AND c.Status = @Status"; parameters.Add(Parameter("@Status", NormalizeStatus(query.Status))); }
        if (!string.IsNullOrWhiteSpace(query.CategoryId)) { where += " AND EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories cc WHERE cc.ContentId = c.Id AND cc.CategoryId = @CategoryId)"; parameters.Add(Parameter("@CategoryId", query.CategoryId.Trim())); }
        if (!string.IsNullOrWhiteSpace(query.Type))
        {
            var type = NormalizeContentType(query.Type);
            where += type == "video" ? " AND c.ContentType IN (N'video', N'mixed')" : " AND c.ContentType = @Type";
            if (type != "video") parameters.Add(Parameter("@Type", type));
        }
        if (query.IsFree.HasValue) { where += " AND c.IsFree = @IsFree"; parameters.Add(Parameter("@IsFree", query.IsFree.Value)); }
        if (query.Recommended.HasValue) { where += " AND c.IsRecommended = @Recommended"; parameters.Add(Parameter("@Recommended", query.Recommended.Value)); }
        if (!string.IsNullOrWhiteSpace(query.Keyword)) { where += " AND (c.Title LIKE @Keyword OR c.Subtitle LIKE @Keyword)"; parameters.Add(Parameter("@Keyword", $"%{query.Keyword.Trim()}%")); }
        var order = NormalizeContentSort(query.Sort);
        return await QueryContentPagedAsync(connection, where, parameters, order, query.Page, query.PageSize, memberId, includeDetail);
    }

    private async Task<(List<object> Items, object Pagination)> QueryTopicsAsync(TopicQuery query, string? memberId, bool includeDetail = false)
    {
        query.Page = Math.Max(1, query.Page);
        query.PageSize = Math.Clamp(query.PageSize <= 0 ? 20 : query.PageSize, 1, 50);
        await using var connection = await OpenConnectionAsync();
        var where = "WHERE t.TenantId = @TenantId AND t.IsDeleted = 0";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        if (query.PublishedOnly) where += " AND t.Status = N'published'";
        else if (!string.IsNullOrWhiteSpace(query.Status)) { where += " AND t.Status = @Status"; parameters.Add(Parameter("@Status", NormalizeStatus(query.Status))); }
        if (!string.IsNullOrWhiteSpace(query.CategoryId)) { where += " AND EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories tc WHERE tc.TopicId = t.Id AND tc.CategoryId = @CategoryId)"; parameters.Add(Parameter("@CategoryId", query.CategoryId.Trim())); }
        if (query.IsFree.HasValue) { where += " AND t.IsFree = @IsFree"; parameters.Add(Parameter("@IsFree", query.IsFree.Value)); }
        if (query.Recommended.HasValue) { where += " AND t.IsRecommended = @Recommended"; parameters.Add(Parameter("@Recommended", query.Recommended.Value)); }
        if (!string.IsNullOrWhiteSpace(query.Keyword)) { where += " AND (t.Title LIKE @Keyword OR t.Subtitle LIKE @Keyword)"; parameters.Add(Parameter("@Keyword", $"%{query.Keyword.Trim()}%")); }
        var order = query.Sort == "hot" ? "t.LearnCount DESC, t.PurchaseCount DESC, t.SortOrder, t.CreatedAt DESC" : "t.IsRecommended DESC, t.SortOrder, t.CreatedAt DESC";
        return await QueryTopicPagedAsync(connection, where, parameters, order, query.Page, query.PageSize, memberId, includeDetail);
    }

    private async Task<(List<object> Items, object Pagination)> QueryContentPagedAsync(SqlConnection connection, string where, List<SqlParameter> parameters, string order, int page, int pageSize, string? memberId, bool includeDetail)
    {
        var total = await CountAsync(connection, null, $"SELECT COUNT(1) FROM dbo.WellnessClassroomContents c {where}", parameters);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT c.*,
                   STRING_AGG(cat.Id, N',') AS CategoryIds,
                   STRING_AGG(cat.Name, N'、') AS CategoryNames
            FROM dbo.WellnessClassroomContents c
            LEFT JOIN dbo.WellnessClassroomContentCategories cc ON cc.ContentId = c.Id
            LEFT JOIN dbo.SyndromeCategories cat ON cat.Id = cc.CategoryId
            {where}
            GROUP BY c.Id, c.TenantId, c.StoreId, c.Title, c.Subtitle, c.ContentType, c.CoverUrl, c.VideoUrl, c.VideoDurationSeconds,
                     c.RichContent, c.PreviewContent, c.RecommendationCopy, c.TagsJson, c.IsFree, c.Price, c.MemberFree, c.IsRecommended, c.IsHot, c.IsTop,
                     c.SortOrder, c.Status, c.ViewCount, c.PlayCount, c.FavoriteCount, c.CommentCount, c.PublishedAt, c.CreatedAt,
                     c.UpdatedAt, c.IsDeleted
            ORDER BY {order}
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """;
        foreach (var parameter in parameters) command.Parameters.Add(CloneParameter(parameter));
        command.Parameters.Add(Parameter("@Offset", (page - 1) * pageSize));
        command.Parameters.Add(Parameter("@PageSize", pageSize));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(await MapContentAsync(connection, reader, memberId, includeDetail));
        }
        return (items, Pagination(page, pageSize, total));
    }

    private async Task<(List<object> Items, object Pagination)> QueryTopicPagedAsync(SqlConnection connection, string where, List<SqlParameter> parameters, string order, int page, int pageSize, string? memberId, bool includeDetail)
    {
        var total = await CountAsync(connection, null, $"SELECT COUNT(1) FROM dbo.WellnessClassroomTopics t {where}", parameters);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT t.*,
                   STRING_AGG(cat.Id, N',') AS CategoryIds,
                   STRING_AGG(cat.Name, N'、') AS CategoryNames,
                   COUNT(DISTINCT tc.ContentId) AS ContentCount
            FROM dbo.WellnessClassroomTopics t
            LEFT JOIN dbo.WellnessClassroomTopicCategories tcat ON tcat.TopicId = t.Id
            LEFT JOIN dbo.SyndromeCategories cat ON cat.Id = tcat.CategoryId
            LEFT JOIN dbo.WellnessClassroomTopicContents tc ON tc.TopicId = t.Id
            {where}
            GROUP BY t.Id, t.TenantId, t.StoreId, t.Title, t.Subtitle, t.CoverUrl, t.Description, t.TagsJson, t.IsFree, t.Price,
                     t.MemberFree, t.IsRecommended, t.IsHot, t.SortOrder, t.Status, t.LearnCount, t.PurchaseCount, t.CreatedAt,
                     t.UpdatedAt, t.IsDeleted
            ORDER BY {order}
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """;
        foreach (var parameter in parameters) command.Parameters.Add(CloneParameter(parameter));
        command.Parameters.Add(Parameter("@Offset", (page - 1) * pageSize));
        command.Parameters.Add(Parameter("@PageSize", pageSize));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(await MapTopicAsync(connection, reader, memberId, includeDetail));
        }
        return (items, Pagination(page, pageSize, total));
    }

    private async Task<object?> LoadContentAsync(SqlConnection connection, string contentId, string? memberId, bool includeDetail, bool publishedOnly)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT c.*,
                   STRING_AGG(cat.Id, N',') AS CategoryIds,
                   STRING_AGG(cat.Name, N'、') AS CategoryNames
            FROM dbo.WellnessClassroomContents c
            LEFT JOIN dbo.WellnessClassroomContentCategories cc ON cc.ContentId = c.Id
            LEFT JOIN dbo.SyndromeCategories cat ON cat.Id = cc.CategoryId
            WHERE c.Id = @Id AND c.IsDeleted = 0 {(publishedOnly ? "AND c.Status = N'published'" : "")}
            GROUP BY c.Id, c.TenantId, c.StoreId, c.Title, c.Subtitle, c.ContentType, c.CoverUrl, c.VideoUrl, c.VideoDurationSeconds,
                     c.RichContent, c.PreviewContent, c.RecommendationCopy, c.TagsJson, c.IsFree, c.Price, c.MemberFree, c.IsRecommended, c.IsHot, c.IsTop,
                     c.SortOrder, c.Status, c.ViewCount, c.PlayCount, c.FavoriteCount, c.CommentCount, c.PublishedAt, c.CreatedAt,
                     c.UpdatedAt, c.IsDeleted
            """;
        command.Parameters.Add(Parameter("@Id", contentId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? await MapContentAsync(connection, reader, memberId, includeDetail) : null;
    }

    private async Task<object?> LoadTopicAsync(SqlConnection connection, string topicId, string? memberId, bool includeDetail, bool publishedOnly)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT t.*,
                   STRING_AGG(cat.Id, N',') AS CategoryIds,
                   STRING_AGG(cat.Name, N'、') AS CategoryNames,
                   COUNT(DISTINCT tc.ContentId) AS ContentCount
            FROM dbo.WellnessClassroomTopics t
            LEFT JOIN dbo.WellnessClassroomTopicCategories tcat ON tcat.TopicId = t.Id
            LEFT JOIN dbo.SyndromeCategories cat ON cat.Id = tcat.CategoryId
            LEFT JOIN dbo.WellnessClassroomTopicContents tc ON tc.TopicId = t.Id
            WHERE t.Id = @Id AND t.IsDeleted = 0 {(publishedOnly ? "AND t.Status = N'published'" : "")}
            GROUP BY t.Id, t.TenantId, t.StoreId, t.Title, t.Subtitle, t.CoverUrl, t.Description, t.TagsJson, t.IsFree, t.Price,
                     t.MemberFree, t.IsRecommended, t.IsHot, t.SortOrder, t.Status, t.LearnCount, t.PurchaseCount, t.CreatedAt,
                     t.UpdatedAt, t.IsDeleted
            """;
        command.Parameters.Add(Parameter("@Id", topicId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? await MapTopicAsync(connection, reader, memberId, includeDetail) : null;
    }

    private async Task<object> MapContentAsync(SqlConnection connection, SqlDataReader reader, string? memberId, bool includeDetail)
    {
        var id = ReadString(reader, "Id");
        var isFree = ReadBool(reader, "IsFree");
        var memberFree = ReadBool(reader, "MemberFree");
        var hasPaid = !string.IsNullOrWhiteSpace(memberId) && await HasPaidContentAccessAsync(connection, memberId, id);
        var isMember = !string.IsNullOrWhiteSpace(memberId) && await IsEffectiveMemberAsync(connection, memberId);
        var canAccess = isFree || hasPaid || (memberFree && isMember);
        var richContent = includeDetail && canAccess ? ReadString(reader, "RichContent") : "";
        var videoUrl = includeDetail && canAccess ? ReadString(reader, "VideoUrl") : "";
        var relatedProductIds = includeDetail ? await LoadContentRelationIdsAsync(connection, "WellnessClassroomContentProducts", "ProductId", id) : [];
        var relatedSolutionIds = includeDetail ? await LoadContentRelationIdsAsync(connection, "WellnessClassroomContentSolutions", "SolutionId", id) : [];
        return new
        {
            Id = id,
            Title = ReadString(reader, "Title"),
            Subtitle = ReadString(reader, "Subtitle"),
            ContentType = ReadString(reader, "ContentType"),
            CoverUrl = ReadString(reader, "CoverUrl"),
            VideoUrl = videoUrl,
            VideoDurationSeconds = ReadInt(reader, "VideoDurationSeconds"),
            RichContent = richContent,
            PreviewContent = ReadString(reader, "PreviewContent"),
            RecommendationCopy = ReadString(reader, "RecommendationCopy"),
            CategoryIds = SplitCsv(ReadString(reader, "CategoryIds")),
            CategoryNames = SplitText(ReadString(reader, "CategoryNames")),
            CategoryName = SplitText(ReadString(reader, "CategoryNames")).FirstOrDefault() ?? "",
            RelatedProductIds = relatedProductIds,
            RelatedSolutionIds = relatedSolutionIds,
            RelatedProducts = includeDetail ? await LoadRelatedProductsAsync(connection, id) : [],
            RelatedSolutions = includeDetail ? await LoadRelatedSolutionsAsync(connection, id) : [],
            ConversionActions = includeDetail
                ? new[]
                {
                    new { Type = "consult", Label = "咨询食养师" },
                    new { Type = "plan", Label = "获取专属方案" }
                }
                : [],
            Tags = ParseTags(ReadString(reader, "TagsJson")),
            IsFree = isFree,
            Price = ReadDecimal(reader, "Price"),
            MemberFree = memberFree,
            IsRecommended = ReadBool(reader, "IsRecommended"),
            IsHot = ReadBool(reader, "IsHot"),
            IsTop = ReadBool(reader, "IsTop"),
            SortOrder = ReadInt(reader, "SortOrder"),
            Status = ReadString(reader, "Status"),
            ViewCount = ReadInt(reader, "ViewCount"),
            PlayCount = ReadInt(reader, "PlayCount"),
            FavoriteCount = ReadInt(reader, "FavoriteCount"),
            CommentCount = ReadInt(reader, "CommentCount"),
            PublishedAt = ReadDateTime(reader, "PublishedAt"),
            CreatedAt = ReadDateTime(reader, "CreatedAt"),
            UpdatedAt = ReadDateTime(reader, "UpdatedAt"),
            CanAccess = canAccess,
            HasPaid = hasPaid,
            IsPreviewOnly = includeDetail && !canAccess
        };
    }

    private async Task<object> MapTopicAsync(SqlConnection connection, SqlDataReader reader, string? memberId, bool includeDetail)
    {
        var id = ReadString(reader, "Id");
        var isFree = ReadBool(reader, "IsFree");
        var memberFree = ReadBool(reader, "MemberFree");
        var hasPaid = !string.IsNullOrWhiteSpace(memberId) && await HasPaidTopicAccessAsync(connection, memberId, id);
        var isMember = !string.IsNullOrWhiteSpace(memberId) && await IsEffectiveMemberAsync(connection, memberId);
        var canAccess = isFree || hasPaid || (memberFree && isMember);
        return new
        {
            Id = id,
            Title = ReadString(reader, "Title"),
            Subtitle = ReadString(reader, "Subtitle"),
            CoverUrl = ReadString(reader, "CoverUrl"),
            Description = includeDetail || canAccess ? ReadString(reader, "Description") : "",
            CategoryIds = SplitCsv(ReadString(reader, "CategoryIds")),
            CategoryNames = SplitText(ReadString(reader, "CategoryNames")),
            CategoryName = SplitText(ReadString(reader, "CategoryNames")).FirstOrDefault() ?? "",
            Tags = ParseTags(ReadString(reader, "TagsJson")),
            IsFree = isFree,
            Price = ReadDecimal(reader, "Price"),
            MemberFree = memberFree,
            IsRecommended = ReadBool(reader, "IsRecommended"),
            IsHot = ReadBool(reader, "IsHot"),
            SortOrder = ReadInt(reader, "SortOrder"),
            Status = ReadString(reader, "Status"),
            LearnCount = ReadInt(reader, "LearnCount"),
            PurchaseCount = ReadInt(reader, "PurchaseCount"),
            ContentCount = ReadInt(reader, "ContentCount"),
            CreatedAt = ReadDateTime(reader, "CreatedAt"),
            UpdatedAt = ReadDateTime(reader, "UpdatedAt"),
            CanAccess = canAccess,
            HasPaid = hasPaid
        };
    }

    private async Task<List<object>> LoadTopicCatalogAsync(SqlConnection connection, string topicId, string? memberId, bool canAccessAll)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT tc.Id AS CatalogId, tc.SortOrder AS CatalogSortOrder, tc.IsTrial, c.*,
                   STRING_AGG(cat.Id, N',') AS CategoryIds,
                   STRING_AGG(cat.Name, N'、') AS CategoryNames
            FROM dbo.WellnessClassroomTopicContents tc
            INNER JOIN dbo.WellnessClassroomContents c ON c.Id = tc.ContentId AND c.IsDeleted = 0
            LEFT JOIN dbo.WellnessClassroomContentCategories cc ON cc.ContentId = c.Id
            LEFT JOIN dbo.SyndromeCategories cat ON cat.Id = cc.CategoryId
            WHERE tc.TopicId = @TopicId
            GROUP BY tc.Id, tc.SortOrder, tc.IsTrial, c.Id, c.TenantId, c.StoreId, c.Title, c.Subtitle, c.ContentType, c.CoverUrl,
                     c.VideoUrl, c.VideoDurationSeconds, c.RichContent, c.PreviewContent, c.RecommendationCopy, c.TagsJson, c.IsFree, c.Price, c.MemberFree,
                     c.IsRecommended, c.IsHot, c.IsTop, c.SortOrder, c.Status, c.ViewCount, c.PlayCount, c.FavoriteCount, c.CommentCount,
                     c.PublishedAt, c.CreatedAt, c.UpdatedAt, c.IsDeleted
            ORDER BY tc.SortOrder, MIN(tc.CreatedAt)
            """;
        command.Parameters.Add(Parameter("@TopicId", topicId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var isTrial = ReadBool(reader, "IsTrial");
            var content = await MapContentAsync(connection, reader, memberId, includeDetail: canAccessAll || isTrial);
            var learning = await LoadContentLearningStateAsync(connection, memberId, ReadString(reader, "Id"), topicId);
            items.Add(new { CatalogId = ReadString(reader, "CatalogId"), SortOrder = ReadInt(reader, "CatalogSortOrder"), IsTrial = isTrial, Content = content, Locked = !canAccessAll && !isTrial, Learning = learning });
        }
        return items;
    }

    private static async Task<object> LoadTopicLearningProgressAsync(SqlConnection connection, string topicId, string? memberId)
    {
        var total = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomTopicContents WHERE TopicId = @TopicId", [Parameter("@TopicId", topicId)]);
        if (string.IsNullOrWhiteSpace(memberId) || total == 0)
        {
            return new { TotalCount = total, FinishedCount = 0, ProgressPercent = 0m };
        }

        var finished = await CountAsync(connection, null, """
            SELECT COUNT(1)
            FROM dbo.WellnessClassroomTopicContents tc
            INNER JOIN dbo.WellnessClassroomLearningRecords r
                ON r.ContentId = tc.ContentId AND r.TopicId = tc.TopicId AND r.MemberId = @MemberId AND r.IsFinished = 1
            WHERE tc.TopicId = @TopicId
            """, [Parameter("@TopicId", topicId), Parameter("@MemberId", memberId)]);
        var progress = total <= 0 ? 0m : Math.Round((decimal)finished * 100m / total, 2);
        return new { TotalCount = total, FinishedCount = finished, ProgressPercent = progress };
    }

    private static async Task<object> LoadContentLearningStateAsync(SqlConnection connection, string? memberId, string contentId, string topicId)
    {
        if (string.IsNullOrWhiteSpace(memberId))
        {
            return new { ProgressPercent = 0m, VideoPositionSeconds = 0, IsFinished = false };
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP 1 ProgressPercent, VideoPositionSeconds, IsFinished
            FROM dbo.WellnessClassroomLearningRecords
            WHERE MemberId = @MemberId AND ContentId = @ContentId AND ISNULL(TopicId, N'') = @TopicId
            ORDER BY LastLearnedAt DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        command.Parameters.Add(Parameter("@ContentId", contentId));
        command.Parameters.Add(Parameter("@TopicId", topicId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? new { ProgressPercent = ReadDecimal(reader, "ProgressPercent"), VideoPositionSeconds = ReadInt(reader, "VideoPositionSeconds"), IsFinished = ReadBool(reader, "IsFinished") }
            : new { ProgressPercent = 0m, VideoPositionSeconds = 0, IsFinished = false };
    }

    private async Task<List<object>> LoadCommentsAsync(SqlConnection connection, string? contentId, bool visibleOnly, int page, int pageSize, string? memberId = null, bool? explicitVisible = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 50);
        var where = "WHERE IsDeleted = 0";
        var parameters = new List<SqlParameter>();
        if (visibleOnly) where += " AND IsVisible = 1";
        if (explicitVisible.HasValue) { where += " AND IsVisible = @IsVisible"; parameters.Add(Parameter("@IsVisible", explicitVisible.Value)); }
        if (!string.IsNullOrWhiteSpace(contentId)) { where += " AND ContentId = @ContentId"; parameters.Add(Parameter("@ContentId", contentId)); }
        if (!string.IsNullOrWhiteSpace(memberId)) { where += " AND MemberId = @MemberId"; parameters.Add(Parameter("@MemberId", memberId)); }
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT *
            FROM dbo.WellnessClassroomComments
            {where}
            ORDER BY CreatedAt DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        command.Parameters.Add(Parameter("@Offset", (page - 1) * pageSize));
        command.Parameters.Add(Parameter("@PageSize", pageSize));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                ContentId = ReadString(reader, "ContentId"),
                MemberId = ReadString(reader, "MemberId"),
                MemberNickname = ReadString(reader, "MemberNickname"),
                MemberAvatarUrl = ReadString(reader, "MemberAvatarUrl"),
                Content = ReadString(reader, "Content"),
                LikeCount = ReadInt(reader, "LikeCount"),
                IsVisible = ReadBool(reader, "IsVisible"),
                CreatedAt = ReadDateTime(reader, "CreatedAt"),
                UpdatedAt = ReadDateTime(reader, "UpdatedAt")
            });
        }
        return items;
    }

    private async Task<object> QuerySimplePagedAsync(SqlConnection connection, string sql, List<SqlParameter> parameters, int page, int pageSize, Func<SqlDataReader, object> mapper)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);
        await using var command = connection.CreateCommand();
        command.CommandText = $"{sql} OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        command.Parameters.Add(Parameter("@Offset", (page - 1) * pageSize));
        command.Parameters.Add(Parameter("@PageSize", pageSize));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) items.Add(mapper(reader));
        return new { Items = items, Pagination = Pagination(page, pageSize, items.Count) };
    }

    private static object MapLearningRecord(SqlDataReader reader) => new
    {
        Id = ReadString(reader, "Id"),
        MemberId = ReadString(reader, "MemberId"),
        ContentId = ReadString(reader, "ContentId"),
        ContentTitle = ReadString(reader, "ContentTitle"),
        TopicId = ReadString(reader, "TopicId"),
        TopicTitle = ReadString(reader, "TopicTitle"),
        ProgressPercent = ReadDecimal(reader, "ProgressPercent"),
        VideoPositionSeconds = ReadInt(reader, "VideoPositionSeconds"),
        IsFinished = ReadBool(reader, "IsFinished"),
        LastLearnedAt = ReadDateTime(reader, "LastLearnedAt")
    };

    private static object MapPurchaseOrder(SqlDataReader reader) => new
    {
        Id = ReadString(reader, "Id"),
        MemberId = ReadString(reader, "MemberId"),
        PurchaseType = ReadString(reader, "PurchaseType"),
        OrderType = ReadString(reader, "OrderType"),
        ContentId = ReadString(reader, "ContentId"),
        ContentTitle = ReadString(reader, "ContentTitle"),
        TopicId = ReadString(reader, "TopicId"),
        TopicTitle = ReadString(reader, "TopicTitle"),
        OriginalAmount = ReadDecimal(reader, "OriginalAmount"),
        PayAmount = ReadDecimal(reader, "PayAmount"),
        PaymentStatus = ReadString(reader, "PaymentStatus"),
        PaymentNo = ReadString(reader, "PaymentNo"),
        PaymentChannel = ReadString(reader, "PaymentChannel"),
        WechatOutTradeNo = ReadString(reader, "WechatOutTradeNo"),
        WechatPrepayId = ReadString(reader, "WechatPrepayId"),
        WechatTransactionId = ReadString(reader, "WechatTransactionId"),
        WechatPayStatus = ReadString(reader, "WechatPayStatus"),
        WechatPaidAt = ReadDateTime(reader, "WechatPaidAt"),
        PaidAt = ReadDateTime(reader, "PaidAt"),
        CreatedAt = ReadDateTime(reader, "CreatedAt")
    };

    private async Task<ClassroomPurchaseOrderSnapshot?> LoadPurchaseOrderSnapshotAsync(SqlConnection connection, string orderId, SqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT o.*,
                   COALESCE(c.Title, t.Title, N'养生课堂订单') AS TargetTitle
            FROM dbo.WellnessClassroomPurchaseOrders o
            LEFT JOIN dbo.WellnessClassroomContents c ON c.Id = o.ContentId
            LEFT JOIN dbo.WellnessClassroomTopics t ON t.Id = o.TopicId
            WHERE o.Id = @Id
            """;
        command.Parameters.Add(Parameter("@Id", orderId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapPurchaseOrderSnapshot(reader) : null;
    }

    private static ClassroomPurchaseOrderSnapshot MapPurchaseOrderSnapshot(SqlDataReader reader)
        => new(
            ReadString(reader, "Id"),
            ReadString(reader, "TenantId"),
            ReadString(reader, "MemberId"),
            ReadString(reader, "PurchaseType"),
            ReadString(reader, "OrderType"),
            ReadString(reader, "ContentId"),
            ReadString(reader, "TopicId"),
            ReadString(reader, "TargetTitle"),
            ReadDecimal(reader, "OriginalAmount"),
            ReadDecimal(reader, "PayAmount"),
            ReadString(reader, "PaymentStatus"),
            ReadString(reader, "PaymentNo"),
            ReadDateTime(reader, "PaidAt"),
            ReadString(reader, "PaymentChannel"),
            ReadString(reader, "WechatOutTradeNo"),
            ReadString(reader, "WechatPrepayId"),
            ReadString(reader, "WechatTransactionId"),
            ReadString(reader, "WechatPayStatus"),
            ReadDateTime(reader, "WechatPaidAt"),
            ReadDateTime(reader, "CreatedAt") ?? DateTime.MinValue,
            ReadDateTime(reader, "UpdatedAt") ?? DateTime.MinValue);

    private async Task SaveMarketingActivityAsync(SqlConnection connection, string activityId, ClassroomMarketingActivityRequest request, bool isCreate)
    {
        var name = NormalizeText(request.Name, 100, "活动名称");
        var activityType = NormalizeMarketingActivityType(request.ActivityType);
        var targetType = NormalizeMarketingTargetType(request.TargetType);
        var targetId = NormalizeOptionalText(request.TargetId, 50);
        if (targetType != "all" && string.IsNullOrWhiteSpace(targetId)) throw new InvalidOperationException("定向活动请选择内容或专题。");
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            var existsSql = targetType == "content"
                ? "SELECT Id FROM dbo.WellnessClassroomContents WHERE Id = @Id AND IsDeleted = 0"
                : "SELECT Id FROM dbo.WellnessClassroomTopics WHERE Id = @Id AND IsDeleted = 0";
            var exists = await GetScalarStringAsync(connection, null, existsSql, [Parameter("@Id", targetId)]);
            if (exists is null) throw new KeyNotFoundException("营销活动关联目标不存在。");
        }

        var parameters = new List<SqlParameter>
        {
            Parameter("@Id", activityId),
            Parameter("@TenantId", DefaultTenantId),
            Parameter("@Name", name),
            Parameter("@ActivityType", activityType),
            Parameter("@TargetType", targetType),
            Parameter("@TargetId", targetType == "all" ? "" : targetId),
            Parameter("@CouponCode", NormalizeOptionalText(request.CouponCode, 50)),
            Parameter("@DiscountAmount", Math.Max(0, request.DiscountAmount.GetValueOrDefault(0))),
            Parameter("@DiscountPercent", ClampDiscountPercent(request.DiscountPercent.GetValueOrDefault(0))),
            Parameter("@PreviewVideoSeconds", Math.Clamp(request.PreviewVideoSeconds.GetValueOrDefault(30), 1, 3600)),
            Parameter("@PreviewArticleBlocks", Math.Clamp(request.PreviewArticleBlocks.GetValueOrDefault(3), 1, 50)),
            Parameter("@TriggerSeconds", Math.Clamp(request.TriggerSeconds.GetValueOrDefault(30), 1, 3600)),
            Parameter("@PopupTitle", NormalizeOptionalText(request.PopupTitle, 100)),
            Parameter("@PopupCopy", NormalizeOptionalText(request.PopupCopy, 500)),
            Parameter("@RecommendedSolutionId", NormalizeOptionalText(request.RecommendedSolutionId, 50)),
            Parameter("@SortOrder", Math.Max(1, request.SortOrder.GetValueOrDefault(1))),
            Parameter("@Status", NormalizeMarketingStatus(request.Status)),
            Parameter("@StartsAt", request.StartsAt),
            Parameter("@EndsAt", request.EndsAt)
        };

        if (isCreate)
        {
            await ExecuteAsync(connection, null, """
                INSERT INTO dbo.WellnessClassroomMarketingActivities
                    (Id, TenantId, Name, ActivityType, TargetType, TargetId, CouponCode, DiscountAmount, DiscountPercent,
                     PreviewVideoSeconds, PreviewArticleBlocks, TriggerSeconds, PopupTitle, PopupCopy, RecommendedSolutionId,
                     SortOrder, Status, StartsAt, EndsAt, CreatedAt, UpdatedAt, IsDeleted)
                VALUES
                    (@Id, @TenantId, @Name, @ActivityType, @TargetType, @TargetId, @CouponCode, @DiscountAmount, @DiscountPercent,
                     @PreviewVideoSeconds, @PreviewArticleBlocks, @TriggerSeconds, @PopupTitle, @PopupCopy, @RecommendedSolutionId,
                     @SortOrder, @Status, @StartsAt, @EndsAt, SYSUTCDATETIME(), SYSUTCDATETIME(), 0)
                """, parameters);
            return;
        }

        await ExecuteAsync(connection, null, """
            UPDATE dbo.WellnessClassroomMarketingActivities
            SET Name = @Name,
                ActivityType = @ActivityType,
                TargetType = @TargetType,
                TargetId = @TargetId,
                CouponCode = @CouponCode,
                DiscountAmount = @DiscountAmount,
                DiscountPercent = @DiscountPercent,
                PreviewVideoSeconds = @PreviewVideoSeconds,
                PreviewArticleBlocks = @PreviewArticleBlocks,
                TriggerSeconds = @TriggerSeconds,
                PopupTitle = @PopupTitle,
                PopupCopy = @PopupCopy,
                RecommendedSolutionId = @RecommendedSolutionId,
                SortOrder = @SortOrder,
                Status = @Status,
                StartsAt = @StartsAt,
                EndsAt = @EndsAt,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND IsDeleted = 0
            """, parameters);
    }

    private async Task<object?> LoadMarketingActivityAsync(SqlConnection connection, string activityId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM dbo.WellnessClassroomMarketingActivities WHERE Id = @Id AND IsDeleted = 0";
        command.Parameters.Add(Parameter("@Id", activityId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapMarketingActivity(reader) : null;
    }

    private static object MapMarketingActivity(SqlDataReader reader) => new
    {
        Id = ReadString(reader, "Id"),
        Name = ReadString(reader, "Name"),
        ActivityType = ReadString(reader, "ActivityType"),
        TargetType = ReadString(reader, "TargetType"),
        TargetId = ReadString(reader, "TargetId"),
        CouponCode = ReadString(reader, "CouponCode"),
        DiscountAmount = ReadDecimal(reader, "DiscountAmount"),
        DiscountPercent = ReadDecimal(reader, "DiscountPercent"),
        PreviewVideoSeconds = ReadInt(reader, "PreviewVideoSeconds"),
        PreviewArticleBlocks = ReadInt(reader, "PreviewArticleBlocks"),
        TriggerSeconds = ReadInt(reader, "TriggerSeconds"),
        PopupTitle = ReadString(reader, "PopupTitle"),
        PopupCopy = ReadString(reader, "PopupCopy"),
        RecommendedSolutionId = ReadString(reader, "RecommendedSolutionId"),
        SortOrder = ReadInt(reader, "SortOrder"),
        Status = ReadString(reader, "Status"),
        StartsAt = ReadDateTime(reader, "StartsAt"),
        EndsAt = ReadDateTime(reader, "EndsAt"),
        CreatedAt = ReadDateTime(reader, "CreatedAt"),
        UpdatedAt = ReadDateTime(reader, "UpdatedAt")
    };

    private async Task UpsertLearningRecordAsync(SqlConnection connection, SqlTransaction transaction, string memberId, string contentId, string? topicId, decimal? progressPercent, int? positionSeconds, bool? isFinished)
    {
        var existing = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.WellnessClassroomLearningRecords WHERE MemberId = @MemberId AND ContentId = @ContentId AND ISNULL(TopicId, N'') = ISNULL(@TopicId, N'')", [Parameter("@MemberId", memberId), Parameter("@ContentId", contentId), Parameter("@TopicId", topicId)]);
        var progress = Math.Clamp(progressPercent.GetValueOrDefault(0), 0, 100);
        var position = Math.Max(0, positionSeconds.GetValueOrDefault(0));
        var finished = isFinished.GetValueOrDefault(progress >= 100);
        if (existing is null)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomLearningRecords
                    (Id, TenantId, MemberId, ContentId, TopicId, ProgressPercent, VideoPositionSeconds, IsFinished, LastLearnedAt, CreatedAt, UpdatedAt)
                VALUES
                    (@Id, @TenantId, @MemberId, @ContentId, @TopicId, @ProgressPercent, @VideoPositionSeconds, @IsFinished, SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME())
                """, [Parameter("@Id", NewId("class-learn")), Parameter("@TenantId", DefaultTenantId), Parameter("@MemberId", memberId), Parameter("@ContentId", contentId), Parameter("@TopicId", topicId), Parameter("@ProgressPercent", progress), Parameter("@VideoPositionSeconds", position), Parameter("@IsFinished", finished)]);
        }
        else
        {
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.WellnessClassroomLearningRecords
                SET ProgressPercent = CASE WHEN @ProgressPercent > ProgressPercent THEN @ProgressPercent ELSE ProgressPercent END,
                    VideoPositionSeconds = @VideoPositionSeconds,
                    IsFinished = CASE WHEN @IsFinished = 1 THEN 1 ELSE IsFinished END,
                    LastLearnedAt = SYSUTCDATETIME(),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id
                """, [Parameter("@Id", existing), Parameter("@ProgressPercent", progress), Parameter("@VideoPositionSeconds", position), Parameter("@IsFinished", finished)]);
        }
    }

    private async Task<NormalizedContent> NormalizeContentRequestAsync(SqlConnection connection, SqlTransaction transaction, ClassroomContentUpsertRequest request, string? existingStatus)
    {
        var title = NormalizeText(request.Title, 160, "标题");
        var type = NormalizeContentType(request.ContentType);
        var status = NormalizeStatus(request.Status ?? existingStatus ?? "draft");
        var categoryIds = await NormalizeCategoryIdsAsync(connection, transaction, request.CategoryIds);
        return new NormalizedContent(
            title,
            NormalizeOptionalText(request.Subtitle, 300),
            type,
            NormalizeOptionalText(request.CoverUrl, 500),
            NormalizeOptionalText(request.VideoUrl, 500),
            Math.Max(0, request.VideoDurationSeconds.GetValueOrDefault(0)),
            request.RichContent?.Trim() ?? "",
            request.PreviewContent?.Trim() ?? "",
            NormalizeOptionalText(request.RecommendationCopy, 500),
            categoryIds,
            await NormalizeProductIdsAsync(connection, transaction, request.RelatedProductIds),
            await NormalizeSolutionIdsAsync(connection, transaction, request.RelatedSolutionIds),
            NormalizeTags(request.Tags),
            request.IsFree.GetValueOrDefault(true),
            Math.Max(0, request.Price.GetValueOrDefault(0)),
            request.MemberFree.GetValueOrDefault(false),
            request.IsRecommended.GetValueOrDefault(false),
            request.IsHot.GetValueOrDefault(false),
            request.IsTop.GetValueOrDefault(false),
            Math.Max(1, request.SortOrder.GetValueOrDefault(1)),
            status,
            request.PublishedAt ?? (status == "published" ? DateTime.UtcNow : null));
    }

    private async Task<NormalizedTopic> NormalizeTopicRequestAsync(SqlConnection connection, SqlTransaction transaction, ClassroomTopicUpsertRequest request)
    {
        return new NormalizedTopic(
            NormalizeText(request.Title, 160, "专题标题"),
            NormalizeOptionalText(request.Subtitle, 300),
            NormalizeOptionalText(request.CoverUrl, 500),
            request.Description?.Trim() ?? "",
            await NormalizeCategoryIdsAsync(connection, transaction, request.CategoryIds),
            NormalizeTags(request.Tags),
            request.IsFree.GetValueOrDefault(true),
            Math.Max(0, request.Price.GetValueOrDefault(0)),
            request.MemberFree.GetValueOrDefault(false),
            request.IsRecommended.GetValueOrDefault(false),
            request.IsHot.GetValueOrDefault(false),
            Math.Max(1, request.SortOrder.GetValueOrDefault(1)),
            NormalizeStatus(request.Status ?? "draft"));
    }

    private async Task<List<string>> NormalizeCategoryIdsAsync(SqlConnection connection, SqlTransaction transaction, List<string>? categoryIds)
    {
        var ids = (categoryIds ?? []).Select(item => item.Trim()).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) throw new InvalidOperationException("请选择至少一个病症大类。");
        foreach (var id in ids)
        {
            var active = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.SyndromeCategories WHERE Id = @Id AND Active = 1", [Parameter("@Id", id)]);
            if (active is null) throw new InvalidOperationException("病症大类不存在或已停用。");
        }
        return ids;
    }

    private static async Task ReplaceContentCategoriesAsync(SqlConnection connection, SqlTransaction transaction, string contentId, List<string> categoryIds)
    {
        await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomContentCategories WHERE ContentId = @ContentId", [Parameter("@ContentId", contentId)]);
        foreach (var categoryId in categoryIds)
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt) VALUES (@Id, @TenantId, @ContentId, @CategoryId, SYSUTCDATETIME())", [Parameter("@Id", NewId("class-ccat")), Parameter("@TenantId", DefaultTenantId), Parameter("@ContentId", contentId), Parameter("@CategoryId", categoryId)]);
        }
    }

    private static async Task ReplaceTopicCategoriesAsync(SqlConnection connection, SqlTransaction transaction, string topicId, List<string> categoryIds)
    {
        await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = @TopicId", [Parameter("@TopicId", topicId)]);
        foreach (var categoryId in categoryIds)
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt) VALUES (@Id, @TenantId, @TopicId, @CategoryId, SYSUTCDATETIME())", [Parameter("@Id", NewId("class-tcat")), Parameter("@TenantId", DefaultTenantId), Parameter("@TopicId", topicId), Parameter("@CategoryId", categoryId)]);
        }
    }

    private static async Task ReplaceContentRelationsAsync(SqlConnection connection, SqlTransaction transaction, string contentId, List<string> productIds, List<string> solutionIds)
    {
        await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomContentProducts WHERE ContentId = @ContentId", [Parameter("@ContentId", contentId)]);
        var sort = 1;
        foreach (var productId in productIds)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomContentProducts (Id, TenantId, ContentId, ProductId, SortOrder, CreatedAt)
                VALUES (@Id, @TenantId, @ContentId, @ProductId, @SortOrder, SYSUTCDATETIME())
                """, [
                Parameter("@Id", NewId("class-cprod")),
                Parameter("@TenantId", DefaultTenantId),
                Parameter("@ContentId", contentId),
                Parameter("@ProductId", productId),
                Parameter("@SortOrder", sort++)
            ]);
        }

        await ExecuteAsync(connection, transaction, "DELETE FROM dbo.WellnessClassroomContentSolutions WHERE ContentId = @ContentId", [Parameter("@ContentId", contentId)]);
        sort = 1;
        foreach (var solutionId in solutionIds)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.WellnessClassroomContentSolutions (Id, TenantId, ContentId, SolutionId, SortOrder, CreatedAt)
                VALUES (@Id, @TenantId, @ContentId, @SolutionId, @SortOrder, SYSUTCDATETIME())
                """, [
                Parameter("@Id", NewId("class-csol")),
                Parameter("@TenantId", DefaultTenantId),
                Parameter("@ContentId", contentId),
                Parameter("@SolutionId", solutionId),
                Parameter("@SortOrder", sort++)
            ]);
        }
    }

    private async Task<List<string>> NormalizeProductIdsAsync(SqlConnection connection, SqlTransaction transaction, List<string>? productIds)
    {
        var ids = NormalizeRelationIds(productIds);
        foreach (var id in ids)
        {
            var exists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.Products WHERE Id = @Id AND Active = 1", [Parameter("@Id", id)]);
            if (exists is null) throw new InvalidOperationException("关联商品不存在或已停用。");
        }
        return ids;
    }

    private async Task<List<string>> NormalizeSolutionIdsAsync(SqlConnection connection, SqlTransaction transaction, List<string>? solutionIds)
    {
        var ids = NormalizeRelationIds(solutionIds);
        foreach (var id in ids)
        {
            var exists = await GetScalarStringAsync(connection, transaction, "SELECT Id FROM dbo.TeaTreatmentSolutions WHERE Id = @Id AND Active = 1", [Parameter("@Id", id)]);
            if (exists is null) throw new InvalidOperationException("关联调理方案不存在或已停用。");
        }
        return ids;
    }

    private static List<string> NormalizeRelationIds(IEnumerable<string>? ids) => (ids ?? [])
        .Select(item => item.Trim())
        .Where(item => item.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(12)
        .ToList();

    private static async Task<List<string>> LoadContentRelationIdsAsync(SqlConnection connection, string tableName, string columnName, string contentId)
    {
        if (tableName != "WellnessClassroomContentProducts" && tableName != "WellnessClassroomContentSolutions") return [];
        if (columnName != "ProductId" && columnName != "SolutionId") return [];
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {columnName}
            FROM dbo.{tableName}
            WHERE ContentId = @ContentId
            ORDER BY SortOrder, CreatedAt
            """;
        command.Parameters.Add(Parameter("@ContentId", contentId));
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) ids.Add(ReadString(reader, columnName));
        return ids;
    }

    private static async Task<List<object>> LoadRelatedProductsAsync(SqlConnection connection, string contentId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.Id, p.Name, p.[Line], p.Price, p.SuitableFor, p.BaseSalesCount,
                   COALESCE(media.StorageUrl, N'') AS CoverUrl
            FROM dbo.WellnessClassroomContentProducts cp
            INNER JOIN dbo.Products p ON p.Id = cp.ProductId AND p.Active = 1
            OUTER APPLY (
                SELECT TOP 1 StorageUrl
                FROM dbo.ProductMedia m
                WHERE m.ProductId = p.Id AND m.MediaType IN (N'image', N'cover')
                ORDER BY m.IsCover DESC, m.SortOrder, m.CreatedAt
            ) media
            WHERE cp.ContentId = @ContentId
            ORDER BY cp.SortOrder, cp.CreatedAt
            """;
        command.Parameters.Add(Parameter("@ContentId", contentId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Line = ReadString(reader, "Line"),
                Price = ReadDecimal(reader, "Price"),
                SuitableFor = ReadString(reader, "SuitableFor"),
                BaseSalesCount = ReadInt(reader, "BaseSalesCount"),
                CoverUrl = ReadString(reader, "CoverUrl")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadRelatedSolutionsAsync(SqlConnection connection, string contentId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.Id, s.SecondaryCategoryId, child.CategoryId AS PrimaryCategoryId,
                   parent.Name AS PrimaryCategoryName, child.Name AS SecondaryCategoryName,
                   s.Name, s.[Description], s.ImageUrl, s.Days, s.Price, s.Tags, s.ProductId, p.Name AS ProductName
            FROM dbo.WellnessClassroomContentSolutions cs
            INNER JOIN dbo.TeaTreatmentSolutions s ON s.Id = cs.SolutionId AND s.Active = 1
            LEFT JOIN dbo.SyndromeChildCategories child ON child.Id = s.SecondaryCategoryId
            LEFT JOIN dbo.SyndromeCategories parent ON parent.Id = child.CategoryId
            LEFT JOIN dbo.Products p ON p.Id = s.ProductId
            WHERE cs.ContentId = @ContentId
            ORDER BY cs.SortOrder, cs.CreatedAt
            """;
        command.Parameters.Add(Parameter("@ContentId", contentId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Description = ReadString(reader, "Description"),
                ImageUrl = ReadString(reader, "ImageUrl"),
                Days = ReadInt(reader, "Days"),
                Price = ReadDecimal(reader, "Price"),
                Tags = SplitText(ReadString(reader, "Tags").Replace(",", "、")),
                PrimaryCategoryId = ReadString(reader, "PrimaryCategoryId"),
                PrimaryCategoryName = ReadString(reader, "PrimaryCategoryName"),
                SecondaryCategoryId = ReadString(reader, "SecondaryCategoryId"),
                SecondaryCategoryName = ReadString(reader, "SecondaryCategoryName"),
                ProductId = ReadString(reader, "ProductId"),
                ProductName = ReadString(reader, "ProductName")
            });
        }
        return items;
    }

    private async Task<bool> HasPaidContentAccessAsync(SqlConnection connection, string memberId, string contentId)
    {
        var paid = await CountAsync(connection, null, """
            SELECT COUNT(1)
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE MemberId = @MemberId AND PurchaseType = N'content' AND ContentId = @ContentId AND PaymentStatus = N'Paid'
            """, [Parameter("@MemberId", memberId), Parameter("@ContentId", contentId)]);
        if (paid > 0) return true;
        var topicPaid = await CountAsync(connection, null, """
            SELECT COUNT(1)
            FROM dbo.WellnessClassroomTopicContents tc
            INNER JOIN dbo.WellnessClassroomPurchaseOrders o ON o.TopicId = tc.TopicId AND o.PurchaseType = N'topic' AND o.PaymentStatus = N'Paid'
            WHERE o.MemberId = @MemberId AND tc.ContentId = @ContentId
            """, [Parameter("@MemberId", memberId), Parameter("@ContentId", contentId)]);
        return topicPaid > 0;
    }

    private async Task<bool> HasPaidTopicAccessAsync(SqlConnection connection, string memberId, string topicId)
    {
        var paid = await CountAsync(connection, null, "SELECT COUNT(1) FROM dbo.WellnessClassroomPurchaseOrders WHERE MemberId = @MemberId AND PurchaseType = N'topic' AND TopicId = @TopicId AND PaymentStatus = N'Paid'", [Parameter("@MemberId", memberId), Parameter("@TopicId", topicId)]);
        return paid > 0;
    }

    private async Task<bool> IsEffectiveMemberAsync(SqlConnection connection, string? memberId)
    {
        if (string.IsNullOrWhiteSpace(memberId)) return false;
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT LevelKey FROM dbo.Members WHERE Id = @MemberId";
        command.Parameters.Add(Parameter("@MemberId", memberId));
        var value = (await command.ExecuteScalarAsync())?.ToString() ?? "";
        return !string.IsNullOrWhiteSpace(value)
            && !string.Equals(value, "normal", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(value, "default", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(value, "standard", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<decimal> LoadTargetPriceAsync(SqlConnection connection, string type, string targetId)
    {
        var sql = type == "content"
            ? "SELECT Price FROM dbo.WellnessClassroomContents WHERE Id = @Id AND IsDeleted = 0"
            : "SELECT Price FROM dbo.WellnessClassroomTopics WHERE Id = @Id AND IsDeleted = 0";
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add(Parameter("@Id", targetId));
        var value = await command.ExecuteScalarAsync();
        if (value is null || value == DBNull.Value) throw new KeyNotFoundException("购买目标不存在。");
        return Convert.ToDecimal(value);
    }

    private async Task<ClassroomPriceQuote> QuotePurchaseAsync(SqlConnection connection, string type, string targetId, string memberId)
    {
        var original = await LoadTargetPriceAsync(connection, type, targetId.Trim());
        var offers = await LoadActiveMarketingActivitiesAsync(connection, type, targetId.Trim());
        var isMember = await IsEffectiveMemberAsync(connection, memberId);
        var isNewUser = await CountAsync(connection, null, """
            SELECT COUNT(1)
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE MemberId = @MemberId AND PaymentStatus = N'Paid'
            """, [Parameter("@MemberId", memberId)]) == 0;

        var bestPay = original;
        var bestDiscount = 0m;
        var best = (Id: "", Name: "", Type: "");
        foreach (var offer in offers)
        {
            var activityType = ReadObjectString(offer, "ActivityType");
            var nextPay = activityType switch
            {
                "limited_free" => 0m,
                "coupon" => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                "member_discount" when isMember => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                "new_user" when isNewUser => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                _ => original
            };
            var discount = Math.Max(0, original - nextPay);
            if (discount > bestDiscount)
            {
                bestPay = nextPay;
                bestDiscount = discount;
                best = (ReadObjectString(offer, "Id"), ReadObjectString(offer, "Name"), activityType);
            }
        }

        return new ClassroomPriceQuote(original, decimal.Round(bestPay, 2), decimal.Round(bestDiscount, 2), bestPay <= 0 && original > 0, best.Id, best.Name, best.Type);
    }

    private async Task<List<object>> GetAvailableOffersAsync(SqlConnection connection, string type, string targetId, string? memberId)
    {
        var original = await LoadTargetPriceAsync(connection, type, targetId);
        var offers = await LoadActiveMarketingActivitiesAsync(connection, type, targetId);
        var isMember = await IsEffectiveMemberAsync(connection, memberId);
        var isNewUser = !string.IsNullOrWhiteSpace(memberId) && await CountAsync(connection, null, """
            SELECT COUNT(1)
            FROM dbo.WellnessClassroomPurchaseOrders
            WHERE MemberId = @MemberId AND PaymentStatus = N'Paid'
            """, [Parameter("@MemberId", memberId)]) == 0;

        return offers.Select(offer =>
        {
            var activityType = ReadObjectString(offer, "ActivityType");
            var enabledForUser = activityType switch
            {
                "member_discount" => isMember,
                "new_user" => isNewUser,
                "popup_solution" => true,
                _ => true
            };
            var payAmount = activityType switch
            {
                "limited_free" => 0m,
                "coupon" => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                "member_discount" when isMember => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                "new_user" when isNewUser => ApplyDiscount(original, ReadObjectDecimal(offer, "DiscountAmount"), ReadObjectDecimal(offer, "DiscountPercent")),
                _ => original
            };
            return new
            {
                Id = ReadObjectString(offer, "Id"),
                Name = ReadObjectString(offer, "Name"),
                ActivityType = activityType,
                CouponCode = ReadObjectString(offer, "CouponCode"),
                OriginalAmount = original,
                PayAmount = decimal.Round(payAmount, 2),
                DiscountAmount = decimal.Round(Math.Max(0, original - payAmount), 2),
                EnabledForUser = enabledForUser,
                PreviewVideoSeconds = ReadObjectDecimal(offer, "PreviewVideoSeconds"),
                PreviewArticleBlocks = ReadObjectDecimal(offer, "PreviewArticleBlocks"),
                TriggerSeconds = ReadObjectDecimal(offer, "TriggerSeconds"),
                PopupTitle = ReadObjectString(offer, "PopupTitle"),
                PopupCopy = ReadObjectString(offer, "PopupCopy"),
                StartsAt = ReadObjectValue(offer, "StartsAt"),
                EndsAt = ReadObjectValue(offer, "EndsAt")
            };
        }).ToList<object>();
    }

    private async Task<object?> LoadPopupPromotionAsync(SqlConnection connection, string type, string targetId, int positionSeconds)
    {
        var offers = await LoadActiveMarketingActivitiesAsync(connection, type, targetId);
        var popup = offers
            .Where(item => ReadObjectString(item, "ActivityType") == "popup_solution")
            .Where(item => positionSeconds <= 0 || positionSeconds >= (int)ReadObjectDecimal(item, "TriggerSeconds"))
            .OrderBy(item => ReadObjectDecimal(item, "SortOrder"))
            .FirstOrDefault();
        if (popup is null) return null;

        var solutionId = ReadObjectString(popup, "RecommendedSolutionId");
        object? solution = string.IsNullOrWhiteSpace(solutionId)
            ? null
            : await LoadSolutionSummaryAsync(connection, solutionId);
        return new
        {
            Id = ReadObjectString(popup, "Id"),
            Title = ReadObjectString(popup, "PopupTitle") is { Length: > 0 } title ? title : "推荐调理方案",
            Copy = ReadObjectString(popup, "PopupCopy"),
            TriggerSeconds = ReadObjectDecimal(popup, "TriggerSeconds"),
            RecommendedSolution = solution
        };
    }

    private async Task<object?> LoadSolutionSummaryAsync(SqlConnection connection, string solutionId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.Id, s.Name, s.[Description], s.ImageUrl, s.Days, s.Price, s.ProductId, p.Name AS ProductName
            FROM dbo.TeaTreatmentSolutions s
            LEFT JOIN dbo.Products p ON p.Id = s.ProductId
            WHERE s.Id = @Id AND s.Active = 1
            """;
        command.Parameters.Add(Parameter("@Id", solutionId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Description = ReadString(reader, "Description"),
                ImageUrl = ReadString(reader, "ImageUrl"),
                Days = ReadInt(reader, "Days"),
                Price = ReadDecimal(reader, "Price"),
                ProductId = ReadString(reader, "ProductId"),
                ProductName = ReadString(reader, "ProductName")
            }
            : null;
    }

    private async Task<List<object>> LoadActiveMarketingActivitiesAsync(SqlConnection connection, string type, string targetId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT *
            FROM dbo.WellnessClassroomMarketingActivities
            WHERE TenantId = @TenantId
              AND IsDeleted = 0
              AND Status = N'active'
              AND (StartsAt IS NULL OR StartsAt <= SYSUTCDATETIME())
              AND (EndsAt IS NULL OR EndsAt >= SYSUTCDATETIME())
              AND (TargetType = N'all' OR (TargetType = @TargetType AND TargetId = @TargetId))
            ORDER BY SortOrder, CreatedAt DESC
            """;
        command.Parameters.Add(Parameter("@TenantId", DefaultTenantId));
        command.Parameters.Add(Parameter("@TargetType", type));
        command.Parameters.Add(Parameter("@TargetId", targetId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) items.Add(MapMarketingActivity(reader));
        return items;
    }

    private static decimal ApplyDiscount(decimal original, decimal amount, decimal percent)
    {
        var byPercent = percent > 0 ? original * (1 - Math.Clamp(percent, 0, 1)) : original;
        var byAmount = amount > 0 ? original - amount : original;
        return decimal.Round(Math.Max(0, Math.Min(byPercent, byAmount)), 2);
    }

    private static async Task<List<object>> LoadHotContentsAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP 8 Id, Title, ContentType, CoverUrl, PlayCount, ViewCount, FavoriteCount
            FROM dbo.WellnessClassroomContents
            WHERE TenantId = @TenantId AND IsDeleted = 0
            ORDER BY PlayCount DESC, ViewCount DESC, FavoriteCount DESC, UpdatedAt DESC
            """;
        command.Parameters.Add(Parameter("@TenantId", DefaultTenantId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Title = ReadString(reader, "Title"),
                ContentType = ReadString(reader, "ContentType"),
                CoverUrl = ReadString(reader, "CoverUrl"),
                PlayCount = ReadInt(reader, "PlayCount"),
                ViewCount = ReadInt(reader, "ViewCount"),
                FavoriteCount = ReadInt(reader, "FavoriteCount")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadContentStatisticsAsync(SqlConnection connection, string? categoryId, string? tag, DateTime? from, DateTime? to)
    {
        var where = "WHERE c.TenantId = @TenantId AND c.IsDeleted = 0";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        ApplyTimeRange(ref where, parameters, "c.CreatedAt", from, to);
        if (!string.IsNullOrWhiteSpace(categoryId)) { where += " AND EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories cc WHERE cc.ContentId = c.Id AND cc.CategoryId = @CategoryId)"; parameters.Add(Parameter("@CategoryId", categoryId.Trim())); }
        if (!string.IsNullOrWhiteSpace(tag)) { where += " AND c.TagsJson LIKE @Tag"; parameters.Add(Parameter("@Tag", $"%{tag.Trim()}%")); }

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT c.Id, c.Title, c.ViewCount, c.PlayCount, c.FavoriteCount, c.CommentCount,
                   COALESCE(buy.BuyClicks, 0) AS BuyClicks,
                   COALESCE(p.PurchaseCount, 0) AS PurchaseCount
            FROM dbo.WellnessClassroomContents c
            OUTER APPLY (
                SELECT COUNT(1) AS BuyClicks
                FROM dbo.WellnessClassroomConversionEvents e
                WHERE e.ContentId = c.Id AND e.EventType IN (N'purchase_click', N'product', N'solution', N'plan')
            ) buy
            OUTER APPLY (
                SELECT COUNT(1) AS PurchaseCount
                FROM dbo.WellnessClassroomPurchaseOrders o
                WHERE o.ContentId = c.Id AND o.PaymentStatus = N'Paid'
            ) p
            {where}
            ORDER BY c.PlayCount DESC, c.ViewCount DESC, c.UpdatedAt DESC
            """;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var buyClicks = ReadInt(reader, "BuyClicks");
            var purchases = ReadInt(reader, "PurchaseCount");
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Title = ReadString(reader, "Title"),
                ViewCount = ReadInt(reader, "ViewCount"),
                PlayCount = ReadInt(reader, "PlayCount"),
                BuyClicks = buyClicks,
                FavoriteCount = ReadInt(reader, "FavoriteCount"),
                CommentCount = ReadInt(reader, "CommentCount"),
                PurchaseCount = purchases,
                ConversionRate = buyClicks <= 0 ? 0m : Math.Round(purchases * 100m / buyClicks, 2)
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadTopicStatisticsAsync(SqlConnection connection, string? categoryId, string? tag, DateTime? from, DateTime? to)
    {
        var where = "WHERE t.TenantId = @TenantId AND t.IsDeleted = 0";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        ApplyTimeRange(ref where, parameters, "t.CreatedAt", from, to);
        if (!string.IsNullOrWhiteSpace(categoryId)) { where += " AND EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories tc WHERE tc.TopicId = t.Id AND tc.CategoryId = @CategoryId)"; parameters.Add(Parameter("@CategoryId", categoryId.Trim())); }
        if (!string.IsNullOrWhiteSpace(tag)) { where += " AND t.TagsJson LIKE @Tag"; parameters.Add(Parameter("@Tag", $"%{tag.Trim()}%")); }

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT t.Id, t.Title, t.LearnCount,
                   COALESCE(buy.BuyClicks, 0) AS BuyClicks,
                   COALESCE(p.PurchaseCount, 0) AS PurchaseCount
            FROM dbo.WellnessClassroomTopics t
            OUTER APPLY (
                SELECT COUNT(1) AS BuyClicks
                FROM dbo.WellnessClassroomConversionEvents e
                WHERE e.TopicId = t.Id AND e.EventType IN (N'purchase_click', N'plan')
            ) buy
            OUTER APPLY (
                SELECT COUNT(1) AS PurchaseCount
                FROM dbo.WellnessClassroomPurchaseOrders o
                WHERE o.TopicId = t.Id AND o.PaymentStatus = N'Paid'
            ) p
            {where}
            ORDER BY t.LearnCount DESC, PurchaseCount DESC, t.UpdatedAt DESC
            """;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var learnCount = ReadInt(reader, "LearnCount");
            var purchases = ReadInt(reader, "PurchaseCount");
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Title = ReadString(reader, "Title"),
                LearnCount = learnCount,
                BuyClicks = ReadInt(reader, "BuyClicks"),
                PurchaseCount = purchases,
                ConversionRate = learnCount <= 0 ? 0m : Math.Round(purchases * 100m / learnCount, 2)
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadBehaviorStatisticsAsync(SqlConnection connection, DateTime? from, DateTime? to)
    {
        var where = "WHERE TenantId = @TenantId";
        var parameters = new List<SqlParameter> { Parameter("@TenantId", DefaultTenantId) };
        ApplyTimeRange(ref where, parameters, "CreatedAt", from, to);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT EventType, COUNT(1) AS TotalCount
            FROM dbo.WellnessClassroomConversionEvents
            {where}
            GROUP BY EventType
            ORDER BY TotalCount DESC
            """;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new { EventType = ReadString(reader, "EventType"), TotalCount = ReadInt(reader, "TotalCount") });
        }
        return items;
    }

    private static async Task<List<object>> LoadProductOptionsAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP 200 Id, Name, [Line], Price, SuitableFor
            FROM dbo.Products
            WHERE Active = 1
            ORDER BY SortOrder, CreatedAt DESC
            """;
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Line = ReadString(reader, "Line"),
                Price = ReadDecimal(reader, "Price"),
                SuitableFor = ReadString(reader, "SuitableFor")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadSolutionOptionsAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP 200 s.Id, s.SecondaryCategoryId, child.CategoryId AS PrimaryCategoryId,
                   parent.Name AS PrimaryCategoryName, child.Name AS SecondaryCategoryName,
                   s.Name, s.[Description], s.Days, s.Price, s.ProductId, p.Name AS ProductName
            FROM dbo.TeaTreatmentSolutions s
            LEFT JOIN dbo.SyndromeChildCategories child ON child.Id = s.SecondaryCategoryId
            LEFT JOIN dbo.SyndromeCategories parent ON parent.Id = child.CategoryId
            LEFT JOIN dbo.Products p ON p.Id = s.ProductId
            WHERE s.Active = 1
            ORDER BY parent.SortOrder, child.SortOrder, s.SortOrder, s.CreatedAt DESC
            """;
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                Name = ReadString(reader, "Name"),
                Description = ReadString(reader, "Description"),
                Days = ReadInt(reader, "Days"),
                Price = ReadDecimal(reader, "Price"),
                PrimaryCategoryId = ReadString(reader, "PrimaryCategoryId"),
                PrimaryCategoryName = ReadString(reader, "PrimaryCategoryName"),
                SecondaryCategoryId = ReadString(reader, "SecondaryCategoryId"),
                SecondaryCategoryName = ReadString(reader, "SecondaryCategoryName"),
                ProductId = ReadString(reader, "ProductId"),
                ProductName = ReadString(reader, "ProductName")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadMemberLearningRecordsAsync(SqlConnection connection, string memberId, int limit)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP {Math.Clamp(limit, 1, 50)} r.Id, r.ContentId, r.TopicId, r.ProgressPercent, r.VideoPositionSeconds, r.IsFinished, r.LastLearnedAt,
                   c.Title AS ContentTitle, c.CoverUrl, c.ContentType, t.Title AS TopicTitle
            FROM dbo.WellnessClassroomLearningRecords r
            INNER JOIN dbo.WellnessClassroomContents c ON c.Id = r.ContentId AND c.IsDeleted = 0
            LEFT JOIN dbo.WellnessClassroomTopics t ON t.Id = r.TopicId
            WHERE r.MemberId = @MemberId
            ORDER BY r.LastLearnedAt DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) items.Add(MapMemberLearning(reader));
        return items;
    }

    private static async Task<List<object>> LoadMemberPurchasedTopicsAsync(SqlConnection connection, string memberId, int limit)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP {Math.Clamp(limit, 1, 50)} o.Id AS OrderId, o.OrderType, o.PayAmount, o.PaidAt, t.Id AS TopicId, t.Title, t.CoverUrl, t.Description
            FROM dbo.WellnessClassroomPurchaseOrders o
            INNER JOIN dbo.WellnessClassroomTopics t ON t.Id = o.TopicId AND t.IsDeleted = 0
            WHERE o.MemberId = @MemberId AND o.PurchaseType = N'topic' AND o.PaymentStatus = N'Paid'
            ORDER BY o.PaidAt DESC, o.CreatedAt DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                OrderId = ReadString(reader, "OrderId"),
                OrderType = ReadString(reader, "OrderType"),
                TargetType = "topic",
                TopicId = ReadString(reader, "TopicId"),
                Title = ReadString(reader, "Title"),
                CoverUrl = ReadString(reader, "CoverUrl"),
                Description = ReadString(reader, "Description"),
                PayAmount = ReadDecimal(reader, "PayAmount"),
                PaidAt = ReadDateTime(reader, "PaidAt")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadMemberPurchasedContentsAsync(SqlConnection connection, string memberId, int limit)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP {Math.Clamp(limit, 1, 50)} o.Id AS OrderId, o.OrderType, o.PayAmount, o.PaidAt,
                   c.Id AS ContentId, c.Title, c.CoverUrl, c.ContentType, c.Subtitle
            FROM dbo.WellnessClassroomPurchaseOrders o
            INNER JOIN dbo.WellnessClassroomContents c ON c.Id = o.ContentId AND c.IsDeleted = 0
            WHERE o.MemberId = @MemberId AND o.PurchaseType = N'content' AND o.PaymentStatus = N'Paid'
            ORDER BY o.PaidAt DESC, o.CreatedAt DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                OrderId = ReadString(reader, "OrderId"),
                OrderType = ReadString(reader, "OrderType"),
                TargetType = "content",
                ContentId = ReadString(reader, "ContentId"),
                Title = ReadString(reader, "Title"),
                CoverUrl = ReadString(reader, "CoverUrl"),
                ContentType = ReadString(reader, "ContentType"),
                Subtitle = ReadString(reader, "Subtitle"),
                PayAmount = ReadDecimal(reader, "PayAmount"),
                PaidAt = ReadDateTime(reader, "PaidAt")
            });
        }
        return items;
    }

    private static async Task<List<object>> LoadMemberFavoritesAsync(SqlConnection connection, string memberId, int limit)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP {Math.Clamp(limit, 1, 50)} f.Id, f.ContentId, f.TopicId, f.CreatedAt,
                   c.Title AS ContentTitle, c.CoverUrl AS ContentCoverUrl, c.ContentType,
                   t.Title AS TopicTitle, t.CoverUrl AS TopicCoverUrl
            FROM dbo.WellnessClassroomFavorites f
            LEFT JOIN dbo.WellnessClassroomContents c ON c.Id = f.ContentId AND c.IsDeleted = 0
            LEFT JOIN dbo.WellnessClassroomTopics t ON t.Id = f.TopicId AND t.IsDeleted = 0
            WHERE f.MemberId = @MemberId
            ORDER BY f.CreatedAt DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        var items = new List<object>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var contentId = ReadString(reader, "ContentId");
            items.Add(new
            {
                Id = ReadString(reader, "Id"),
                TargetType = string.IsNullOrWhiteSpace(contentId) ? "topic" : "content",
                ContentId = contentId,
                TopicId = ReadString(reader, "TopicId"),
                Title = string.IsNullOrWhiteSpace(contentId) ? ReadString(reader, "TopicTitle") : ReadString(reader, "ContentTitle"),
                CoverUrl = string.IsNullOrWhiteSpace(contentId) ? ReadString(reader, "TopicCoverUrl") : ReadString(reader, "ContentCoverUrl"),
                ContentType = ReadString(reader, "ContentType"),
                CreatedAt = ReadDateTime(reader, "CreatedAt")
            });
        }
        return items;
    }

    private static object MapMemberLearning(SqlDataReader reader) => new
    {
        Id = ReadString(reader, "Id"),
        ContentId = ReadString(reader, "ContentId"),
        TopicId = ReadString(reader, "TopicId"),
        ContentTitle = ReadString(reader, "ContentTitle"),
        TopicTitle = ReadString(reader, "TopicTitle"),
        CoverUrl = ReadString(reader, "CoverUrl"),
        ContentType = ReadString(reader, "ContentType"),
        ProgressPercent = ReadDecimal(reader, "ProgressPercent"),
        VideoPositionSeconds = ReadInt(reader, "VideoPositionSeconds"),
        IsFinished = ReadBool(reader, "IsFinished"),
        LastLearnedAt = ReadDateTime(reader, "LastLearnedAt")
    };

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        var builder = new SqlConnectionStringBuilder(_connectionString)
        {
            MultipleActiveResultSets = true
        };
        var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<int> ExecuteAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.Add(CloneParameter(parameter));
        var result = await command.ExecuteScalarAsync();
        return result is null || result == DBNull.Value ? 0 : Convert.ToInt64(result);
    }

    private static async Task<string?> GetScalarStringAsync(SqlConnection connection, SqlTransaction? transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.Add(CloneParameter(parameter));
        var result = await command.ExecuteScalarAsync();
        return result is null || result == DBNull.Value ? null : result.ToString();
    }

    private static SqlParameter Parameter(string name, object? value) => new(name, value ?? DBNull.Value);
    private static SqlParameter CloneParameter(SqlParameter parameter) => new(parameter.ParameterName, parameter.Value);
    private static object Pagination(int page, int pageSize, long total) => new { Page = page, PageSize = pageSize, TotalCount = total, TotalPages = (int)Math.Ceiling(total / (double)Math.Max(1, pageSize)) };
    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(prefix.Length + 33, 50)];
    private static decimal ClampDiscountPercent(decimal value) => Math.Clamp(value, 0, 1);

    private static void ApplyTimeRange(ref string where, List<SqlParameter> parameters, string column, DateTime? from, DateTime? to)
    {
        if (from.HasValue) { where += $" AND {column} >= @From"; parameters.Add(Parameter("@From", from.Value)); }
        if (to.HasValue) { where += $" AND {column} < @To"; parameters.Add(Parameter("@To", to.Value.AddDays(1))); }
    }

    private static string Csv(string value)
    {
        var text = value ?? "";
        return text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }

    private static object? ReadObjectValue(object source, string name)
        => source.GetType().GetProperty(name)?.GetValue(source);

    private static string ReadObjectString(object source, string name)
        => ReadObjectValue(source, name)?.ToString() ?? "";

    private static decimal ReadObjectDecimal(object source, string name)
    {
        var value = ReadObjectValue(source, name);
        if (value is null) return 0;
        return value is decimal number ? number : Convert.ToDecimal(value);
    }

    private static string NormalizeText(string? value, int maxLength, string label)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0) throw new InvalidOperationException($"{label}不能为空。");
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string NormalizeOptionalText(string? value, int maxLength)
    {
        var text = value?.Trim() ?? "";
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string NormalizeContentType(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "video" => "video",
        "article" => "article",
        "mixed" => "mixed",
        _ => throw new InvalidOperationException("内容类型只能是视频、图文或图文视频。")
    };

    private static string NormalizeStatus(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "draft" => "draft",
        "published" => "published",
        "offline" => "offline",
        _ => throw new InvalidOperationException("状态只能是草稿、已发布或已下架。")
    };

    private static string NormalizePurchaseType(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "content" => "content",
        "classroom_content" => "content",
        "topic" => "topic",
        "classroom_topic" => "topic",
        _ => throw new InvalidOperationException("购买类型只能是内容或专题。")
    };

    private static string ToOrderType(string purchaseType) => purchaseType == "topic" ? "classroom_topic" : "classroom_content";

    private static string CreateClassroomWechatOutTradeNo()
        => $"CW{DateTimeOffset.UtcNow:yyyyMMddHHmmss}{Guid.NewGuid():N}"[..32];

    private static string NormalizePaymentStatus(string? value) => (value ?? "").Trim() switch
    {
        "Pending" or "pending" or "待支付" => "Pending",
        "Paid" or "paid" or "已支付" => "Paid",
        "Refunded" or "refunded" or "已退款" => "Refunded",
        _ => throw new InvalidOperationException("支付状态不正确。")
    };

    private static string NormalizeConversionEventType(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "consult" => "consult",
        "plan" => "plan",
        "product" => "product",
        "solution" => "solution",
        "purchase_click" => "purchase_click",
        "popup_show" => "popup_show",
        "popup_click" => "popup_click",
        _ => throw new InvalidOperationException("转化事件类型不正确。")
    };

    private static string NormalizeMarketingActivityType(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "limited_free" => "limited_free",
        "coupon" => "coupon",
        "member_discount" => "member_discount",
        "new_user" => "new_user",
        "popup_solution" => "popup_solution",
        _ => throw new InvalidOperationException("营销活动类型不正确。")
    };

    private static string NormalizeMarketingTargetType(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "" or "all" => "all",
        "content" => "content",
        "topic" => "topic",
        _ => throw new InvalidOperationException("营销活动目标类型不正确。")
    };

    private static string NormalizeMarketingStatus(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "" or "active" => "active",
        "paused" => "paused",
        _ => throw new InvalidOperationException("营销活动状态不正确。")
    };

    private static string NormalizeContentSort(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "hot" => "c.PlayCount DESC, c.ViewCount DESC, c.SortOrder, c.PublishedAt DESC",
        "latest" => "c.PublishedAt DESC, c.CreatedAt DESC",
        _ => "c.IsTop DESC, c.SortOrder, c.PublishedAt DESC, c.CreatedAt DESC"
    };

    private static List<string> NormalizeTags(IEnumerable<string>? tags) => (tags ?? [])
        .Select(item => item.Trim())
        .Where(item => item.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(20)
        .Select(item => item.Length > 30 ? item[..30] : item)
        .ToList();

    private static List<string> ParseTags(string json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? []; }
        catch { return []; }
    }

    private static List<string> SplitCsv(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    private static List<string> SplitText(string value) => value.Split('、', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    private static string ReadString(SqlDataReader reader, string name) => reader[name] is DBNull ? "" : Convert.ToString(reader[name]) ?? "";
    private static int ReadInt(SqlDataReader reader, string name) => reader[name] is DBNull ? 0 : Convert.ToInt32(reader[name]);
    private static bool ReadBool(SqlDataReader reader, string name) => reader[name] is not DBNull && Convert.ToBoolean(reader[name]);
    private static decimal ReadDecimal(SqlDataReader reader, string name) => reader[name] is DBNull ? 0m : Convert.ToDecimal(reader[name]);
    private static DateTime? ReadDateTime(SqlDataReader reader, string name) => reader[name] is DBNull ? null : Convert.ToDateTime(reader[name]);

    private sealed class ContentQuery
    {
        public string? CategoryId { get; set; }
        public string? Type { get; set; }
        public bool? IsFree { get; set; }
        public string? Keyword { get; set; }
        public string? Sort { get; set; }
        public string? Status { get; set; }
        public bool? Recommended { get; set; }
        public bool PublishedOnly { get; set; }
        public bool IncludeDeleted { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    private sealed class TopicQuery
    {
        public string? CategoryId { get; set; }
        public bool? IsFree { get; set; }
        public string? Keyword { get; set; }
        public string? Sort { get; set; }
        public string? Status { get; set; }
        public bool? Recommended { get; set; }
        public bool PublishedOnly { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    private sealed record NormalizedContent(string Title, string Subtitle, string ContentType, string CoverUrl, string VideoUrl, int VideoDurationSeconds, string RichContent, string PreviewContent, string RecommendationCopy, List<string> CategoryIds, List<string> RelatedProductIds, List<string> RelatedSolutionIds, List<string> Tags, bool IsFree, decimal Price, bool MemberFree, bool IsRecommended, bool IsHot, bool IsTop, int SortOrder, string Status, DateTime? PublishedAt);
    private sealed record NormalizedTopic(string Title, string Subtitle, string CoverUrl, string Description, List<string> CategoryIds, List<string> Tags, bool IsFree, decimal Price, bool MemberFree, bool IsRecommended, bool IsHot, int SortOrder, string Status);
}
