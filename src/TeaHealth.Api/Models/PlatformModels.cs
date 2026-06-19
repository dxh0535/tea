using System.Text.Json.Serialization;

namespace TeaHealth.Api.Models;

public sealed class PlatformState
{
    public MetaState Meta { get; set; } = new();
    public List<Member> Members { get; set; } = [];
    public List<MembershipLevel> MembershipLevels { get; set; } = [];
    public List<Consultant> Consultants { get; set; } = [];
    public List<AdminUser> Admins { get; set; } = [];
    public List<HomeCategorySection> HomeCategorySections { get; set; } = [];
    public List<SyndromeCategory> Categories { get; set; } = [];
    public List<Product> Products { get; set; } = [];
    public List<ConsultationSession> Sessions { get; set; } = [];
    public List<DiagnosisRecord> DiagnosisRecords { get; set; } = [];
    public List<TherapyPlan> TherapyPlans { get; set; } = [];
    public List<PaymentOrder> PaymentOrders { get; set; } = [];
    public List<FulfillmentOrder> FulfillmentOrders { get; set; } = [];
    public MemberHomeSettings MemberHomeSettings { get; set; } = new();
    public ConsultationSettings ConsultationSettings { get; set; } = new();
    public PaymentSettings PaymentSettings { get; set; } = new();
    public TreatmentCycleSettings TreatmentCycleSettings { get; set; } = new();
    public List<TreatmentCycleOption> TreatmentCycleOptions { get; set; } = [];
    public List<ConstitutionType> ConstitutionTypes { get; set; } = [];
    public List<SyndromeChildConstitutionPlan> SyndromeChildConstitutionPlans { get; set; } = [];
    public MallBulkDiscountSettings MallBulkDiscountSettings { get; set; } = new();
    public List<MallBulkDiscountOption> MallBulkDiscountOptions { get; set; } = [];
    public TeaAddonGiftSettings TeaAddonGiftSettings { get; set; } = new();
    public List<TeaTreatmentSolution> TeaTreatmentSolutions { get; set; } = [];
    public List<WellnessClassArticle> WellnessClassArticles { get; set; } = [];
    public PromotionSettings PromotionSettings { get; set; } = new();
    public List<PromotionApplication> PromotionApplications { get; set; } = [];
    public List<CommissionRecord> CommissionRecords { get; set; } = [];
    public List<PointRecord> PointRecords { get; set; } = [];
    public List<CommissionSettlement> CommissionSettlements { get; set; } = [];
    public List<WalletAccount> WalletAccounts { get; set; } = [];
    public List<WalletTransaction> WalletTransactions { get; set; } = [];
    public List<WalletTransferRecord> WalletTransferRecords { get; set; } = [];
    public List<ProductMedia> ProductMedia { get; set; } = [];
    public List<MediaAsset> MediaAssets { get; set; } = [];
    public List<TherapyDiaryPost> TherapyDiaryPosts { get; set; } = [];
    public List<TherapyDiaryAttachment> TherapyDiaryAttachments { get; set; } = [];
    public List<TherapyDiaryComment> TherapyDiaryComments { get; set; } = [];
    public List<SignalMessage> SignalMessages { get; set; } = [];
    public List<ActionLog> ActionLogs { get; set; } = [];
    public List<SearchHotKeyword> SearchHotKeywords { get; set; } = [];
    public List<CustomerFeedback> CustomerFeedbacks { get; set; } = [];
    public List<CustomerFeedbackMedia> CustomerFeedbackMedia { get; set; } = [];
    public List<FoodMedicineMaterial> FoodMedicineMaterials { get; set; } = [];
    public List<FoodMedicineMaterialTag> FoodMedicineMaterialTags { get; set; } = [];
    public List<RegionProvince> RegionProvinces { get; set; } = [];
    public List<RegionCity> RegionCities { get; set; } = [];
    public List<RegionDistrict> RegionDistricts { get; set; } = [];
}

public sealed class MetaState
{
    public Dictionary<string, int> NextIds { get; set; } = new()
    {
        ["member"] = 1,
        ["session"] = 1,
        ["diagnosis"] = 1,
        ["plan"] = 1,
        ["payment"] = 1,
        ["fulfillment"] = 1,
        ["media"] = 1,
        ["signal"] = 1,
        ["promotionApplication"] = 1,
        ["commission"] = 1,
        ["point"] = 1,
        ["commissionSettlement"] = 1,
        ["walletAccount"] = 1,
        ["walletTransaction"] = 1,
        ["walletTransfer"] = 1,
        ["product"] = 1,
        ["productMedia"] = 1,
        ["commonSymptom"] = 1,
        ["searchHotKeyword"] = 1,
        ["customerFeedback"] = 1,
        ["customerFeedbackMedia"] = 1,
        ["productIngredient"] = 1,
        ["teaTreatmentSolution"] = 1,
        ["wellnessClassArticle"] = 1,
        ["treatmentCycleOption"] = 1,
        ["mallBulkDiscountOption"] = 1,
        ["therapyDiaryPost"] = 1,
        ["therapyDiaryAttachment"] = 1,
        ["therapyDiaryComment"] = 1
    };
}

