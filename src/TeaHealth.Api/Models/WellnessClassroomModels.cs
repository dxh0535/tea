namespace TeaHealth.Api.Models;

public sealed record ClassroomContentUpsertRequest(
    string Title,
    string? Subtitle,
    string ContentType,
    string? CoverUrl,
    string? VideoUrl,
    int? VideoDurationSeconds,
    string? RichContent,
    string? PreviewContent,
    string? RecommendationCopy,
    List<string>? CategoryIds,
    List<string>? RelatedProductIds,
    List<string>? RelatedSolutionIds,
    List<string>? Tags,
    bool? IsRecommended,
    bool? IsHot,
    bool? IsTop,
    bool? IsFree,
    decimal? Price,
    bool? MemberFree,
    int? SortOrder,
    string? Status,
    DateTime? PublishedAt);

public sealed record ClassroomTopicUpsertRequest(
    string Title,
    string? Subtitle,
    string? CoverUrl,
    string? Description,
    List<string>? CategoryIds,
    List<string>? Tags,
    bool? IsFree,
    decimal? Price,
    bool? MemberFree,
    bool? IsRecommended,
    bool? IsHot,
    int? SortOrder,
    string? Status);

public sealed record ClassroomTopicContentRequest(string ContentId, int? SortOrder, bool? IsTrial);
public sealed record ClassroomTopicCatalogRequest(List<ClassroomTopicContentRequest>? Items);
public sealed record ClassroomToggleStatusRequest(string Status);
public sealed record ClassroomFlagRequest(bool Value);
public sealed record ClassroomCategorySortRequest(string CategoryId, int SortOrder);
public sealed record ClassroomCategorySettingsRequest(List<ClassroomCategorySortRequest>? Items);
public sealed record ClassroomPlayRequest(string? MemberId, string? TopicId, decimal? ProgressPercent, int? VideoPositionSeconds, bool? IsFinished);
public sealed record ClassroomFavoriteRequest(string? MemberId);
public sealed record ClassroomPurchaseRequest(string MemberId, string PurchaseType, string? ContentId, string? TopicId);
public sealed record ClassroomCommentCreateRequest(string MemberId, string ContentId, string Content);
public sealed record ClassroomCommentVisibilityRequest(bool IsVisible);
public sealed record ClassroomConversionEventRequest(string? MemberId, string EventType, string? ContentId, string? TopicId, string? TargetId);
public sealed record ClassroomPurchaseStatusRequest(string PaymentStatus, string? PaymentNo);
public sealed record ClassroomMarketingActivityRequest(
    string Name,
    string ActivityType,
    string TargetType,
    string? TargetId,
    string? CouponCode,
    decimal? DiscountAmount,
    decimal? DiscountPercent,
    int? PreviewVideoSeconds,
    int? PreviewArticleBlocks,
    int? TriggerSeconds,
    string? PopupTitle,
    string? PopupCopy,
    string? RecommendedSolutionId,
    int? SortOrder,
    string? Status,
    DateTime? StartsAt,
    DateTime? EndsAt);

public sealed record ClassroomPurchaseOrderSnapshot(
    string Id,
    string TenantId,
    string MemberId,
    string PurchaseType,
    string OrderType,
    string ContentId,
    string TopicId,
    string Title,
    decimal OriginalAmount,
    decimal PayAmount,
    string PaymentStatus,
    string PaymentNo,
    DateTime? PaidAt,
    string PaymentChannel,
    string WechatOutTradeNo,
    string WechatPrepayId,
    string WechatTransactionId,
    string WechatPayStatus,
    DateTime? WechatPaidAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);