public sealed class Member
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    [JsonIgnore]
    public string Password { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Birthday { get; set; } = "";
    public string LevelKey { get; set; } = "standard";
    public string PromotionRole { get; set; } = "normal_user";
    public string PromotionStatus { get; set; } = "inactive";
    public string ProvinceCode { get; set; } = "";
    public string ProvinceName { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string CityName { get; set; } = "";
    public string DistrictCode { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public string AddressDetail { get; set; } = "";
    public string InviteCode { get; set; } = "";
    public string ReferrerMemberId { get; set; } = "";
    public string CityAgentMemberId { get; set; } = "";
    public string WechatOpenId { get; set; } = "";
    public string WechatUnionId { get; set; } = "";
    public string WechatNickname { get; set; } = "";
    public string WechatAvatarUrl { get; set; } = "";
    public DateTime? WechatBoundAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Role { get; set; } = "member";
}

public sealed class RegionProvince
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class RegionCity
{
    public string Code { get; set; } = "";
    public string ProvinceCode { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class RegionDistrict
{
    public string Code { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class MembershipLevel
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Benefits { get; set; } = "";
    public int SortOrder { get; set; }
    public List<MemberCategoryDiscount> Discounts { get; set; } = [];
}

public sealed class MemberCategoryDiscount
{
    public string CategoryKey { get; set; } = "";
    public string CategoryLabel { get; set; } = "";
    public decimal DiscountRate { get; set; } = 100m;
}

public sealed class Consultant
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Account { get; set; } = "";
    [JsonIgnore]
    public string Password { get; set; } = "";
    public string Role { get; set; } = "consultant";
    public string Status { get; set; } = "available";
}

public sealed class AdminUser
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Account { get; set; } = "";
    [JsonIgnore]
    public string Password { get; set; } = "";
    public string Role { get; set; } = "admin";
}

public sealed class SyndromeCategory
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string LogoImageUrl { get; set; } = "";
    public string HomeGroup { get; set; } = "common_disease";
    public string HomeSectionId { get; set; } = "home-section-common";
    public bool FunctionDescriptionEnabled { get; set; }
    public string FunctionDescriptionHtml { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; }
    public List<SyndromeChildCategory> Children { get; set; } = [];
}

public sealed class HomeCategorySection
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string MoreLabel { get; set; } = "查看更多";
    public string RouteType { get; set; } = "search";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class SyndromeChildCategory
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string LogoImageUrl { get; set; } = "";
    public string TongueImageUrl { get; set; } = "";
    public string TongueDescription { get; set; } = "";
    public bool TongueImageIsUniqueDiagnosis { get; set; }
    public int SortOrder { get; set; }
    public bool Active { get; set; }
    public List<CommonSymptom> CommonSymptoms { get; set; } = [];
    public List<ExtraSymptom> ExtraSymptoms { get; set; } = [];
    public List<TeaTreatmentSolution> TeaSolutions { get; set; } = [];
}

public sealed class CommonSymptom
{
    public string Id { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    public string Remark { get; set; } = "";
    public bool IsUniqueDiagnosis { get; set; }
}

public sealed class ExtraSymptom
{
    public string Id { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    public string Remark { get; set; } = "";
}

public sealed class TeaTreatmentSolution
{
    public string Id { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Days { get; set; }
    public decimal Price { get; set; }
    public List<string> Tags { get; set; } = [];
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class ConstitutionType
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string NickName { get; set; } = "";
    public string CoreFeatures { get; set; } = "";
    public string ExternalSigns { get; set; } = "";
    public string CommonProblems { get; set; } = "";
    public string UserFriendlySummary { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class SyndromeChildConstitutionPlan
{
    public string Id { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string ConstitutionTypeId { get; set; } = "";
    public string ConstitutionPatternName { get; set; } = "";
    public string MainFeatures { get; set; } = "";
    public string TeaTherapyPrinciple { get; set; } = "";
    public string? TeaTreatmentSolutionId { get; set; }
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class WellnessClassArticle
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public string CoverImageUrl { get; set; } = "";
    public string VideoUrl { get; set; } = "";
    public string ContentHtml { get; set; } = "";
    public string PrimaryCategoryId { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public List<string> RelatedSolutionIds { get; set; } = [];
    public string AuthorName { get; set; } = "";
    public int VideoDurationSeconds { get; set; }
    public int ViewCount { get; set; }
    public List<string> Tags { get; set; } = [];
    public int SortOrder { get; set; }
    public bool Featured { get; set; }
    public bool BannerFeatured { get; set; }
    public bool Active { get; set; } = true;
    public DateTime PublishedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class Product
{
    public string Id { get; set; } = "";
    public string Sku { get; set; } = "";
    public string ProductNumber { get; set; } = "";
    public string Name { get; set; } = "";
    public string Line { get; set; } = "";
    public decimal Price { get; set; }
    public int BaseSalesCount { get; set; }
    public int SortOrder { get; set; }
    public string PrimaryCategoryId { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public List<string> ExtraSymptomIds { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    [JsonIgnore]
    public List<ProductFoodMedicineIngredient> Ingredients { get; set; } = [];
    public string SuitableFor { get; set; } = "";
    public string Contraindications { get; set; } = "";
    public bool HomeRecommended { get; set; }
    public int HomeRecommendSortOrder { get; set; }
    public string HomeRecommendBadge { get; set; } = "";
    public string HomeRecommendText { get; set; } = "";
    public bool TeaAddonGiftEnabled { get; set; }
    public bool Active { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ProductFoodMedicineIngredient
{
    public string Id { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string MaterialId { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string MaterialCategory { get; set; } = "";
    public string MaterialOfficialSourceBatch { get; set; } = "";
    public decimal AmountGrams { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ConsultationSession
{
    public string Id { get; set; } = "";
    public string SessionNo { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string? ConsultantId { get; set; }
    public string ServiceMode { get; set; } = "live_video";
    public string IntakeNotes { get; set; } = "";
    public string Status { get; set; } = "queued";
    public DateTime QueuedAt { get; set; }
    public DateTime? LastMemberHeartbeatAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public int WaitDurationSeconds { get; set; }
    public int CallDurationSeconds { get; set; }
    public string RecordingStatus { get; set; } = "idle";
    public string? PlanId { get; set; }
    public string? PaymentId { get; set; }
    public string? FulfillmentId { get; set; }
}

public sealed class ExpiredQueuedSessionInfo
{
    public string SessionId { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string ServiceMode { get; set; } = "";
}

public sealed class RtcOptions
{
    public List<string> StunServers { get; set; } = [];
    public List<RtcTurnServerOptions> TurnServers { get; set; } = [];
    public List<RtcIceServerOptions> IceServers { get; set; } = [];
    public int IceCandidatePoolSize { get; set; } = 4;
    public bool LanOptimized { get; set; } = true;
}

public sealed class RtcIceServerOptions
{
    public string Urls { get; set; } = "";
    public string? Username { get; set; }
    public string? Credential { get; set; }
}

public sealed class RtcTurnServerOptions
{
    public string Urls { get; set; } = "";
    public string? Username { get; set; }
    public string? Credential { get; set; }
}

public sealed class DiagnosisRecord
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string PrimaryCategoryId { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string ExtraSymptoms { get; set; } = "";
    public string OtherIssues { get; set; } = "";
    public string ConsultantNotes { get; set; } = "";
    public List<SubmittedSymptomRecord> SubmittedSymptoms { get; set; } = [];
    public DateTime UpdatedAt { get; set; }
}

public sealed class SubmittedSymptomRecord
{
    public string Id { get; set; } = "";
    public string PrimaryCategoryId { get; set; } = "";
    public string PrimaryName { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public string SecondaryName { get; set; } = "";
    public List<string> Symptoms { get; set; } = [];
    public string SubmittedAt { get; set; } = "";
}

public sealed class PlanItem
{
    public string ProductId { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Line { get; set; } = "";
    public string ProductRole { get; set; } = "primary";
    public decimal OriginalUnitPrice { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountRate { get; set; } = 100m;
    public int PackageSize { get; set; } = 1;
    public int PackageCount { get; set; } = 1;
    public decimal BulkDiscountRate { get; set; } = 100m;
    public int Quantity { get; set; }
    public int Days { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal Subtotal { get; set; }
}

public sealed class TherapyPlan
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public List<PlanItem> PlanItems { get; set; } = [];
    public decimal DailyPrice { get; set; }
    public int Days { get; set; }
    public decimal TotalPrice { get; set; }
    public string Precautions { get; set; } = "";
    public DateTime PaymentDeadline { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public sealed class PaymentOrder
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string PlanId { get; set; } = "";
    public decimal PayableAmount { get; set; }
    public decimal Amount { get; set; }
    public decimal AdjustmentAmount { get; set; }
    public decimal OriginalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public string MemberLevelKey { get; set; } = "standard";
    public string MemberLevelLabel { get; set; } = "";
    public string MemberPromotionRole { get; set; } = "normal_user";
    public string MemberPromotionRoleLabel { get; set; } = "普通用户";
    public string ProvinceCode { get; set; } = "";
    public string ProvinceName { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string CityName { get; set; } = "";
    public string DistrictCode { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public string ReferrerMemberId { get; set; } = "";
    public string CityAgentMemberId { get; set; } = "";
    public decimal LevelOneCommissionAmount { get; set; }
    public decimal LevelTwoCommissionAmount { get; set; }
    public int PointsReward { get; set; }
    public string PromotionSettlementStatus { get; set; } = "none";
    public decimal WalletUsedAmount { get; set; }
    public decimal ExternalPayAmount { get; set; }
    public bool WalletPaymentSelected { get; set; }
    public string PaymentChannel { get; set; } = "";
    public string WechatOutTradeNo { get; set; } = "";
    public string WechatPrepayId { get; set; } = "";
    public string WechatTransactionId { get; set; } = "";
    public string WechatPayStatus { get; set; } = "";
    public DateTime? WechatPaidAt { get; set; }
    public string RefundReason { get; set; } = "";
    public string Status { get; set; } = "pending";
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}

public sealed class FulfillmentOrder
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string PaymentId { get; set; } = "";
    public string MemberId { get; set; } = "";
    public decimal PayableAmount { get; set; }
    public decimal ActualAmount { get; set; }
    public decimal AdjustmentAmount { get; set; }
    public decimal OriginalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public string MemberLevelKey { get; set; } = "standard";
    public string MemberLevelLabel { get; set; } = "";
    public string MemberPromotionRole { get; set; } = "normal_user";
    public string MemberPromotionRoleLabel { get; set; } = "普通用户";
    public string ProvinceCode { get; set; } = "";
    public string ProvinceName { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string CityName { get; set; } = "";
    public string DistrictCode { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public string ReferrerMemberId { get; set; } = "";
    public string CityAgentMemberId { get; set; } = "";
    public decimal LevelOneCommissionAmount { get; set; }
    public decimal LevelTwoCommissionAmount { get; set; }
    public int PointsReward { get; set; }
    public string PromotionSettlementStatus { get; set; } = "none";
    public decimal WalletUsedAmount { get; set; }
    public decimal ExternalPayAmount { get; set; }
    public bool WalletPaymentSelected { get; set; }
    public string PaymentChannel { get; set; } = "";
    public string WechatOutTradeNo { get; set; } = "";
    public string WechatPrepayId { get; set; } = "";
    public string WechatTransactionId { get; set; } = "";
    public string WechatPayStatus { get; set; } = "";
    public DateTime? WechatPaidAt { get; set; }
    public string RefundReason { get; set; } = "";
    public string Status { get; set; } = "paid_pending_ship";
    public string Carrier { get; set; } = "";
    public string TrackingNo { get; set; } = "";
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class PromotionSettings
{
    public decimal PromoterCommissionRate { get; set; } = 12m;
    public decimal CityAgentCommissionRate { get; set; } = 5m;
    public int InvitePointsReward { get; set; } = 50;
    public int SettlementDelayDays { get; set; } = 0;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ConsultationSettings
{
    public bool LiveVideoEnabled { get; set; } = true;
    public string OnlineChatWelcomeMessage { get; set; } = "您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class PaymentSettings
{
    public bool WalletPaymentEnabled { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class TreatmentCycleSettings
{
    public int DefaultDays { get; set; } = 20;
    public string PromptText { get; set; } = "客服将根据您的情况给您联系，调整调理周期。";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class TreatmentCycleOption
{
    public string Id { get; set; } = "";
    public int Days { get; set; }
    public string Label { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class MallBulkDiscountSettings
{
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class MallBulkDiscountOption
{
    public string Id { get; set; } = "";
    public int PackageSize { get; set; } = 1;
    public string Label { get; set; } = "";
    public decimal DiscountRate { get; set; } = 100m;
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public bool Recommended { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class TeaAddonGiftSettings
{
    public bool GlobalFreeEnabled { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class MemberHomeSettings
{
    public string BackgroundImageUrl { get; set; } = "/assets/member-home-bg.svg";
    public string BrandLogoImageUrl { get; set; } = "";
    public string BrandName { get; set; } = "一方食养馆";
    public string BrandDescription { get; set; } = "一人一方 · 药膳食养会员制";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class SearchHotKeyword
{
    public string Id { get; set; } = "";
    public string Keyword { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class FoodMedicineMaterial
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string AliasNames { get; set; } = "";
    public string OfficialSourceBatch { get; set; } = "";
    public string Category { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string NatureFlavor { get; set; } = "";
    public string TraditionalDirection { get; set; } = "";
    public string PlainEffectSummary { get; set; } = "";
    public string SuitableFor { get; set; } = "";
    public string UsageSuggestion { get; set; } = "";
    public string Cautions { get; set; } = "";
    public string NotForMedicalClaim { get; set; } = "本信息仅作食疗科普，不替代诊疗建议";
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class FoodMedicineMaterialTag
{
    public string MaterialId { get; set; } = "";
    public string Tag { get; set; } = "";
}

public sealed class CustomerFeedback
{
    public string Id { get; set; } = "";
    public string PrimaryCategoryId { get; set; } = "";
    public string SecondaryCategoryId { get; set; } = "";
    public List<string> CommonSymptomIds { get; set; } = [];
    public List<string> ExtraSymptomIds { get; set; } = [];
    public string AnonymousName { get; set; } = "";
    public string AgeRange { get; set; } = "";
    public string DirectionText { get; set; } = "";
    public string CycleText { get; set; } = "";
    public DateTime? StartTreatmentAt { get; set; }
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Content { get; set; } = "";
    public string EffectTags { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Featured { get; set; } = true;
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class CustomerFeedbackMedia
{
    public string Id { get; set; } = "";
    public string FeedbackId { get; set; } = "";
    public string MediaType { get; set; } = "image";
    public string MediaStage { get; set; } = "before";
    public string StorageUrl { get; set; } = "";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class PromotionApplication
{
    public string Id { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string ApplicationType { get; set; } = "";
    public string ProvinceCode { get; set; } = "";
    public string ProvinceName { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string CityName { get; set; } = "";
    public string DistrictCode { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string ReviewedBy { get; set; } = "";
    public string ReviewNote { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class CommissionRecord
{
    public string Id { get; set; } = "";
    public string PaymentId { get; set; } = "";
    public string FulfillmentId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string SourceMemberId { get; set; } = "";
    public string BeneficiaryMemberId { get; set; } = "";
    public int Level { get; set; }
    public string BeneficiaryRole { get; set; } = "";
    public string ProvinceCode { get; set; } = "";
    public string ProvinceName { get; set; } = "";
    public string CityCode { get; set; } = "";
    public string CityName { get; set; } = "";
    public string DistrictCode { get; set; } = "";
    public string DistrictName { get; set; } = "";
    public decimal Amount { get; set; }
    public string Status { get; set; } = "frozen";
    public DateTime CreatedAt { get; set; }
    public DateTime? AvailableAt { get; set; }
    public DateTime? SettledAt { get; set; }
    public string SettlementId { get; set; } = "";
}

public sealed class PointRecord
{
    public string Id { get; set; } = "";
    public string PaymentId { get; set; } = "";
    public string SourceMemberId { get; set; } = "";
    public string BeneficiaryMemberId { get; set; } = "";
    public int Points { get; set; }
    public string Status { get; set; } = "frozen";
    public DateTime CreatedAt { get; set; }
    public DateTime? AvailableAt { get; set; }
}

public sealed class CommissionSettlement
{
    public string Id { get; set; } = "";
    public string BeneficiaryMemberId { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = "completed";
    public bool TransferredToWallet { get; set; }
    public DateTime? WalletTransferredAt { get; set; }
    public string WalletTransferRecordId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public sealed class WalletAccount
{
    public string Id { get; set; } = "";
    public string MemberId { get; set; } = "";
    public decimal AvailableBalance { get; set; }
    public decimal TotalInAmount { get; set; }
    public decimal TotalOutAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class WalletTransaction
{
    public string Id { get; set; } = "";
    public string WalletAccountId { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string Type { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Direction { get; set; } = "";
    public string ReferenceType { get; set; } = "";
    public string ReferenceId { get; set; } = "";
    public string Remark { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public sealed class WalletTransferRecord
{
    public string Id { get; set; } = "";
    public string SettlementId { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string WalletAccountId { get; set; } = "";
    public string WalletTransactionId { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ProductMedia
{
    public string Id { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string StorageUrl { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaAsset
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string Type { get; set; } = "";
    public string StorageUrl { get; set; } = "";
    public DateTime CapturedAt { get; set; }
    public string OperatorId { get; set; } = "";
}

public sealed class TherapyDiaryPost
{
    public string Id { get; set; } = "";
    public string MemberId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string ContentText { get; set; } = "";
    public string Visibility { get; set; } = "member_consultant";
    public string Status { get; set; } = "published";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public sealed class TherapyDiaryAttachment
{
    public string Id { get; set; } = "";
    public string PostId { get; set; } = "";
    public string Type { get; set; } = "";
    public string StorageUrl { get; set; } = "";
    public int SortOrder { get; set; }
    public int? DurationSeconds { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class TherapyDiaryComment
{
    public string Id { get; set; } = "";
    public string PostId { get; set; } = "";
    public string AuthorRole { get; set; } = "";
    public string AuthorId { get; set; } = "";
    public string ContentText { get; set; } = "";
    public string Status { get; set; } = "published";
    public DateTime CreatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public sealed class SignalMessage
{
    public string Id { get; set; } = "";
    public int Seq { get; set; }
    public string SessionId { get; set; } = "";
    public string FromRole { get; set; } = "";
    public string ToRole { get; set; } = "";
    public string Type { get; set; } = "";
    public Dictionary<string, object?> Payload { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

public sealed class SessionChatMessage
{
    public string Id { get; set; } = "";
    public int Seq { get; set; }
    public string SessionId { get; set; } = "";
    public string SenderRole { get; set; } = "";
    public string SenderId { get; set; } = "";
    public string MessageType { get; set; } = "text";
    public string TextContent { get; set; } = "";
    public string PlanId { get; set; } = "";
    public string PaymentId { get; set; } = "";
    public string Status { get; set; } = "sent";
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public List<SessionChatAttachment> Attachments { get; set; } = [];
}

public sealed class SessionChatAttachment
{
    public string Id { get; set; } = "";
    public string MessageId { get; set; } = "";
    public string Type { get; set; } = "";
    public string StorageUrl { get; set; } = "";
    public string ThumbnailUrl { get; set; } = "";
    public int? DurationSeconds { get; set; }
    public long? FileSizeBytes { get; set; }
    public int SortOrder { get; set; }
}

public sealed class ActionLog
{
    public string Id { get; set; } = "";
    public string Action { get; set; } = "";
    public Dictionary<string, string> Payload { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

public sealed class SessionBundle
{
    public ConsultationSession Session { get; set; } = new();
    public Member? Member { get; set; }
    public Consultant? Consultant { get; set; }
    public DiagnosisRecord? Diagnosis { get; set; }
    public TherapyPlan? Plan { get; set; }
    public PaymentOrder? Payment { get; set; }
    public FulfillmentOrder? Fulfillment { get; set; }
    public List<MediaAsset> MediaAssets { get; set; } = [];
}

public sealed record MemberRegisterRequest(
    string Name,
    string Phone,
    string Password,
    string? Gender,
    string? Birthday,
    string? InviteCode,
    string? ProvinceCode,
    string? CityCode,
    string? DistrictCode);
public sealed record LoginRequest(string Role, string? Phone, string? Password, string? Account);
public sealed record UpdateMemberLevelRequest(string LevelKey, string? Remark, string? OperatorName, string? OperatorId);
public sealed record MemberCategoryDiscountRequest(string CategoryKey, string? CategoryLabel, decimal DiscountRate);
public sealed record MembershipLevelRequest(string Key, string Label, string? Benefits, int? SortOrder, List<MemberCategoryDiscountRequest>? Discounts);
public sealed record SaveMembershipLevelsRequest(List<MembershipLevelRequest> Levels);
public sealed record AcceptRequest(string ConsultantId);
public sealed record SubmittedSymptomRecordRequest(
    string Id,
    string PrimaryCategoryId,
    string? PrimaryName,
    string SecondaryCategoryId,
    string? SecondaryName,
    List<string>? Symptoms,
    string? SubmittedAt);
public sealed record DiagnosisRequest(
    string PrimaryCategoryId,
    string SecondaryCategoryId,
    string? ExtraSymptoms,
    string? OtherIssues,
    string? ConsultantNotes,
    List<SubmittedSymptomRecordRequest>? SubmittedSymptoms);
public sealed record PlanLineRequest(string ProductId, int Quantity, int? Days);
public sealed record PlanRequest(List<PlanLineRequest> PlanItems, int Days, decimal? ActualTotalPrice, string? Precautions, DateTime? PaymentDeadline);
public sealed record MemberOnlyRequest(string MemberId);
public sealed record ShipmentRequest(string? Carrier, string? TrackingNo);
public sealed record MediaRequest(string Type, string DataUrl, string? OperatorId);
public sealed record ExternalMediaRequest(string Type, string StorageUrl, string? OperatorId);
public sealed record UploadSessionAssetRequest(string Kind, string DataUrl);
public sealed record UploadedSessionRequest(string MemberId, string? TextDescription, List<UploadSessionAssetRequest>? Assets);
public sealed record TherapyDiaryAttachmentRequest(string Type, string DataUrl, int? DurationSeconds);
public sealed record TherapyDiaryPostRequest(string MemberId, string SessionId, string? ContentText, List<TherapyDiaryAttachmentRequest>? Attachments);
public sealed record TherapyDiaryCommentRequest(string AuthorRole, string AuthorId, string ContentText);
public sealed record SignalDispatchRequest(string FromRole, string ToRole, string Type, Dictionary<string, object?>? Payload);
public sealed record ChatAttachmentRequest(
    string Type,
    string StorageUrl,
    string? ThumbnailUrl,
    int? DurationSeconds,
    long? FileSizeBytes,
    int? SortOrder);
public sealed record ChatMessageCreateRequest(
    string SenderRole,
    string SenderId,
    string MessageType,
    string? TextContent,
    List<ChatAttachmentRequest>? Attachments,
    string? PlanId,
    string? PaymentId);
public sealed record ChatReadRequest(string ReaderRole, string ReaderId);
public sealed record PrimaryCategoryUpsertRequest(
    string Name,
    int? SortOrder,
    string? Description,
    string? LogoImageUrl,
    string? HomeGroup,
    string? HomeSectionId,
    bool? Active,
    bool? FunctionDescriptionEnabled,
    string? FunctionDescriptionHtml);
public sealed record TogglePrimaryCategoryRequest(bool Active);
public sealed record SecondaryCategoryUpsertRequest(
    string PrimaryCategoryId,
    string Name,
    int? SortOrder,
    string? Description,
    string? LogoImageUrl,
    string? TongueImageUrl,
    string? TongueDescription,
    bool? TongueImageIsUniqueDiagnosis,
    bool? Active);
public sealed record ToggleSecondaryCategoryRequest(bool Active);
public sealed record CommonSymptomUpsertRequest(string SecondaryCategoryId, string Name, int? SortOrder, string? Remark, bool? IsUniqueDiagnosis, bool? Active);
public sealed record ToggleCommonSymptomRequest(bool Active);
public sealed record ExtraSymptomUpsertRequest(string SecondaryCategoryId, string Name, int? SortOrder, string? Remark, bool? Active);
public sealed record ToggleExtraSymptomRequest(bool Active);
public sealed record TeaTreatmentSolutionUpsertRequest(
    string ProductId,
    string? ImageUrl,
    string Name,
    string? Description,
    int? Days,
    decimal? Price,
    List<string>? Tags,
    int? SortOrder,
    bool? Active);
public sealed record ToggleTeaTreatmentSolutionRequest(bool Active);
public sealed record WellnessClassArticleUpsertRequest(
    string Title,
    string? Summary,
    string? CoverImageUrl,
    string? VideoUrl,
    string? ContentHtml,
    string PrimaryCategoryId,
    string? SecondaryCategoryId,
    List<string>? RelatedSolutionIds,
    string? AuthorName,
    int? VideoDurationSeconds,
    List<string>? Tags,
    int? SortOrder,
    bool? Featured,
    bool? BannerFeatured,
    bool? Active,
    DateTime? PublishedAt);
public sealed record ToggleWellnessClassArticleRequest(bool Active);
public sealed record ProductUpsertRequest(
    string Sku,
    string Name,
    string Line,
    decimal Price,
    int? BaseSalesCount,
    string PrimaryCategoryId,
    string SecondaryCategoryId,
    List<string>? ExtraSymptomIds,
    List<string>? Tags,
    string? SuitableFor,
    string? Contraindications,
    int? SortOrder,
    bool? Active,
    bool? HomeRecommended,
    int? HomeRecommendSortOrder,
    string? HomeRecommendBadge,
    string? HomeRecommendText,
    bool? TeaAddonGiftEnabled,
    List<ProductFoodMedicineIngredientRequest>? Ingredients);
public sealed record ProductFoodMedicineIngredientRequest(string MaterialId, decimal? AmountGrams, int? SortOrder);
public sealed record ToggleProductRequest(bool Active);
public sealed record ProductOrderLineRequest(string ProductId, int Quantity, int? Days, int? PackageSize);
public sealed record ProductOrderCreateRequest(string MemberId, List<ProductOrderLineRequest>? Items, bool UseWalletBalance, string? Remark, string? TeaSolutionId);
public sealed record ProductMediaUploadRequest(string MediaType, string DataUrl);
public sealed record SortProductMediaRequest(List<string>? MediaIds);
public sealed record PromotionApplicationRequest(string MemberId, string? CityName, string? Reason, string? ProvinceCode, string? CityCode, string? DistrictCode);
public sealed record ReviewPromotionApplicationRequest(string Status, string? ReviewNote);
public sealed record UpdatePromotionBindingRequest(
    string? ReferrerMemberId,
    string? CityAgentMemberId,
    string? CityName,
    string? Remark,
    string? OperatorName,
    string? OperatorId,
    string? ProvinceCode,
    string? CityCode,
    string? DistrictCode);
public sealed record PromotionSettingsRequest(decimal? PromoterCommissionRate, decimal? CityAgentCommissionRate, int? InvitePointsReward, int? SettlementDelayDays);
public sealed record ConsultationSettingsRequest(bool LiveVideoEnabled, string? OnlineChatWelcomeMessage);
public sealed record PaymentSettingsRequest(bool WalletPaymentEnabled);
public sealed record TreatmentCycleOptionRequest(string? Id, int? Days, string? Label, int? SortOrder, bool? Active);
public sealed record TreatmentCycleSettingsRequest(int? DefaultDays, string? PromptText, List<TreatmentCycleOptionRequest>? Options);
public sealed record MallBulkDiscountOptionRequest(string? Id, int? PackageSize, string? Label, decimal? DiscountRate, int? SortOrder, bool? Active, bool? Recommended);
public sealed record MallBulkDiscountSettingsRequest(List<MallBulkDiscountOptionRequest>? Options);
public sealed record TeaAddonGiftSettingsRequest(bool GlobalFreeEnabled);
public sealed record ToggleFoodMedicineMaterialRequest(bool Active);
public sealed record FoodMedicineMaterialUpdateRequest(
    string? Name,
    string? ImageUrl,
    string? AliasNames,
    string? OfficialSourceBatch,
    string? Category,
    string? NatureFlavor,
    string? TraditionalDirection,
    string? PlainEffectSummary,
    string? SuitableFor,
    string? UsageSuggestion,
    string? Cautions,
    string? NotForMedicalClaim,
    int? SortOrder,
    bool? Active,
    List<string>? Tags);
public sealed record MemberHomeSettingsRequest(
    string? BackgroundImageUrl,
    string? BrandLogoImageUrl,
    string? BrandName,
    string? BrandDescription);
public sealed record RegionResponseDto(string Code, string Name, string? ParentCode, int SortOrder, bool Active);
public sealed record MemberRegionUpdateDto(string? ProvinceCode, string? CityCode, string? DistrictCode, string? AddressDetail);
public sealed record PromotionApplicationRegionDto(string? ProvinceCode, string? CityCode, string? DistrictCode);
public sealed record SearchHotKeywordRequest(string? Id, string Keyword, int? SortOrder, bool? Active);
public sealed record SaveSearchHotKeywordsRequest(List<SearchHotKeywordRequest>? Keywords);
public sealed record CustomerFeedbackUpsertRequest(
    string PrimaryCategoryId,
    string SecondaryCategoryId,
    List<string>? CommonSymptomIds,
    List<string>? ExtraSymptomIds,
    string AnonymousName,
    string? AgeRange,
    string? DirectionText,
    string? CycleText,
    DateTime? StartTreatmentAt,
    string Title,
    string? Summary,
    string? Content,
    string? EffectTags,
    List<CustomerFeedbackMediaRequest>? Media,
    int? SortOrder,
    bool? Featured,
    bool? Active);
public sealed record CustomerFeedbackMediaRequest(string? Id, string MediaType, string StorageUrl, int? SortOrder, string? MediaStage);
public sealed record CustomerFeedbackMediaUploadRequest(string MediaType, string DataUrl, string? MediaStage);
public sealed record ToggleCustomerFeedbackRequest(bool Active);
public sealed record SettleCommissionRequest(string BeneficiaryMemberId);
public sealed record WalletTransferCreateDto(string MemberId, string SettlementId);
public sealed record AdminWalletRechargeCreateDto(string MemberId, decimal Amount, string? Remark, string? OperatorName, string? OperatorId);
public sealed record WalletPaymentRequestDto(string MemberId, bool UseWalletBalance);
public sealed record RefundPaymentRequestDto(string? Reason);
public sealed record WechatJsapiPaymentRequestDto(string MemberId, bool UseWalletBalance, string? ReturnUrl);

public sealed class WechatOAuthState
{
    public string MemberId { get; set; } = "";
    public string ReturnUrl { get; set; } = "";
    public long CreatedAtUnixSeconds { get; set; }
}

public sealed class WechatUserProfile
{
    public string OpenId { get; set; } = "";
    public string UnionId { get; set; } = "";
    public string Nickname { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
}
