using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class TeaService(
    StateStore store,
    QiniuStorageService qiniuStorage,
    RealtimeNotifier realtimeNotifier,
    IOptions<MemberHomeOptions> memberHomeOptions,
    IOptions<PublicEndpointsOptions> publicEndpointsOptions,
    IOptions<SessionPresenceOptions> sessionPresenceOptions,
    ILogger<TeaService> logger)
{
    private const int DefaultSearchTeaDrinkDays = 20;
    private const string DefaultTreatmentCyclePromptText = "客服将根据您的情况给您联系，调整调理周期。";
    private const string OnlineChatAutoReplySenderId = "online-chat-auto-reply";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<object> GetBootstrapAsync()
    {
        var state = await store.LoadAsync();
        return new
        {
            Consultants = state.Consultants.Select(item => new { item.Id, item.Name, item.Account, item.Status }),
            Categories = state.Categories.Select(CloneCategoryWithDefaultLogo).ToList(),
            HomeCategorySections = BuildHomeCategorySectionsResponse(state),
            ProductStats = state.Products.GroupBy(item => item.Line).ToDictionary(group => group.Key, group => group.Count()),
            MembershipLevels = state.MembershipLevels,
            AdminAccount = new { Account = "admin" },
            MemberHome = new
            {
                HideUnpaidPlanAfterHours = memberHomeOptions.Value.HideUnpaidPlanAfterHours,
                BackgroundImageUrl = state.MemberHomeSettings.BackgroundImageUrl,
                BrandLogoImageUrl = state.MemberHomeSettings.BrandLogoImageUrl,
                BrandName = state.MemberHomeSettings.BrandName,
                BrandDescription = state.MemberHomeSettings.BrandDescription
            },
            ConsultationSettings = new
            {
                state.ConsultationSettings.LiveVideoEnabled,
                state.ConsultationSettings.OnlineChatWelcomeMessage
            },
            PaymentSettings = new
            {
                state.PaymentSettings.WalletPaymentEnabled
            },
            TreatmentCycleSettings = BuildTreatmentCycleSettingsResponse(state),
            MallBulkDiscountSettings = BuildMallBulkDiscountSettingsResponse(state),
            TeaAddonGiftSettings = BuildTeaAddonGiftSettingsResponse(state),
            PublicEndpoints = new
            {
                MemberApp = publicEndpointsOptions.Value.MemberApp,
                Api = publicEndpointsOptions.Value.Api
            },
            SearchHotKeywords = BuildActiveSearchHotKeywords(state)
        };
    }

    public async Task<object> GetProvincesAsync()
    {
        var state = await store.LoadAsync();
        return new
        {
            Items = state.RegionProvinces
                .Where(item => item.Active)
                .OrderBy(item => item.SortOrder)
                .Select(item => new RegionResponseDto(item.Code, item.Name, null, item.SortOrder, item.Active))
                .ToList()
        };
    }

    public async Task<object> GetCitiesAsync(string? provinceCode)
    {
        var normalizedProvinceCode = provinceCode?.Trim() ?? string.Empty;
        var state = await store.LoadAsync();
        return new
        {
            Items = state.RegionCities
                .Where(item => item.Active && string.Equals(item.ProvinceCode, normalizedProvinceCode, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.SortOrder)
                .Select(item => new RegionResponseDto(item.Code, item.Name, item.ProvinceCode, item.SortOrder, item.Active))
                .ToList()
        };
    }

    public async Task<object> GetDistrictsAsync(string? cityCode)
    {
        var normalizedCityCode = cityCode?.Trim() ?? string.Empty;
        var state = await store.LoadAsync();
        return new
        {
            Items = state.RegionDistricts
                .Where(item => item.Active && string.Equals(item.CityCode, normalizedCityCode, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.SortOrder)
                .Select(item => new RegionResponseDto(item.Code, item.Name, item.CityCode, item.SortOrder, item.Active))
                .ToList()
        };
    }

    public async Task<object> GetAdminRegionsAsync(string? level, string? parentCode, string? query, string? status, int page, int pageSize)
    {
        var normalizedLevel = string.IsNullOrWhiteSpace(level) ? "province" : level.Trim().ToLowerInvariant();
        var normalizedParentCode = parentCode?.Trim() ?? string.Empty;
        var normalizedQuery = query?.Trim() ?? string.Empty;
        var normalizedStatus = status?.Trim().ToLowerInvariant() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize <= 0 ? 20 : Math.Min(pageSize, 100));
        var state = await store.LoadAsync();

        IEnumerable<RegionResponseDto> source = normalizedLevel switch
        {
            "province" => state.RegionProvinces.Select(item => new RegionResponseDto(item.Code, item.Name, null, item.SortOrder, item.Active)),
            "city" => state.RegionCities
                .Where(item => string.IsNullOrWhiteSpace(normalizedParentCode) || string.Equals(item.ProvinceCode, normalizedParentCode, StringComparison.OrdinalIgnoreCase))
                .Select(item => new RegionResponseDto(item.Code, item.Name, item.ProvinceCode, item.SortOrder, item.Active)),
            "district" => state.RegionDistricts
                .Where(item => string.IsNullOrWhiteSpace(normalizedParentCode) || string.Equals(item.CityCode, normalizedParentCode, StringComparison.OrdinalIgnoreCase))
                .Select(item => new RegionResponseDto(item.Code, item.Name, item.CityCode, item.SortOrder, item.Active)),
            _ => throw new InvalidOperationException("不支持的行政区划层级。")
        };

        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            source = source.Where(item =>
                item.Code.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase));
        }

        source = normalizedStatus switch
        {
            "active" => source.Where(item => item.Active),
            "inactive" => source.Where(item => !item.Active),
            _ => source
        };

        var ordered = source.OrderBy(item => item.SortOrder).ThenBy(item => item.Code).ToList();
        return new
        {
            Items = ordered.Skip((normalizedPage - 1) * normalizedPageSize).Take(normalizedPageSize).ToList(),
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, ordered.Count)
        };
    }

    public async Task ToggleRegionAsync(string level, string code, bool active)
    {
        await store.ToggleRegionAsync(level, code, active);
    }

    public async Task<Member> RegisterAsync(MemberRegisterRequest request)
    {
        await _gate.WaitAsync();
        try
        {
            return await store.CreateMemberAsync(request);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<object> LoginAsync(LoginRequest request)
    {
        return request.Role switch
        {
            "member" => await store.FindMemberByCredentialsAsync(request.Phone, request.Password)
                ?? throw new InvalidOperationException("会员账号或密码错误。"),
            "consultant" => await store.FindConsultantByCredentialsAsync(request.Account, request.Password)
                ?? throw new InvalidOperationException("顾问账号或密码错误。"),
            "admin" => await store.FindAdminByCredentialsAsync(request.Account, request.Password)
                ?? throw new InvalidOperationException("管理员账号或密码错误。"),
            _ => throw new InvalidOperationException("不支持的角色类型。")
        };
    }

    public async Task<object> GetMemberDashboardAsync(string memberId)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => item.Id == memberId) ?? throw new KeyNotFoundException();
        var sessions = state.Sessions
            .Where(item => item.MemberId == memberId)
            .OrderByDescending(item => item.QueuedAt)
            .Select(item => Bundle(state, item))
            .ToList();

        return new
        {
            Member = member,
            Sessions = sessions,
            PendingPayment = sessions.FirstOrDefault(item => item.Payment?.Status == "pending")
        };
    }

    public async Task<object> GetMemberPlanPaymentAsync(string sessionId, string memberId)
    {
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => string.Equals(item.Id, sessionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        if (!string.Equals(session.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("当前会员无权查看该调理方案。");
        }

        var walletAccount = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));
        return new
        {
            Bundle = Bundle(state, session),
            WalletSummary = new
            {
                AvailableBalance = walletAccount?.AvailableBalance ?? 0m,
                TotalInAmount = walletAccount?.TotalInAmount ?? 0m,
                TotalOutAmount = walletAccount?.TotalOutAmount ?? 0m
            }
        };
    }

    public async Task<object> SearchMemberDiseasesAsync(string? query, int page, int pageSize)
    {
        var keyword = query?.Trim() ?? string.Empty;
        var requestedPageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 50);
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, requestedPageSize);

        if (string.IsNullOrWhiteSpace(keyword))
        {
            return new
            {
                Items = Array.Empty<object>(),
                Pagination = BuildPagination(normalizedPage, normalizedPageSize, 0)
            };
        }

        var state = await store.LoadAsync();
        var candidates = new List<(
            SyndromeCategory Category,
            SyndromeChildCategory Secondary,
            int Priority,
            string MatchReasonLabel,
            List<CommonSymptom> MatchedCommonSymptoms,
            List<ExtraSymptom> MatchedExtraSymptoms
        )>();

        foreach (var category in state.Categories.Where(item => item.Active))
        {
            var primaryMatched = ContainsKeyword(category.Name, keyword) || ContainsKeyword(category.Description, keyword);
            foreach (var secondary in category.Children.Where(item => item.Active))
            {
                var secondaryNameMatched = ContainsKeyword(secondary.Name, keyword);
                var secondaryDescriptionMatched =
                    ContainsKeyword(secondary.Description, keyword) ||
                    ContainsKeyword(secondary.TongueDescription, keyword);
                var matchedCommonSymptoms = secondary.CommonSymptoms
                    .Where(item => item.Active && (ContainsKeyword(item.Name, keyword) || ContainsKeyword(item.Remark, keyword)))
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.Name)
                    .ToList();
                var matchedExtraSymptoms = secondary.ExtraSymptoms
                    .Where(item => item.Active && (ContainsKeyword(item.Name, keyword) || ContainsKeyword(item.Remark, keyword)))
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.Name)
                    .ToList();
                var symptomMatched = matchedCommonSymptoms.Count > 0 || matchedExtraSymptoms.Count > 0;

                if (!primaryMatched && !secondaryNameMatched && !secondaryDescriptionMatched && !symptomMatched)
                {
                    continue;
                }

                var priority = secondaryNameMatched ? 10 : symptomMatched ? 20 : 30;
                var matchReasonLabel = secondaryNameMatched
                    ? "二级分类命中"
                    : symptomMatched
                        ? "症状命中"
                        : primaryMatched
                            ? "调理大类命中"
                            : "分类说明命中";

                candidates.Add((
                    category,
                    secondary,
                    priority,
                    matchReasonLabel,
                    matchedCommonSymptoms,
                    matchedExtraSymptoms
                ));
            }
        }

        var paidProductPackCounts = BuildPaidProductPackCounts(state);
        var relatedProductLookup = state.Products
            .Where(item =>
                item.Active &&
                string.Equals(item.Line, "药膳茶饮", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.PrimaryCategoryId) &&
                !string.IsNullOrWhiteSpace(item.SecondaryCategoryId))
            .GroupBy(item => $"{item.PrimaryCategoryId}|{item.SecondaryCategoryId}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.CreatedAt)
                    .ThenBy(item => item.Name)
                    .Take(3)
                    .Select(item =>
                    {
                        var role = ResolveProductRole(item);
                        paidProductPackCounts.TryGetValue(item.Id, out var paidPackCount);
                        var dailyPrice = decimal.Round(item.Price, 2);
                        return new
                        {
                            item.Id,
                            item.Name,
                            item.Line,
                            Price = dailyPrice,
                            DailyPrice = dailyPrice,
                            DefaultDays = DefaultSearchTeaDrinkDays,
                            TotalPrice = decimal.Round(dailyPrice * DefaultSearchTeaDrinkDays, 2),
                            SalesCount = Math.Max(0, item.BaseSalesCount) + Math.Max(0, paidPackCount),
                            ProductRole = role,
                            ProductRoleLabel = role == "addon" ? "附品" : "主品"
                        };
                    })
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        var orderedResults = candidates
            .GroupBy(item => $"{item.Category.Id}|{item.Secondary.Id}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(item => item.Priority).First())
            .Select(item =>
            {
                relatedProductLookup.TryGetValue($"{item.Category.Id}|{item.Secondary.Id}", out var relatedProducts);
                relatedProducts ??= [];

                return new
                {
                    PrimaryCategoryId = item.Category.Id,
                    PrimaryCategoryName = item.Category.Name,
                    PrimaryDescription = item.Category.Description,
                    SecondaryCategoryId = item.Secondary.Id,
                    SecondaryCategoryName = item.Secondary.Name,
                    SecondaryDescription = item.Secondary.Description,
                    SecondaryLogoImageUrl = item.Secondary.LogoImageUrl,
                    TongueImageUrl = item.Secondary.TongueImageUrl,
                    TongueDescription = item.Secondary.TongueDescription,
                    MatchedCommonSymptoms = item.MatchedCommonSymptoms.Select(symptom => new
                    {
                        symptom.Id,
                        symptom.Name,
                        symptom.Remark
                    }).ToList(),
                    MatchedExtraSymptoms = item.MatchedExtraSymptoms.Select(symptom => new
                    {
                        symptom.Id,
                        symptom.Name,
                        symptom.Remark
                    }).ToList(),
                    RelatedProducts = relatedProducts,
                    MatchReasonLabel = item.MatchReasonLabel,
                    SortPriority = item.Priority,
                    PrimarySortOrder = item.Category.SortOrder,
                    SecondarySortOrder = item.Secondary.SortOrder,
                    RelatedProductCount = relatedProducts.Count
                };
            })
            .OrderBy(item => item.SortPriority)
            .ThenBy(item => item.PrimarySortOrder)
            .ThenBy(item => item.SecondarySortOrder)
            .ThenByDescending(item => item.RelatedProductCount)
            .ToList();

        var totalCount = orderedResults.Count;
        var pagedItems = orderedResults
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => new
            {
                item.PrimaryCategoryId,
                item.PrimaryCategoryName,
                item.PrimaryDescription,
                item.SecondaryCategoryId,
                item.SecondaryCategoryName,
                item.SecondaryDescription,
                item.SecondaryLogoImageUrl,
                item.TongueImageUrl,
                item.TongueDescription,
                item.MatchedCommonSymptoms,
                item.MatchedExtraSymptoms,
                item.RelatedProducts,
                item.MatchReasonLabel
            })
            .ToList();

        return new
        {
            Items = pagedItems,
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount)
        };
    }

    public async Task<object> GetMemberSearchHotKeywordsAsync()
    {
        var state = await store.LoadAsync();
        return new
        {
            Keywords = BuildActiveSearchHotKeywords(state)
        };
    }

    public async Task<object> GetMemberCustomerFeedbacksAsync(string? primaryCategoryId, string? secondaryCategoryId, int limit)
    {
        var state = await store.LoadAsync();
        var normalizedPrimaryId = NormalizeOptionalText(primaryCategoryId);
        var normalizedSecondaryId = NormalizeOptionalText(secondaryCategoryId);
        var normalizedLimit = Math.Clamp(limit <= 0 ? 6 : limit, 1, 100);

        var published = state.CustomerFeedbacks
            .Where(item => item.Active && item.Featured)
            .ToList();

        List<CustomerFeedback> exactSecondary = string.IsNullOrWhiteSpace(normalizedSecondaryId)
            ? []
            : published
                .Where(item => string.Equals(item.SecondaryCategoryId, normalizedSecondaryId, StringComparison.OrdinalIgnoreCase))
                .ToList();

        List<CustomerFeedback> samePrimary = string.IsNullOrWhiteSpace(normalizedPrimaryId)
            ? []
            : published
                .Where(item =>
                    string.Equals(item.PrimaryCategoryId, normalizedPrimaryId, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(item.SecondaryCategoryId, normalizedSecondaryId, StringComparison.OrdinalIgnoreCase))
                .ToList();

        var source = string.IsNullOrWhiteSpace(normalizedPrimaryId) && string.IsNullOrWhiteSpace(normalizedSecondaryId)
            ? published
            : exactSecondary.Concat(samePrimary);

        var items = source
            .OrderBy(item => item.SortOrder <= 0 ? 999 : item.SortOrder)
            .ThenByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .Take(normalizedLimit)
            .Select(item => MapMemberCustomerFeedbackCard(state, item))
            .ToList();

        return new { Items = items, TotalCount = source.Count() };
    }

    public async Task<object> GetMemberCustomerFeedbackDetailAsync(string feedbackId)
    {
        var state = await store.LoadAsync();
        var feedback = state.CustomerFeedbacks.FirstOrDefault(item =>
                string.Equals(item.Id, feedbackId, StringComparison.OrdinalIgnoreCase) &&
                item.Active &&
                item.Featured)
            ?? throw new KeyNotFoundException();

        return new { Feedback = MapMemberCustomerFeedbackDetail(state, feedback) };
    }

    public async Task<object> GetAdminCustomerFeedbacksAsync(
        string? query,
        string? primaryCategoryId,
        string? secondaryCategoryId,
        bool? active,
        bool? featured,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        var keyword = NormalizeOptionalText(query);
        var normalizedPrimaryId = NormalizeOptionalText(primaryCategoryId);
        var normalizedSecondaryId = NormalizeOptionalText(secondaryCategoryId);
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var feedbacks = state.CustomerFeedbacks.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(normalizedPrimaryId))
        {
            feedbacks = feedbacks.Where(item => string.Equals(item.PrimaryCategoryId, normalizedPrimaryId, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(normalizedSecondaryId))
        {
            feedbacks = feedbacks.Where(item => string.Equals(item.SecondaryCategoryId, normalizedSecondaryId, StringComparison.OrdinalIgnoreCase));
        }

        if (active.HasValue)
        {
            feedbacks = feedbacks.Where(item => item.Active == active.Value);
        }

        if (featured.HasValue)
        {
            feedbacks = feedbacks.Where(item => item.Featured == featured.Value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            feedbacks = feedbacks.Where(item => CustomerFeedbackMatchesKeyword(state, item, keyword));
        }

        var ordered = feedbacks
            .OrderBy(item => item.SortOrder <= 0 ? 999 : item.SortOrder)
            .ThenByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .ToList();
        var totalCount = ordered.Count;
        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => MapAdminCustomerFeedback(state, item))
            .ToList();

        return new
        {
            Categories = state.Categories
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Name)
                .Select(MapFeedbackCategoryOption)
                .ToList(),
            Stats = new
            {
                TotalCount = state.CustomerFeedbacks.Count,
                ActiveCount = state.CustomerFeedbacks.Count(item => item.Active),
                FeaturedCount = state.CustomerFeedbacks.Count(item => item.Featured)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Items = items
        };
    }

    public async Task<CustomerFeedback> CreateCustomerFeedbackAsync(CustomerFeedbackUpsertRequest request)
        => await MutateAsync(state =>
        {
            var feedback = BuildCustomerFeedbackFromRequest(state, request, null);
            feedback.Id = NextId(state, "customerFeedback", "feedback-");
            feedback.CreatedAt = DateTime.UtcNow;
            feedback.UpdatedAt = feedback.CreatedAt;
            state.CustomerFeedbacks.Add(feedback);
            ReplaceCustomerFeedbackMedia(state, feedback.Id, request.Media);
            AddLog(state, "customer-feedback.create", new() { ["feedbackId"] = feedback.Id, ["title"] = feedback.Title });
            return feedback;
        });

    public async Task<CustomerFeedback> UpdateCustomerFeedbackAsync(string feedbackId, CustomerFeedbackUpsertRequest request)
        => await MutateAsync(state =>
        {
            var existing = state.CustomerFeedbacks.FirstOrDefault(item => string.Equals(item.Id, feedbackId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            var updated = BuildCustomerFeedbackFromRequest(state, request, existing);
            existing.PrimaryCategoryId = updated.PrimaryCategoryId;
            existing.SecondaryCategoryId = updated.SecondaryCategoryId;
            existing.CommonSymptomIds = updated.CommonSymptomIds;
            existing.ExtraSymptomIds = updated.ExtraSymptomIds;
            existing.AnonymousName = updated.AnonymousName;
            existing.AgeRange = updated.AgeRange;
            existing.DirectionText = updated.DirectionText;
            existing.CycleText = updated.CycleText;
            existing.StartTreatmentAt = updated.StartTreatmentAt;
            existing.Title = updated.Title;
            existing.Summary = updated.Summary;
            existing.Content = updated.Content;
            existing.EffectTags = updated.EffectTags;
            existing.SortOrder = updated.SortOrder;
            existing.Featured = updated.Featured;
            existing.Active = updated.Active;
            existing.UpdatedAt = DateTime.UtcNow;
            ReplaceCustomerFeedbackMedia(state, existing.Id, request.Media);
            AddLog(state, "customer-feedback.update", new() { ["feedbackId"] = existing.Id, ["title"] = existing.Title });
            return existing;
        });

    public async Task<CustomerFeedback> ToggleCustomerFeedbackAsync(string feedbackId, ToggleCustomerFeedbackRequest request)
        => await MutateAsync(state =>
        {
            var feedback = state.CustomerFeedbacks.FirstOrDefault(item => string.Equals(item.Id, feedbackId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            feedback.Active = request.Active;
            feedback.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "customer-feedback.toggle", new() { ["feedbackId"] = feedback.Id, ["active"] = feedback.Active.ToString() });
            return feedback;
        });

    public async Task DeleteCustomerFeedbackAsync(string feedbackId)
    {
        await MutateAsync(state =>
        {
            var feedback = state.CustomerFeedbacks.FirstOrDefault(item => string.Equals(item.Id, feedbackId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            state.CustomerFeedbacks.Remove(feedback);
            state.CustomerFeedbackMedia.RemoveAll(item => string.Equals(item.FeedbackId, feedback.Id, StringComparison.OrdinalIgnoreCase));
            AddLog(state, "customer-feedback.delete", new() { ["feedbackId"] = feedback.Id, ["title"] = feedback.Title });
            return 0;
        });
    }

    public async Task<object> UploadCustomerFeedbackMediaAsync(CustomerFeedbackMediaUploadRequest request)
    {
        var mediaType = NormalizeCustomerFeedbackMediaType(request.MediaType);
        var mediaStage = NormalizeCustomerFeedbackMediaStage(request.MediaStage);
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            throw new InvalidOperationException("不支持的客户反馈媒体类型。");
        }

        if (string.IsNullOrWhiteSpace(request.DataUrl))
        {
            throw new InvalidOperationException("请先选择要上传的文件。");
        }

        if (string.Equals(mediaType, "image", StringComparison.OrdinalIgnoreCase) &&
            !request.DataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("客户反馈图片仅支持图片文件。");
        }

        if (string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase) &&
            !request.DataUrl.StartsWith("data:video/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("客户反馈视频仅支持视频文件。");
        }

        var bytes = DecodeDataUrl(request.DataUrl);
        var extension = ResolveProductMediaExtension(mediaType, request.DataUrl);
        var contentType = ResolveProductMediaContentType(mediaType, request.DataUrl);
        var storageUrl = NormalizeLimitedText(
            await SaveCustomerFeedbackMediaFileAsync(mediaType, bytes, extension, contentType),
            500,
            "客户反馈媒体地址");

        return new
        {
            Media = new
            {
                MediaType = mediaType,
                MediaStage = mediaStage,
                StorageUrl = storageUrl
            }
        };
    }

    public async Task<object> GetQueueAsync(string? serviceMode = null)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        var normalizedServiceMode = serviceMode?.Trim();
        var onlineChatPresenceThreshold = DateTime.UtcNow.AddSeconds(-Math.Max(5, sessionPresenceOptions.Value.QueuedHeartbeatTimeoutSeconds));
        return new
        {
            Queue = state.Sessions
                .Where(item => item.Status is "queued" or "active")
                .Where(item => string.IsNullOrWhiteSpace(normalizedServiceMode) ||
                    string.Equals(item.ServiceMode, normalizedServiceMode, StringComparison.OrdinalIgnoreCase))
                .Where(item =>
                    !string.Equals(item.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase) ||
                    (item.LastMemberHeartbeatAt.HasValue && item.LastMemberHeartbeatAt.Value >= onlineChatPresenceThreshold))
                .OrderBy(item => item.QueuedAt)
                .Select(item => Bundle(state, item))
                .ToList()
        };
    }

    public async Task<SessionBundle> ApplyAsync(string memberId)
    {
        ConsultationSession session;
        await _gate.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            if (!state.ConsultationSettings.LiveVideoEnabled)
            {
                throw new InvalidOperationException("视频接诊暂未开启，请选择在线咨询。");
            }

            session = await store.CreateSessionAsync(memberId, "live_video", null);
        }
        finally
        {
            _gate.Release();
        }

        logger.LogInformation(
            "RTC stage queued: session {SessionId} member {MemberId} serviceMode {ServiceMode} queuedAt {QueuedAt}",
            session.Id,
            session.MemberId,
            session.ServiceMode,
            session.QueuedAt);

        await NotifySessionChangedAsync(session.Id, notifyConsultants: true);
        return await GetSessionAsync(session.Id);
    }

    public async Task<SessionBundle> ApplyOnlineChatAsync(string memberId)
    {
        ConsultationSession session;
        SessionChatMessage? welcomeMessage = null;
        await _gate.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            session = state.Sessions
                .Where(item =>
                    string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase) &&
                    item.Status is "queued" or "active")
                .OrderByDescending(item => item.QueuedAt)
                .FirstOrDefault() ?? await store.CreateSessionAsync(memberId, "online_chat", "在线客服");
            welcomeMessage = await store.EnsureOnlineChatWelcomeMessageAsync(
                session.Id,
                state.ConsultationSettings.OnlineChatWelcomeMessage,
                OnlineChatAutoReplySenderId);
        }
        finally
        {
            _gate.Release();
        }

        if (welcomeMessage is not null)
        {
            await realtimeNotifier.NotifyChatMessageAsync(session.Id, welcomeMessage);
        }
        await store.TouchQueuedSessionHeartbeatAsync(session.Id, memberId);
        await NotifySessionChangedAsync(session.Id, notifyConsultants: true);
        return await GetSessionAsync(session.Id);
    }

    public async Task<SessionBundle> CreateUploadedSessionAsync(UploadedSessionRequest request)
    {
        if (request.Assets is null || request.Assets.Count == 0)
        {
            throw new InvalidOperationException("请至少上传一项图片、视频或语音资料。");
        }

        ConsultationSession session;
        await _gate.WaitAsync();
        try
        {
            session = await store.CreateSessionAsync(request.MemberId, "uploaded_media", request.TextDescription);
        }
        finally
        {
            _gate.Release();
        }

        foreach (var asset in request.Assets)
        {
            var mediaRequest = new MediaRequest(MapUploadAssetType(asset.Kind), asset.DataUrl, request.MemberId);
            await SaveAssetInternalAsync(session.Id, mediaRequest, notifyConsultants: false);
        }

        await NotifySessionChangedAsync(session.Id, notifyConsultants: true);
        return await GetSessionAsync(session.Id);
    }

    public async Task<SessionBundle> GetSessionAsync(string sessionId)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
        return Bundle(state, session);
    }

    public async Task TouchWaitingHeartbeatAsync(string sessionId, string memberId)
    {
        var touched = await store.TouchQueuedSessionHeartbeatAsync(sessionId, memberId);
        if (!touched)
        {
            throw new KeyNotFoundException();
        }
    }

    public async Task MarkOnlineChatOfflineAsync(string sessionId, string memberId)
    {
        var session = await store.MarkOnlineChatOfflineAsync(sessionId, memberId);
        if (session is null)
        {
            throw new KeyNotFoundException();
        }

        await realtimeNotifier.NotifyConsultantQueueChangedAsync(session.Id, session.MemberId);
    }

    public async Task<SessionBundle> AcceptAsync(string sessionId, string consultantId)
    {
        ConsultationSession session;
        await _gate.WaitAsync();
        try
        {
            session = await store.AcceptSessionAsync(sessionId, consultantId);
        }
        finally
        {
            _gate.Release();
        }

        logger.LogInformation(
            "RTC stage active: session {SessionId} consultant {ConsultantId} acceptedAt {AcceptedAt} waitSeconds {WaitDurationSeconds}",
            session.Id,
            consultantId,
            session.AcceptedAt,
            session.WaitDurationSeconds);

        await NotifySessionChangedAsync(session.Id, notifyConsultants: true);
        return await GetSessionAsync(session.Id);
    }

    public async Task<SessionBundle> EndAsync(string sessionId, string consultantId)
    {
        await MutateAsync(state =>
        {
            var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
            if (session.ConsultantId != consultantId)
            {
                throw new InvalidOperationException("当前顾问无权结束该会话。");
            }

            session.EndedAt = DateTime.UtcNow;
            session.CallDurationSeconds = session.AcceptedAt.HasValue
                ? Math.Max(0, (int)Math.Floor((session.EndedAt.Value - session.AcceptedAt.Value).TotalSeconds))
                : 0;
            session.RecordingStatus = state.MediaAssets.Any(item => item.SessionId == session.Id && item.Type == "recording")
                ? "completed"
                : "pending_upload";

            if (session.Status == "active")
            {
                session.Status = session.PlanId is not null ? "plan_ready" : "completed";
            }

            var consultant = state.Consultants.FirstOrDefault(item => item.Id == consultantId);
            if (consultant is not null)
            {
                consultant.Status = "available";
            }

            AddLog(state, "session.end", new() { ["sessionId"] = session.Id });
            return 0;
        });

        await NotifySessionChangedAsync(sessionId, notifyConsultants: true);
        return await GetSessionAsync(sessionId);
    }

    public async Task<SessionBundle> EndByMemberAsync(string sessionId, string memberId)
    {
        ConsultationSession session;
        await _gate.WaitAsync();
        try
        {
            session = await store.EndSessionByMemberAsync(sessionId, memberId);
        }
        finally
        {
            _gate.Release();
        }

        logger.LogInformation(
            "RTC stage member_hangup: session {SessionId} member {MemberId} endedAt {EndedAt} callSeconds {CallDurationSeconds}",
            session.Id,
            memberId,
            session.EndedAt,
            session.CallDurationSeconds);

        await NotifySessionChangedAsync(session.Id, notifyConsultants: true);
        return await GetSessionAsync(session.Id);
    }

    public async Task<DiagnosisRecord> SaveDiagnosisAsync(string sessionId, DiagnosisRequest request)
    {
        DiagnosisRecord diagnosis;
        await _gate.WaitAsync();
        try
        {
            diagnosis = await store.SaveDiagnosisDirectAsync(sessionId, request);
        }
        finally
        {
            _gate.Release();
        }

        await NotifySessionChangedAsync(sessionId, notifyConsultants: true);
        return diagnosis;
    }

    public async Task<object> SearchProductsAsync(
        string? query,
        string? line,
        string? tag,
        string? memberId,
        string? sessionId,
        string? primaryCategoryId = null,
        string? secondaryCategoryId = null,
        string? extraSymptomIds = null,
        bool applyDiagnosisFilter = true,
        string? extraMatchMode = null)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        var resolvedMemberId = ResolveMemberId(state, memberId, sessionId);
        var member = state.Members.FirstOrDefault(item => item.Id == resolvedMemberId);
        var level = ResolveMembershipLevel(state, member?.LevelKey);
        var diagnosis = !string.IsNullOrWhiteSpace(sessionId)
            ? state.DiagnosisRecords.FirstOrDefault(item => item.SessionId == sessionId)
            : null;

        var resolvedPrimaryCategoryId = applyDiagnosisFilter
            ? (string.IsNullOrWhiteSpace(primaryCategoryId) ? diagnosis?.PrimaryCategoryId ?? string.Empty : primaryCategoryId.Trim())
            : (primaryCategoryId?.Trim() ?? string.Empty);
        var resolvedSecondaryCategoryId = applyDiagnosisFilter
            ? (string.IsNullOrWhiteSpace(secondaryCategoryId) ? diagnosis?.SecondaryCategoryId ?? string.Empty : secondaryCategoryId.Trim())
            : (secondaryCategoryId?.Trim() ?? string.Empty);
        var resolvedExtraSymptomIds = applyDiagnosisFilter
            ? ResolveSelectedExtraSymptomIds(state, resolvedSecondaryCategoryId, extraSymptomIds, diagnosis)
            : ParseDelimitedValues(extraSymptomIds);
        var matchAnyExtraSymptom = string.Equals(extraMatchMode?.Trim(), "any", StringComparison.OrdinalIgnoreCase);
        var extraSymptomLookup = CreateExtraSymptomLookup(state);
        var shouldApplyDiseaseFilter = applyDiagnosisFilter && (
            !string.IsNullOrWhiteSpace(resolvedPrimaryCategoryId) ||
            !string.IsNullOrWhiteSpace(resolvedSecondaryCategoryId) ||
            resolvedExtraSymptomIds.Count > 0
        );

        var products = state.Products
            .Where(item =>
            {
                if (!item.Active) return false;
                if (!string.IsNullOrWhiteSpace(line) && !string.Equals(item.Line, line, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(tag) && !item.Tags.Any(productTag => string.Equals(productTag, tag, StringComparison.OrdinalIgnoreCase))) return false;
                if (!string.IsNullOrWhiteSpace(resolvedPrimaryCategoryId) && !string.Equals(item.PrimaryCategoryId, resolvedPrimaryCategoryId, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(resolvedSecondaryCategoryId) && !string.Equals(item.SecondaryCategoryId, resolvedSecondaryCategoryId, StringComparison.OrdinalIgnoreCase)) return false;

                var itemExtraSymptomNames = item.ExtraSymptomIds
                    .Select(id => extraSymptomLookup.TryGetValue(id, out var symptomName) ? symptomName : string.Empty)
                    .Where(name => !string.IsNullOrWhiteSpace(name));

                if (string.IsNullOrWhiteSpace(query)) return true;

                var haystack = $"{item.Name} {item.Sku} {item.ProductNumber} {string.Join(' ', item.Tags)} {item.Line} {string.Join(' ', itemExtraSymptomNames)}";
                return haystack.Contains(query, StringComparison.OrdinalIgnoreCase);
            })
            .Select(item =>
            {
                var discountRate = ResolveDiscountRate(level, ResolveProductCategoryKey(item.Line));
                var effectivePrice = decimal.Round(item.Price * discountRate / 100m, 2);
                var role = ResolveProductRole(item);
                var matchedExtraSymptomIds = item.ExtraSymptomIds
                    .Where(extraId => resolvedExtraSymptomIds.Contains(extraId, StringComparer.OrdinalIgnoreCase))
                    .ToList();
                var addonFullyMatched = item.ExtraSymptomIds.Count > 0 &&
                    item.ExtraSymptomIds.All(extraId => resolvedExtraSymptomIds.Contains(extraId, StringComparer.OrdinalIgnoreCase));
                var extraSymptomNames = item.ExtraSymptomIds
                    .Select(id => extraSymptomLookup.TryGetValue(id, out var symptomName) ? symptomName : string.Empty)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .ToList();

                return new
                {
                    item.Id,
                    item.Sku,
                    item.ProductNumber,
                    item.Name,
                    item.Line,
                    item.SortOrder,
                    item.PrimaryCategoryId,
                    item.SecondaryCategoryId,
                    item.Tags,
                    item.SuitableFor,
                    item.Contraindications,
                    item.Active,
                    item.CreatedAt,
                    Price = effectivePrice,
                    OriginalPrice = item.Price,
                    DiscountRate = discountRate,
                    ExtraSymptomIds = item.ExtraSymptomIds,
                    ExtraSymptomNames = extraSymptomNames,
                    ProductRole = role,
                    ProductRoleLabel = role == "addon" ? "附品" : "主品",
                    MatchedExtraSymptomIds = matchedExtraSymptomIds,
                    MatchedExtraSymptomCount = matchedExtraSymptomIds.Count,
                    AddonFullyMatched = addonFullyMatched
                };
            })
            .Where(item =>
                {
                    if (!applyDiagnosisFilter || !shouldApplyDiseaseFilter) return true;
                    if (item.ProductRole == "primary") return true;
                    return matchAnyExtraSymptom
                        ? item.MatchedExtraSymptomCount > 0
                        : item.AddonFullyMatched;
                })
            .OrderBy(item => item.ProductRole == "addon" ? 1 : 0)
            .ThenByDescending(item => item.MatchedExtraSymptomCount)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.Name)
            .Take(100)
            .ToList();

        return new
        {
            Products = products
        };
    }

    public async Task<object> GetMemberManagementAsync(string? query, int page, int pageSize)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        var normalizedQuery = query?.Trim();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var walletLookup = state.WalletAccounts
            .GroupBy(item => item.MemberId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.UpdatedAt).First(), StringComparer.OrdinalIgnoreCase);

        var orderedMembers = state.Members
            .OrderBy(item => item.CreatedAt)
            .Select(member =>
            {
                walletLookup.TryGetValue(member.Id, out var wallet);
                return new
                {
                    member.Id,
                    member.Name,
                    member.Phone,
                    member.Gender,
                    member.Birthday,
                    member.LevelKey,
                    member.PromotionRole,
                    member.PromotionStatus,
                    member.CityName,
                    member.InviteCode,
                    member.ReferrerMemberId,
                    member.CityAgentMemberId,
                    member.CreatedAt,
                    member.Role,
                    WalletAvailableBalance = wallet?.AvailableBalance ?? 0m,
                    WalletTotalInAmount = wallet?.TotalInAmount ?? 0m,
                    WalletTotalOutAmount = wallet?.TotalOutAmount ?? 0m,
                    HasWallet = wallet is not null,
                    LastWalletUpdatedAt = wallet?.UpdatedAt
                };
            });

        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            orderedMembers = orderedMembers.Where(member =>
                member.Id.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                member.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                member.Phone.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                (member.CityName ?? string.Empty).Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase));
        }

        var totalCount = orderedMembers.Count();
        var pagedMembers = orderedMembers
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                Members = state.Members.Count,
                WalletAccountCount = state.WalletAccounts
                    .Select(item => item.MemberId)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count(),
                TotalAvailableBalance = state.WalletAccounts.Sum(item => item.AvailableBalance)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Members = pagedMembers,
            MembershipLevels = state.MembershipLevels.OrderBy(item => item.SortOrder).ToList()
        };
    }

    public async Task<object> GetExtraSymptomManagementAsync(string? query, string? primaryCategoryId, string? secondaryCategoryId)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;

        var categories = state.Categories
            .Where(category =>
                string.IsNullOrWhiteSpace(primaryCategoryId) ||
                string.Equals(category.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
            .Select(category => new SyndromeCategory
            {
                Id = category.Id,
                Name = category.Name,
                Description = category.Description,
                LogoImageUrl = ResolveDefaultCategoryLogoImageUrl(category),
                HomeGroup = NormalizePrimaryCategoryHomeGroup(category.HomeGroup),
                FunctionDescriptionEnabled = category.FunctionDescriptionEnabled,
                FunctionDescriptionHtml = category.FunctionDescriptionHtml,
                SortOrder = category.SortOrder,
                Active = category.Active,
                Children = category.Children
                    .Where(child =>
                        (string.IsNullOrWhiteSpace(secondaryCategoryId) || string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrWhiteSpace(query) ||
                         child.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                         child.CommonSymptoms.Any(symptom => symptom.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                         child.ExtraSymptoms.Any(symptom => symptom.Name.Contains(query, StringComparison.OrdinalIgnoreCase))))
                    .Select(child => new SyndromeChildCategory
                    {
                        Id = child.Id,
                        Name = child.Name,
                        Description = child.Description,
                        LogoImageUrl = child.LogoImageUrl,
                        TongueImageUrl = child.TongueImageUrl,
                        TongueDescription = child.TongueDescription,
                        TongueImageIsUniqueDiagnosis = child.TongueImageIsUniqueDiagnosis,
                        SortOrder = child.SortOrder,
                        Active = child.Active,
                        CommonSymptoms = child.CommonSymptoms
                            .Where(symptom => string.IsNullOrWhiteSpace(query) || symptom.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(symptom => symptom.SortOrder)
                            .ThenBy(symptom => symptom.Id)
                            .ToList(),
                        ExtraSymptoms = child.ExtraSymptoms
                            .Where(symptom => string.IsNullOrWhiteSpace(query) || symptom.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(symptom => symptom.SortOrder)
                            .ThenBy(symptom => symptom.Id)
                            .ToList(),
                        TeaSolutions = state.TeaTreatmentSolutions
                            .Where(solution => string.Equals(solution.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(solution => solution.SortOrder)
                            .ThenBy(solution => solution.CreatedAt)
                            .ToList()
                    })
                    .ToList()
            })
            .Where(category => category.Children.Count > 0 || string.IsNullOrWhiteSpace(primaryCategoryId))
            .OrderBy(category => category.SortOrder)
            .ToList();

        return new
        {
            Categories = categories,
            HomeCategorySections = state.HomeCategorySections
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Id)
                .ToList(),
            TeaProductOptions = state.Products
                .Where(item => item.Active && IsCustomTeaProduct(item) && ResolveProductRole(item) == "primary")
                .OrderBy(item => item.SecondaryCategoryId)
                .ThenBy(item => item.SortOrder)
                .ThenBy(item => item.Name)
                .Select(item => new
                {
                    item.Id,
                    item.Name,
                    item.Price,
                    item.PrimaryCategoryId,
                    item.SecondaryCategoryId
                })
                .ToList()
        };
    }

    public async Task<object> GetProductManagementAsync(string? query, string? line, string? primaryCategoryId, string? secondaryCategoryId, string? role, bool? homeRecommended, int page, int pageSize)
    {
        await CleanupStaleQueuedSessionsAsync();
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        role = role?.Trim().ToLowerInvariant() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var extraSymptomLookup = CreateExtraSymptomLookup(state);
        var productMediaLookup = state.ProductMedia
            .GroupBy(item => item.ProductId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.SortOrder).ThenBy(item => item.CreatedAt).ToList(), StringComparer.OrdinalIgnoreCase);

        var products = state.Products
            .Where(item =>
            {
                if (!string.IsNullOrWhiteSpace(line) && !string.Equals(item.Line, line, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(primaryCategoryId) && !string.Equals(item.PrimaryCategoryId, primaryCategoryId, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(secondaryCategoryId) && !string.Equals(item.SecondaryCategoryId, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)) return false;
                if (role == "primary" && item.ExtraSymptomIds.Count > 0) return false;
                if (role == "addon" && item.ExtraSymptomIds.Count == 0) return false;
                if (homeRecommended.HasValue && item.HomeRecommended != homeRecommended.Value) return false;

                if (string.IsNullOrWhiteSpace(query)) return true;

                var ingredientNames = string.Join(' ', item.Ingredients.Select(ingredient => ingredient.MaterialName));
                var haystack = $"{item.Name} {item.Sku} {item.ProductNumber} {item.Line} {string.Join(' ', item.Tags)} {ingredientNames}";
                return haystack.Contains(query, StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(item => item.ExtraSymptomIds.Count > 0 ? 1 : 0)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .Select(item =>
            {
                productMediaLookup.TryGetValue(item.Id, out var media);
                var cover = ResolveProductCoverMedia(media);
                var galleryCount = media?.Count(entry => string.Equals(entry.MediaType, "gallery_image", StringComparison.OrdinalIgnoreCase)) ?? 0;
                var hasVideo = media?.Any(entry => string.Equals(entry.MediaType, "video", StringComparison.OrdinalIgnoreCase)) ?? false;

                return new
                {
                    item.Id,
                    item.Sku,
                    item.ProductNumber,
                    item.Name,
                    item.Line,
                    item.Price,
                    item.BaseSalesCount,
                    item.SortOrder,
                    item.PrimaryCategoryId,
                    item.SecondaryCategoryId,
                    item.Tags,
                    item.SuitableFor,
                    item.Contraindications,
                    item.HomeRecommended,
                    item.HomeRecommendSortOrder,
                    item.HomeRecommendBadge,
                    item.HomeRecommendText,
                    item.Active,
                    item.CreatedAt,
                    ExtraSymptomIds = item.ExtraSymptomIds,
                    ExtraSymptomNames = item.ExtraSymptomIds
                        .Select(id => extraSymptomLookup.TryGetValue(id, out var symptomName) ? symptomName : string.Empty)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .ToList(),
                    ProductRole = ResolveProductRole(item),
                    ProductRoleLabel = ResolveProductRole(item) == "addon" ? "附品" : "主品",
                    CoverImageUrl = cover?.StorageUrl ?? string.Empty,
                    GalleryImageCount = galleryCount,
                    HasVideo = hasVideo,
                    IngredientCount = item.Ingredients.Count,
                    Ingredients = MapProductIngredients(item.Ingredients)
                };
            })
            .ToList();

        var totalCount = products.Count;
        var pagedProducts = products
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Categories = state.Categories,
            Stats = new
            {
                Total = totalCount,
                Primary = products.Count(item => !string.Equals(item.ProductRole, "addon", StringComparison.OrdinalIgnoreCase)),
                Addon = products.Count(item => string.Equals(item.ProductRole, "addon", StringComparison.OrdinalIgnoreCase)),
                HomeRecommended = products.Count(item => item.HomeRecommended)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Products = pagedProducts,
            IngredientMaterials = state.FoodMedicineMaterials
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Name)
                .Select(item => new
                {
                    item.Id,
                    item.Name,
                    item.Category,
                    item.OfficialSourceBatch,
                    item.Active
                })
                .ToList()
        };
    }

    public async Task<object> GetProductMediaAsync(string productId)
    {
        var state = await store.LoadAsync();
        if (!state.Products.Any(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        return new
        {
            ProductId = productId,
            Media = state.ProductMedia
                .Where(item => string.Equals(item.ProductId, productId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
                .Select(MapProductMedia)
                .ToList()
        };
    }

    public async Task<object> GetMemberHomeProductsAsync(int limit)
    {
        var state = await store.LoadAsync();
        var productMediaLookup = BuildProductMediaLookup(state);
        var normalizedLimit = Math.Clamp(limit <= 0 ? 6 : limit, 1, 12);

        var products = state.Products
            .Where(item => IsMallProduct(item) && item.HomeRecommended)
            .OrderBy(item => item.HomeRecommendSortOrder <= 0 ? 999 : item.HomeRecommendSortOrder)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .Take(normalizedLimit)
            .Select(item => MapMemberProductCard(state, productMediaLookup, item))
            .ToList();

        return new
        {
            Products = products
        };
    }

    public async Task<object> GetMemberMallProductsAsync(string? line, string? query, string? sort, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        var productMediaLookup = BuildProductMediaLookup(state);
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var normalizedLine = line?.Trim() ?? string.Empty;
        var normalizedQuery = query?.Trim() ?? string.Empty;
        var normalizedSort = (sort?.Trim() ?? string.Empty).ToLowerInvariant();
        var paidPackCounts = BuildPaidProductPackCounts(state);

        var filteredProducts = state.Products
            .Where(item =>
            {
                if (!IsMallProduct(item)) return false;
                if (!string.IsNullOrWhiteSpace(normalizedLine) && !string.Equals(item.Line, normalizedLine, StringComparison.OrdinalIgnoreCase)) return false;
                if (string.IsNullOrWhiteSpace(normalizedQuery)) return true;

                var haystack = $"{item.Name} {item.Sku} {item.ProductNumber} {item.Line} {item.SuitableFor} {item.Contraindications} {string.Join(' ', item.Tags)}";
                return haystack.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        var orderedProducts = normalizedSort switch
        {
            "sales_desc" => filteredProducts
                .OrderByDescending(item => Math.Max(0, item.BaseSalesCount) + (paidPackCounts.TryGetValue(item.Id, out var paidCount) ? Math.Max(0, paidCount) : 0))
                .ThenBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt),
            "price_asc" => filteredProducts
                .OrderBy(item => item.Price)
                .ThenBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt),
            "price_desc" => filteredProducts
                .OrderByDescending(item => item.Price)
                .ThenBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt),
            _ => filteredProducts
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
        };

        var totalCount = filteredProducts.Count;
        var products = orderedProducts
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => MapMemberProductCard(state, productMediaLookup, item))
            .ToList();

        return new
        {
            Lines = MallProductLines,
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Products = products
        };
    }

    public async Task<object> GetMemberProductDetailAsync(string productId)
    {
        var state = await store.LoadAsync();
        var product = state.Products.FirstOrDefault(item =>
                IsMallProduct(item) && string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        return BuildMemberProductDetail(state, product, isTeaDrink: false);
    }

    public async Task<object> GetMemberTeaSolutionsAsync(string secondaryCategoryId)
    {
        var state = await store.LoadAsync();
        _ = FindSecondaryCategory(state, secondaryCategoryId);
        var productMediaLookup = BuildProductMediaLookup(state);

        var solutions = state.TeaTreatmentSolutions
            .Where(item => item.Active && string.Equals(item.SecondaryCategoryId, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .Select(item => MapTeaTreatmentSolution(state, productMediaLookup, item))
            .ToList();

        return new
        {
            SecondaryCategoryId = secondaryCategoryId,
            Solutions = solutions
        };
    }

    public async Task<object> GetMemberNodulePolypConstitutionPlansAsync(string secondaryCategoryId)
    {
        var state = await store.LoadAsync();
        var primary = state.Categories.FirstOrDefault(category =>
            category.Active &&
            string.Equals(category.HomeGroup, "nodule_polyp", StringComparison.OrdinalIgnoreCase) &&
            category.Children.Any(child => string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)));

        var secondary = primary?.Children.FirstOrDefault(child =>
            child.Active &&
            string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        var constitutionLookup = state.ConstitutionTypes
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);

        var plans = state.SyndromeChildConstitutionPlans
            .Where(item =>
                item.Active &&
                string.Equals(item.SecondaryCategoryId, secondary.Id, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select(item =>
            {
                constitutionLookup.TryGetValue(item.ConstitutionTypeId, out var constitution);
                return new
                {
                    item.Id,
                    item.SecondaryCategoryId,
                    item.ConstitutionTypeId,
                    ConstitutionCode = constitution?.Code ?? string.Empty,
                    ConstitutionName = constitution?.Name ?? string.Empty,
                    ConstitutionNickName = constitution?.NickName ?? string.Empty,
                    ConstitutionSummary = constitution?.UserFriendlySummary ?? string.Empty,
                    item.ConstitutionPatternName,
                    item.MainFeatures,
                    item.TeaTherapyPrinciple,
                    item.TeaTreatmentSolutionId,
                    item.SortOrder
                };
            })
            .ToList();

        return new
        {
            PrimaryCategory = new
            {
                primary.Id,
                primary.Name,
                primary.Description,
                LogoImageUrl = ResolveDefaultCategoryLogoImageUrl(primary)
            },
            SecondaryCategory = new
            {
                secondary.Id,
                secondary.Name,
                secondary.Description,
                secondary.LogoImageUrl
            },
            Plans = plans
        };
    }

    public async Task<object> GetMemberTeaProductDetailAsync(string productId, string? solutionId)
    {
        var state = await store.LoadAsync();
        var product = state.Products.FirstOrDefault(item =>
                item.Active &&
                IsCustomTeaProduct(item) &&
                string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        var solution = ResolveTeaTreatmentSolutionForProduct(state, product, solutionId);
        return BuildMemberProductDetail(state, product, isTeaDrink: true, includeTeaAddons: true, solution: solution);
    }

    private static object BuildMemberProductDetail(PlatformState state, Product product, bool isTeaDrink, bool includeTeaAddons = false, TeaTreatmentSolution? solution = null)
    {
        var productMediaLookup = BuildProductMediaLookup(state);
        productMediaLookup.TryGetValue(product.Id, out var media);
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, product.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase));
        var secondary = primary?.Children.FirstOrDefault(item => string.Equals(item.Id, product.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase));
        var extraSymptomLookup = CreateExtraSymptomLookup(state);
        var teaAddonProducts = includeTeaAddons
            ? state.Products
                .Where(item =>
                    item.Active &&
                    IsCustomTeaProduct(item) &&
                    !string.Equals(item.Id, product.Id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.PrimaryCategoryId, product.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.SecondaryCategoryId, product.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase) &&
                    item.ExtraSymptomIds.Count > 0)
                .OrderByDescending(item => item.TeaAddonGiftEnabled)
                .ThenBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
                .ThenBy(item => item.Name)
                .Select(item => MapMemberProductCard(state, productMediaLookup, item))
                .ToList()
            : [];

        return new
        {
            Product = MapMemberProductCard(state, productMediaLookup, product),
            Detail = new
            {
                product.Id,
                product.Sku,
                product.ProductNumber,
                product.Name,
                product.Line,
                product.Price,
                product.Tags,
                product.SuitableFor,
                product.Contraindications,
                product.PrimaryCategoryId,
                PrimaryCategoryName = primary?.Name ?? string.Empty,
                product.SecondaryCategoryId,
                SecondaryCategoryName = secondary?.Name ?? string.Empty,
                ExtraSymptomNames = product.ExtraSymptomIds
                    .Select(id => extraSymptomLookup.TryGetValue(id, out var name) ? name : string.Empty)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .ToList(),
                IsTeaDrink = isTeaDrink,
                Media = (media ?? [])
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.CreatedAt)
                    .Select(MapProductMedia)
                    .ToList(),
                Ingredients = product.Ingredients
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.MaterialName)
                    .Select(item => MapMemberProductIngredient(state, item))
                    .ToList()
            },
            Solution = solution is not null ? MapTeaTreatmentSolution(state, productMediaLookup, solution) : null,
            TeaAddonGiftSettings = includeTeaAddons ? BuildTeaAddonGiftSettingsResponse(state) : null,
            ExtraSymptoms = includeTeaAddons
                ? (secondary?.ExtraSymptoms ?? [])
                    .Where(item => item.Active)
                    .OrderBy(item => item.SortOrder)
                    .ThenBy(item => item.Name)
                    .Select(item => new { item.Id, item.Name, item.Remark, item.SortOrder })
                    .ToList()
                : [],
            AddonProducts = teaAddonProducts
        };
    }

    public async Task<object> CreateMemberProductOrderAsync(ProductOrderCreateRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            throw new InvalidOperationException("请至少选择一个商品。");
        }

        var result = await MutateAsync(state =>
        {
            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, request.MemberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException("会员不存在。");
            var memberLevel = ResolveMembershipLevel(state, member.LevelKey);
            var now = DateTime.UtcNow;
            var orderRemark = NormalizeLimitedText(request.Remark, 50, "订单备注");
            var items = new List<PlanItem>();

            var requestedProducts = request.Items
                .Where(item => !string.IsNullOrWhiteSpace(item.ProductId))
                .Select(item =>
                {
                    var product = state.Products.FirstOrDefault(product =>
                            product.Active && string.Equals(product.Id, item.ProductId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException("商品不存在或已停用。");
                    return (Request: item, Product: product);
                })
                .ToList();

            if (requestedProducts.Count == 0)
            {
                throw new InvalidOperationException("请选择要购买的商品。");
            }

            var hasCustomTeaProduct = requestedProducts.Any(item => IsCustomTeaProduct(item.Product));
            if (hasCustomTeaProduct)
            {
                if (requestedProducts.Any(item => !IsCustomTeaProduct(item.Product)))
                {
                    throw new InvalidOperationException("茶饮定制订单不能与四季商城商品混合下单。");
                }

                if (string.IsNullOrWhiteSpace(request.TeaSolutionId))
                {
                    throw new InvalidOperationException("请先选择调理方案。");
                }

                var solution = state.TeaTreatmentSolutions.FirstOrDefault(item =>
                        item.Active && string.Equals(item.Id, request.TeaSolutionId.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("所选调理方案不存在或已停用。");

                var mainProduct = state.Products.FirstOrDefault(item =>
                        item.Active &&
                        string.Equals(item.Id, solution.ProductId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(item.SecondaryCategoryId, solution.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase) &&
                        IsCustomTeaProduct(item) &&
                        ResolveProductRole(item) == "primary")
                    ?? throw new InvalidOperationException("调理方案绑定的主产品不存在或已停用。");

                if (!requestedProducts.Any(item => string.Equals(item.Product.Id, mainProduct.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("茶饮定制订单缺少调理方案主产品。");
                }

                foreach (var (requestItem, product) in requestedProducts
                             .DistinctBy(item => item.Product.Id, StringComparer.OrdinalIgnoreCase)
                             .OrderBy(item => string.Equals(item.Product.Id, mainProduct.Id, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                             .ThenBy(item => item.Product.SortOrder)
                             .ThenBy(item => item.Product.CreatedAt))
                {
                    if (!string.Equals(product.SecondaryCategoryId, solution.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("附加产品必须属于当前调理方案的二级分类。");
                    }

                    var role = ResolveProductRole(product);
                    if (role == "primary" && !string.Equals(product.Id, mainProduct.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("茶饮定制订单只能包含调理方案绑定的主产品。");
                    }

                    if (role == "addon" && product.ExtraSymptomIds.Count == 0)
                    {
                        throw new InvalidOperationException("附加产品配置不完整。");
                    }

                    var categoryKey = ResolveProductCategoryKey(product.Line);
                    var discountRate = ResolveDiscountRate(memberLevel, categoryKey);
                    var originalUnitPrice = decimal.Round(product.Price, 2);
                    var memberUnitPrice = decimal.Round(product.Price * discountRate / 100m, 2);
                    var quantity = Math.Max(1, solution.Days);
                    var packageSize = 1;
                    var packageCount = quantity;
                    var isMain = string.Equals(product.Id, mainProduct.Id, StringComparison.OrdinalIgnoreCase);
                    var isGiftedTeaAddon = !isMain &&
                        (state.TeaAddonGiftSettings.GlobalFreeEnabled || product.TeaAddonGiftEnabled);
                    var subtotal = isMain
                        ? decimal.Round(solution.Price, 2)
                        : decimal.Round((isGiftedTeaAddon ? 0m : memberUnitPrice) * quantity, 2);
                    var originalSubtotal = decimal.Round(originalUnitPrice * quantity, 2);
                    var effectiveUnitPrice = isMain
                        ? decimal.Round(quantity > 0 ? solution.Price / quantity : solution.Price, 2)
                        : isGiftedTeaAddon ? 0m : memberUnitPrice;

                    items.Add(new PlanItem
                    {
                        ProductId = product.Id,
                        ProductName = product.Name,
                        Sku = product.Sku,
                        Line = product.Line,
                        ProductRole = role,
                        OriginalUnitPrice = originalUnitPrice,
                        UnitPrice = effectiveUnitPrice,
                        DiscountRate = discountRate,
                        PackageSize = packageSize,
                        PackageCount = packageCount,
                        BulkDiscountRate = 100m,
                        Quantity = quantity,
                        Days = solution.Days,
                        DiscountAmount = decimal.Round(originalSubtotal - subtotal, 2),
                        Subtotal = subtotal
                    });
                }
            }
            else
            {
                foreach (var (requestItem, product) in requestedProducts)
                {
                var packageOption = ResolveMallBulkDiscountOption(state, requestItem.PackageSize);
                var packageCount = Math.Max(1, requestItem.Quantity);
                var packageSize = Math.Max(1, packageOption.PackageSize);
                var quantity = checked(packageCount * packageSize);
                var days = 0;
                var categoryKey = ResolveProductCategoryKey(product.Line);
                var discountRate = ResolveDiscountRate(memberLevel, categoryKey);
                var bulkDiscountRate = Math.Clamp(packageOption.DiscountRate, 1m, 100m);
                var originalUnitPrice = decimal.Round(product.Price, 2);
                var memberUnitPrice = decimal.Round(product.Price * discountRate / 100m, 2);
                var effectiveUnitPrice = decimal.Round(memberUnitPrice * bulkDiscountRate / 100m, 2);
                var originalSubtotal = decimal.Round(originalUnitPrice * quantity, 2);
                var subtotal = decimal.Round(effectiveUnitPrice * quantity, 2);

                items.Add(new PlanItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Sku = product.Sku,
                    Line = product.Line,
                    ProductRole = ResolveProductRole(product),
                    OriginalUnitPrice = originalUnitPrice,
                    UnitPrice = effectiveUnitPrice,
                    DiscountRate = discountRate,
                    PackageSize = packageSize,
                    PackageCount = packageCount,
                    BulkDiscountRate = bulkDiscountRate,
                    Quantity = quantity,
                    Days = days,
                    DiscountAmount = decimal.Round(originalSubtotal - subtotal, 2),
                    Subtotal = subtotal
                });
                }
            }

            foreach (var item in items)
            {
                NormalizePlanItemPricing(item);
            }

            var sessionId = NextId(state, "session", "session-");
            var sessionNumber = ExtractEntityNumber(sessionId, "session-");
            var session = new ConsultationSession
            {
                Id = sessionId,
                SessionNo = $"PO{DateTime.UtcNow:yyyyMMdd}{sessionNumber:0000}",
                MemberId = member.Id,
                ServiceMode = "direct_product",
                IntakeNotes = string.IsNullOrWhiteSpace(orderRemark)
                    ? "会员端推荐产品直购"
                    : $"会员端推荐产品直购；订单备注：{orderRemark}",
                Status = "plan_ready",
                QueuedAt = now,
                EndedAt = now,
                WaitDurationSeconds = 0,
                CallDurationSeconds = 0,
                RecordingStatus = "idle"
            };

            var planDays = Math.Max(1, items.Where(item => item.Days > 0).Select(item => item.Days).DefaultIfEmpty(1).Max());
            var teaDailyPrice = items.Where(item => item.Days > 0).Sum(item => item.UnitPrice * item.Quantity);
            var plan = new TherapyPlan
            {
                Id = NextId(state, "plan", "plan-"),
                SessionId = session.Id,
                PlanItems = items,
                Days = planDays,
                DailyPrice = decimal.Round(teaDailyPrice > 0 ? teaDailyPrice : items.Sum(item => item.Subtotal) / planDays, 2),
                TotalPrice = decimal.Round(items.Sum(item => item.Subtotal), 2),
                Precautions = "首页推荐产品直购订单",
                PaymentDeadline = now.AddHours(1),
                CreatedAt = now,
                UpdatedAt = now
            };

            var originalAmount = decimal.Round(items.Sum(item => item.Subtotal + item.DiscountAmount), 2);
            var discountAmount = decimal.Round(items.Sum(item => item.DiscountAmount), 2);
            var payment = new PaymentOrder
            {
                Id = NextId(state, "payment", "payment-"),
                SessionId = session.Id,
                MemberId = member.Id,
                PlanId = plan.Id,
                PayableAmount = plan.TotalPrice,
                Amount = plan.TotalPrice,
                AdjustmentAmount = 0m,
                OriginalAmount = originalAmount,
                DiscountAmount = discountAmount,
                MemberLevelKey = memberLevel.Key,
                MemberLevelLabel = memberLevel.Label,
                MemberPromotionRole = member.PromotionRole,
                MemberPromotionRoleLabel = ResolvePromotionRoleLabel(member.PromotionRole),
                CityName = member.CityName ?? string.Empty,
                ReferrerMemberId = member.ReferrerMemberId ?? string.Empty,
                CityAgentMemberId = member.CityAgentMemberId ?? string.Empty,
                ExternalPayAmount = plan.TotalPrice,
                WalletPaymentSelected = state.PaymentSettings.WalletPaymentEnabled && request.UseWalletBalance,
                Status = "pending",
                CreatedAt = now
            };

            session.PlanId = plan.Id;
            session.PaymentId = payment.Id;
            state.Sessions.Add(session);
            state.TherapyPlans.Add(plan);
            state.PaymentOrders.Add(payment);

            AddLog(state, "product-order.create", new()
            {
                ["memberId"] = member.Id,
                ["sessionId"] = session.Id,
                ["paymentId"] = payment.Id,
                ["amount"] = payment.Amount.ToString("0.00")
            });

            return new
            {
                Session = session,
                Plan = plan,
                Payment = payment
            };
        });

        await realtimeNotifier.NotifyMemberDashboardChangedAsync(request.MemberId, result.Payment.SessionId);
        return result;
    }

    public async Task<object> CreateProductAsync(ProductUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            EnsureProductNumbers(state);
            ValidateProductRequest(state, request);

            var product = new Product
            {
                Id = NextId(state, "product", "product-"),
                Sku = request.Sku.Trim(),
                ProductNumber = NextProductNumber(state),
                Name = request.Name.Trim(),
                Line = request.Line.Trim(),
                Price = decimal.Round(request.Price, 2),
                BaseSalesCount = request.BaseSalesCount ?? 0,
                SortOrder = request.SortOrder ?? NextProductSortOrder(state),
                PrimaryCategoryId = request.PrimaryCategoryId.Trim(),
                SecondaryCategoryId = request.SecondaryCategoryId.Trim(),
                ExtraSymptomIds = NormalizeProductExtraSymptomIds(state, request.SecondaryCategoryId, request.ExtraSymptomIds),
                Tags = NormalizeProductTags(request.Tags),
                Ingredients = NormalizeProductIngredients(state, productId: "", request.Ingredients, existingIngredients: []),
                SuitableFor = request.SuitableFor?.Trim() ?? string.Empty,
                Contraindications = request.Contraindications?.Trim() ?? string.Empty,
                HomeRecommended = request.HomeRecommended ?? false,
                HomeRecommendSortOrder = request.HomeRecommendSortOrder ?? 999,
                HomeRecommendBadge = NormalizeLimitedText(request.HomeRecommendBadge, 30, "首页推荐标签"),
                HomeRecommendText = NormalizeLimitedText(request.HomeRecommendText, 120, "首页推荐语"),
                TeaAddonGiftEnabled = request.TeaAddonGiftEnabled ?? false,
                Active = request.Active ?? true,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var ingredient in product.Ingredients)
            {
                ingredient.ProductId = product.Id;
            }

            state.Products.Add(product);
            NormalizeProducts(state);
            AddLog(state, "product.create", new()
            {
                ["productId"] = product.Id
            });
            return MapAdminProductForMutation(state, product);
        });
    }

    public async Task<object> UpdateProductAsync(string productId, ProductUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            EnsureProductNumbers(state);
            ValidateProductRequest(state, request, productId);

            var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            product.Sku = request.Sku.Trim();
            product.Name = request.Name.Trim();
            product.Line = request.Line.Trim();
            product.Price = decimal.Round(request.Price, 2);
            product.BaseSalesCount = request.BaseSalesCount ?? product.BaseSalesCount;
            product.SortOrder = request.SortOrder ?? product.SortOrder;
            product.PrimaryCategoryId = request.PrimaryCategoryId.Trim();
            product.SecondaryCategoryId = request.SecondaryCategoryId.Trim();
            product.ExtraSymptomIds = NormalizeProductExtraSymptomIds(state, request.SecondaryCategoryId, request.ExtraSymptomIds);
            product.Tags = NormalizeProductTags(request.Tags);
            product.Ingredients = NormalizeProductIngredients(state, product.Id, request.Ingredients, product.Ingredients);
            product.SuitableFor = request.SuitableFor?.Trim() ?? string.Empty;
            product.Contraindications = request.Contraindications?.Trim() ?? string.Empty;
            product.HomeRecommended = request.HomeRecommended ?? product.HomeRecommended;
            product.HomeRecommendSortOrder = request.HomeRecommendSortOrder ?? product.HomeRecommendSortOrder;
            product.HomeRecommendBadge = NormalizeLimitedText(request.HomeRecommendBadge, 30, "首页推荐标签");
            product.HomeRecommendText = NormalizeLimitedText(request.HomeRecommendText, 120, "首页推荐语");
            product.TeaAddonGiftEnabled = request.TeaAddonGiftEnabled ?? product.TeaAddonGiftEnabled;
            product.Active = request.Active ?? product.Active;

            NormalizeProducts(state);
            AddLog(state, "product.update", new()
            {
                ["productId"] = product.Id
            });
            return MapAdminProductForMutation(state, product);
        });
    }

    public async Task<Product> ToggleProductAsync(string productId, ToggleProductRequest request)
    {
        return await MutateAsync(state =>
        {
            var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            product.Active = request.Active;
            AddLog(state, "product.toggle", new()
            {
                ["productId"] = product.Id,
                ["active"] = product.Active ? "true" : "false"
            });
            return product;
        });
    }

    public async Task DeleteProductAsync(string productId)
    {
        await MutateAsync(state =>
        {
            var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (state.TherapyPlans.SelectMany(item => item.PlanItems).Any(item => string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("该产品已被历史方案使用，暂不支持删除。");
            }

            state.Products.RemoveAll(item => string.Equals(item.Id, product.Id, StringComparison.OrdinalIgnoreCase));
            state.ProductMedia.RemoveAll(item => string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase));
            state.TeaTreatmentSolutions.RemoveAll(item => string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase));
            NormalizeProducts(state);
            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "product.delete", new()
            {
                ["productId"] = product.Id
            });
            return 0;
        });
    }

    public async Task<object> GetSecondaryCategorySymptomOptionsAsync(string secondaryCategoryId, bool activeOnly = true)
    {
        var state = await store.LoadAsync();
        var child = state.Categories
            .SelectMany(item => item.Children)
            .FirstOrDefault(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        return new
        {
            TongueImageUrl = child.TongueImageUrl,
            LogoImageUrl = child.LogoImageUrl,
            TongueDescription = child.TongueDescription,
            CommonSymptoms = child.CommonSymptoms
                .Where(item => !activeOnly || item.Active)
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Id)
                .ToList(),
            ExtraSymptoms = child.ExtraSymptoms
                .Where(item => !activeOnly || item.Active)
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Id)
                .ToList()
        };
    }

    public async Task<List<ExtraSymptom>> GetSecondaryCategoryExtraSymptomsAsync(string secondaryCategoryId, bool activeOnly = true)
    {
        var state = await store.LoadAsync();
        var child = state.Categories
            .SelectMany(item => item.Children)
            .FirstOrDefault(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        return child.ExtraSymptoms
            .Where(item => !activeOnly || item.Active)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .ToList();
    }

    public async Task<SyndromeCategory> CreatePrimaryCategoryAsync(PrimaryCategoryUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            ValidatePrimaryCategoryName(request.Name);

            if (state.Categories.Any(item => string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("已存在同名调理大类。");
            }

            var category = new SyndromeCategory
            {
                Id = NextId(state, "primaryCategory", "cat-primary-"),
                Name = request.Name.Trim(),
                SortOrder = request.SortOrder ?? NextPrimaryCategorySortOrder(state),
                Description = NormalizeCategoryDescription(request.Description),
                LogoImageUrl = NormalizeImageUrl(request.LogoImageUrl, "图片 Logo"),
                HomeSectionId = NormalizeHomeSectionId(state, request.HomeSectionId, request.HomeGroup),
                HomeGroup = NormalizeHomeGroupFromSection(state, request.HomeSectionId, request.HomeGroup),
                FunctionDescriptionEnabled = request.FunctionDescriptionEnabled ?? false,
                FunctionDescriptionHtml = NormalizeFunctionDescriptionHtml(request.FunctionDescriptionHtml),
                Active = request.Active ?? true,
                Children = []
            };

            state.Categories.Add(category);
            NormalizePrimaryCategories(state);
            AddLog(state, "primary-category.create", new()
            {
                ["primaryCategoryId"] = category.Id
            });
            return category;
        });
    }

    public async Task<SyndromeCategory> UpdatePrimaryCategoryAsync(string primaryCategoryId, PrimaryCategoryUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            ValidatePrimaryCategoryName(request.Name);

            var category = state.Categories.FirstOrDefault(item => string.Equals(item.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (state.Categories.Any(item =>
                    !string.Equals(item.Id, category.Id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("已存在同名调理大类。");
            }

            category.Name = request.Name.Trim();
            category.SortOrder = request.SortOrder ?? category.SortOrder;
            category.Description = NormalizeCategoryDescription(request.Description);
            category.LogoImageUrl = NormalizeImageUrl(request.LogoImageUrl, "图片 Logo");
            category.HomeSectionId = NormalizeHomeSectionId(state, request.HomeSectionId ?? category.HomeSectionId, request.HomeGroup ?? category.HomeGroup);
            category.HomeGroup = NormalizeHomeGroupFromSection(state, category.HomeSectionId, request.HomeGroup ?? category.HomeGroup);
            category.FunctionDescriptionEnabled = request.FunctionDescriptionEnabled ?? category.FunctionDescriptionEnabled;
            category.FunctionDescriptionHtml = NormalizeFunctionDescriptionHtml(request.FunctionDescriptionHtml);
            category.Active = request.Active ?? category.Active;

            NormalizePrimaryCategories(state);
            AddLog(state, "primary-category.update", new()
            {
                ["primaryCategoryId"] = category.Id
            });
            return category;
        });
    }

    public async Task<SyndromeCategory> TogglePrimaryCategoryAsync(string primaryCategoryId, TogglePrimaryCategoryRequest request)
    {
        return await MutateAsync(state =>
        {
            var category = state.Categories.FirstOrDefault(item => string.Equals(item.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            category.Active = request.Active;
            AddLog(state, "primary-category.toggle", new()
            {
                ["primaryCategoryId"] = category.Id,
                ["active"] = request.Active.ToString()
            });
            return category;
        });
    }

    public async Task DeletePrimaryCategoryAsync(string primaryCategoryId)
    {
        await MutateAsync(state =>
        {
            var category = state.Categories.FirstOrDefault(item => string.Equals(item.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            var childIds = category.Children.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hasHistoryReference =
                state.DiagnosisRecords.Any(item =>
                    string.Equals(item.PrimaryCategoryId, category.Id, StringComparison.OrdinalIgnoreCase) ||
                    childIds.Contains(item.SecondaryCategoryId)) ||
                state.DiagnosisRecords.SelectMany(item => item.SubmittedSymptoms).Any(item =>
                    string.Equals(item.PrimaryCategoryId, category.Id, StringComparison.OrdinalIgnoreCase) ||
                    childIds.Contains(item.SecondaryCategoryId));

            if (hasHistoryReference)
            {
                throw new InvalidOperationException("该调理大类已被历史诊断记录使用，暂不支持删除。");
            }

            state.Categories.RemoveAll(item => string.Equals(item.Id, category.Id, StringComparison.OrdinalIgnoreCase));
            state.WellnessClassArticles.RemoveAll(item => string.Equals(item.PrimaryCategoryId, category.Id, StringComparison.OrdinalIgnoreCase));
            NormalizePrimaryCategories(state);
            AddLog(state, "primary-category.delete", new()
            {
                ["primaryCategoryId"] = category.Id
            });
            return 0;
        });
    }

    public async Task<SyndromeChildCategory> CreateSecondaryCategoryAsync(string primaryCategoryId, SecondaryCategoryUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            ValidateSecondaryCategoryName(request.Name);

            if (primary.Children.Any(item => string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前调理大类下已存在同名二级分类。");
            }

            var child = new SyndromeChildCategory
            {
                Id = NextId(state, "secondaryCategory", "cat-secondary-"),
                Name = request.Name.Trim(),
                SortOrder = request.SortOrder ?? NextSecondaryCategorySortOrder(primary),
                Description = NormalizeCategoryDescription(request.Description),
                LogoImageUrl = NormalizeImageUrl(request.LogoImageUrl, "二级分类图标"),
                TongueImageUrl = NormalizeImageDataUrl(request.TongueImageUrl),
                TongueDescription = NormalizeTongueDescription(request.TongueDescription),
                TongueImageIsUniqueDiagnosis = request.TongueImageIsUniqueDiagnosis ?? false,
                Active = request.Active ?? true,
                CommonSymptoms = [],
                ExtraSymptoms = []
            };

            primary.Children.Add(child);
            NormalizeSecondaryCategories(primary);
            AddLog(state, "secondary-category.create", new()
            {
                ["primaryCategoryId"] = primary.Id,
                ["secondaryCategoryId"] = child.Id
            });
            return child;
        });
    }

    public async Task<SyndromeChildCategory> UpdateSecondaryCategoryAsync(string secondaryCategoryId, SecondaryCategoryUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            ValidateSecondaryCategoryName(request.Name);

            var originalPrimary = state.Categories.FirstOrDefault(item => item.Children.Any(child => string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)))
                ?? throw new KeyNotFoundException();
            var child = originalPrimary.Children.First(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase));
            var targetPrimary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, request.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (targetPrimary.Children.Any(item =>
                    !string.Equals(item.Id, child.Id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前调理大类下已存在同名二级分类。");
            }

            if (!string.Equals(originalPrimary.Id, targetPrimary.Id, StringComparison.OrdinalIgnoreCase))
            {
                originalPrimary.Children.RemoveAll(item => string.Equals(item.Id, child.Id, StringComparison.OrdinalIgnoreCase));
                targetPrimary.Children.Add(child);
            }

            child.Name = request.Name.Trim();
            child.SortOrder = request.SortOrder ?? child.SortOrder;
            child.Description = NormalizeCategoryDescription(request.Description);
            child.LogoImageUrl = NormalizeImageUrl(request.LogoImageUrl, "二级分类图标");
            child.TongueImageUrl = NormalizeImageDataUrl(request.TongueImageUrl);
            child.TongueDescription = NormalizeTongueDescription(request.TongueDescription);
            child.TongueImageIsUniqueDiagnosis = request.TongueImageIsUniqueDiagnosis ?? child.TongueImageIsUniqueDiagnosis;
            child.Active = request.Active ?? child.Active;

            NormalizeSecondaryCategories(targetPrimary);
            if (!string.Equals(originalPrimary.Id, targetPrimary.Id, StringComparison.OrdinalIgnoreCase))
            {
                NormalizeSecondaryCategories(originalPrimary);
            }

            AddLog(state, "secondary-category.update", new()
            {
                ["primaryCategoryId"] = targetPrimary.Id,
                ["secondaryCategoryId"] = child.Id
            });
            return child;
        });
    }

    public async Task<SyndromeChildCategory> ToggleSecondaryCategoryAsync(string secondaryCategoryId, ToggleSecondaryCategoryRequest request)
    {
        return await MutateAsync(state =>
        {
            var primary = state.Categories.FirstOrDefault(item => item.Children.Any(child => string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)))
                ?? throw new KeyNotFoundException();
            var child = primary.Children.First(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase));
            child.Active = request.Active;
            NormalizeSecondaryCategories(primary);
            AddLog(state, "secondary-category.toggle", new()
            {
                ["primaryCategoryId"] = primary.Id,
                ["secondaryCategoryId"] = child.Id,
                ["active"] = request.Active.ToString()
            });
            return child;
        });
    }

    public async Task DeleteSecondaryCategoryAsync(string secondaryCategoryId)
    {
        await MutateAsync(state =>
        {
            var primary = state.Categories.FirstOrDefault(item => item.Children.Any(child => string.Equals(child.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase)))
                ?? throw new KeyNotFoundException();
            var child = primary.Children.First(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase));

            if (state.DiagnosisRecords.Any(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase)) ||
                state.DiagnosisRecords.SelectMany(item => item.SubmittedSymptoms).Any(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("该二级分类已被诊断记录使用，暂不支持删除。");
            }

            var productCount = state.Products.Count(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase));
            if (productCount > 0)
            {
                throw new InvalidOperationException($"该二级分类已被 {productCount} 个产品使用，请先在产品管理中调整这些产品的二级分类；系统不会自动删除产品。");
            }

            var feedbackCount = state.CustomerFeedbacks.Count(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase));
            if (feedbackCount > 0)
            {
                throw new InvalidOperationException($"该二级分类已被 {feedbackCount} 条客户反馈精选使用，请先调整或删除对应反馈后再删除分类。");
            }

            primary.Children.RemoveAll(item => string.Equals(item.Id, child.Id, StringComparison.OrdinalIgnoreCase));
            state.TeaTreatmentSolutions.RemoveAll(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase));
            state.WellnessClassArticles.RemoveAll(item => string.Equals(item.SecondaryCategoryId, child.Id, StringComparison.OrdinalIgnoreCase));
            NormalizeSecondaryCategories(primary);
            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "secondary-category.delete", new()
            {
                ["primaryCategoryId"] = primary.Id,
                ["secondaryCategoryId"] = child.Id
            });
            return 0;
        });
    }

    public async Task<TeaTreatmentSolution> CreateTeaTreatmentSolutionAsync(string secondaryCategoryId, TeaTreatmentSolutionUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var child = FindSecondaryCategory(state, secondaryCategoryId);
            var product = ValidateTeaTreatmentSolutionProduct(state, child.Id, request.ProductId);
            var now = DateTime.UtcNow;
            var solution = new TeaTreatmentSolution
            {
                Id = NextId(state, "teaTreatmentSolution", "tea-solution-"),
                SecondaryCategoryId = child.Id,
                ProductId = product.Id,
                ImageUrl = NormalizeImageUrl(request.ImageUrl, "解决方案图片"),
                Name = NormalizeTeaTreatmentSolutionName(request.Name),
                Description = NormalizeLimitedText(request.Description, 300, "解决方案描述"),
                Days = NormalizeTeaTreatmentSolutionDays(request.Days),
                Price = NormalizeTeaTreatmentSolutionPrice(request.Price),
                Tags = NormalizeTeaTreatmentSolutionTags(request.Tags),
                SortOrder = request.SortOrder ?? NextTeaTreatmentSolutionSortOrder(state, child.Id),
                Active = request.Active ?? true,
                CreatedAt = now,
                UpdatedAt = now
            };

            state.TeaTreatmentSolutions.Add(solution);
            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "tea-solution.create", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["solutionId"] = solution.Id
            });
            return solution;
        });
    }

    public async Task<TeaTreatmentSolution> UpdateTeaTreatmentSolutionAsync(string solutionId, TeaTreatmentSolutionUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var solution = FindTeaTreatmentSolution(state, solutionId);
            var child = FindSecondaryCategory(state, solution.SecondaryCategoryId);
            var product = ValidateTeaTreatmentSolutionProduct(state, child.Id, request.ProductId);

            solution.ProductId = product.Id;
            solution.ImageUrl = NormalizeImageUrl(request.ImageUrl, "解决方案图片");
            solution.Name = NormalizeTeaTreatmentSolutionName(request.Name);
            solution.Description = NormalizeLimitedText(request.Description, 300, "解决方案描述");
            solution.Days = NormalizeTeaTreatmentSolutionDays(request.Days);
            solution.Price = NormalizeTeaTreatmentSolutionPrice(request.Price);
            solution.Tags = NormalizeTeaTreatmentSolutionTags(request.Tags);
            solution.SortOrder = request.SortOrder ?? solution.SortOrder;
            solution.Active = request.Active ?? solution.Active;
            solution.UpdatedAt = DateTime.UtcNow;

            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "tea-solution.update", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["solutionId"] = solution.Id
            });
            return solution;
        });
    }

    public async Task<TeaTreatmentSolution> ToggleTeaTreatmentSolutionAsync(string solutionId, ToggleTeaTreatmentSolutionRequest request)
    {
        return await MutateAsync(state =>
        {
            var solution = FindTeaTreatmentSolution(state, solutionId);
            solution.Active = request.Active;
            solution.UpdatedAt = DateTime.UtcNow;
            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "tea-solution.toggle", new()
            {
                ["secondaryCategoryId"] = solution.SecondaryCategoryId,
                ["solutionId"] = solution.Id,
                ["active"] = request.Active.ToString()
            });
            return solution;
        });
    }

    public async Task DeleteTeaTreatmentSolutionAsync(string solutionId)
    {
        await MutateAsync(state =>
        {
            var solution = FindTeaTreatmentSolution(state, solutionId);
            state.TeaTreatmentSolutions.RemoveAll(item => string.Equals(item.Id, solution.Id, StringComparison.OrdinalIgnoreCase));
            foreach (var article in state.WellnessClassArticles)
            {
                article.RelatedSolutionIds = article.RelatedSolutionIds
                    .Where(item => !string.Equals(item, solution.Id, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            NormalizeTeaTreatmentSolutions(state);
            AddLog(state, "tea-solution.delete", new()
            {
                ["secondaryCategoryId"] = solution.SecondaryCategoryId,
                ["solutionId"] = solution.Id
            });
            return 0;
        });
    }

    public async Task<object> GetAdminWellnessClassesAsync(string? query, string? primaryCategoryId, bool? active, bool? featured, bool? bannerFeatured, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        NormalizeWellnessClassArticles(state);
        var normalizedQuery = query?.Trim() ?? string.Empty;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);

        var items = state.WellnessClassArticles.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            items = items.Where(item =>
                item.Title.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.Summary.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.AuthorName.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(primaryCategoryId))
        {
            items = items.Where(item => string.Equals(item.PrimaryCategoryId, primaryCategoryId, StringComparison.OrdinalIgnoreCase));
        }
        if (active.HasValue) items = items.Where(item => item.Active == active.Value);
        if (featured.HasValue) items = items.Where(item => item.Featured == featured.Value);
        if (bannerFeatured.HasValue) items = items.Where(item => item.BannerFeatured == bannerFeatured.Value);

        var ordered = items
            .OrderBy(item => item.SortOrder)
            .ThenByDescending(item => item.PublishedAt)
            .ThenByDescending(item => item.CreatedAt)
            .ToList();
        var total = ordered.Count;
        var pageItems = ordered.Skip((page - 1) * pageSize).Take(pageSize).Select(item => MapWellnessClassArticle(state, item, includeDetail: true)).ToList();
        var productMediaLookup = BuildProductMediaLookup(state);

        return new
        {
            Items = pageItems,
            TotalCount = total,
            Page = page,
            PageSize = pageSize,
            Categories = state.Categories.OrderBy(item => item.SortOrder).Select(MapFeedbackCategoryOption).ToList(),
            TeaSolutions = state.TeaTreatmentSolutions
                .OrderBy(item => item.SecondaryCategoryId)
                .ThenBy(item => item.SortOrder)
                .Select(item => MapTeaTreatmentSolution(state, productMediaLookup, item))
                .ToList()
        };
    }

    public async Task<object> GetMemberWellnessClassesAsync(string? primaryCategoryId, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        NormalizeWellnessClassArticles(state);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 50);
        var items = state.WellnessClassArticles
            .Where(item => item.Active && item.PublishedAt <= DateTime.UtcNow);
        if (!string.IsNullOrWhiteSpace(primaryCategoryId))
        {
            items = items.Where(item => string.Equals(item.PrimaryCategoryId, primaryCategoryId, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = items
            .OrderBy(item => item.SortOrder)
            .ThenByDescending(item => item.PublishedAt)
            .ThenByDescending(item => item.CreatedAt)
            .ToList();

        return new
        {
            Categories = state.Categories.Where(item => item.Active).OrderBy(item => item.SortOrder).Select(MapFeedbackCategoryOption).ToList(),
            Banners = ordered.Where(item => item.BannerFeatured).Take(5).Select(item => MapWellnessClassArticle(state, item, includeDetail: false)).ToList(),
            Featured = ordered.Where(item => item.Featured).Take(8).Select(item => MapWellnessClassArticle(state, item, includeDetail: false)).ToList(),
            Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).Select(item => MapWellnessClassArticle(state, item, includeDetail: false)).ToList(),
            TotalCount = ordered.Count,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<object> GetMemberWellnessClassDetailAsync(string articleId)
    {
        var state = await store.LoadAsync();
        var article = state.WellnessClassArticles.FirstOrDefault(item =>
            item.Active &&
            string.Equals(item.Id, articleId, StringComparison.OrdinalIgnoreCase) &&
            item.PublishedAt <= DateTime.UtcNow)
            ?? throw new KeyNotFoundException();

        return new
        {
            Article = MapWellnessClassArticle(state, article, includeDetail: true),
            RelatedSolutions = ResolveWellnessRelatedSolutions(state, article),
            Recommendations = state.WellnessClassArticles
                .Where(item => item.Active && !string.Equals(item.Id, article.Id, StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(item.SecondaryCategoryId, article.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(item.PrimaryCategoryId, article.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(item => item.SortOrder)
                .ThenByDescending(item => item.PublishedAt)
                .Take(6)
                .Select(item => MapWellnessClassArticle(state, item, includeDetail: false))
                .ToList()
        };
    }

    public async Task<object> IncrementWellnessClassViewAsync(string articleId)
    {
        return await MutateAsync(state =>
        {
            var article = FindWellnessClassArticle(state, articleId);
            article.ViewCount = Math.Max(0, article.ViewCount) + 1;
            article.UpdatedAt = DateTime.UtcNow;
            return new { article.Id, article.ViewCount };
        });
    }

    public async Task<WellnessClassArticle> CreateWellnessClassArticleAsync(WellnessClassArticleUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var now = DateTime.UtcNow;
            var article = new WellnessClassArticle
            {
                Id = NextId(state, "wellnessClassArticle", "wellness-class-"),
                CreatedAt = now
            };
            ApplyWellnessClassArticleRequest(state, article, request, now);
            state.WellnessClassArticles.Add(article);
            NormalizeWellnessClassArticles(state);
            AddLog(state, "wellness-class.create", new() { ["articleId"] = article.Id });
            return article;
        });
    }

    public async Task<WellnessClassArticle> UpdateWellnessClassArticleAsync(string articleId, WellnessClassArticleUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var article = FindWellnessClassArticle(state, articleId);
            ApplyWellnessClassArticleRequest(state, article, request, DateTime.UtcNow);
            NormalizeWellnessClassArticles(state);
            AddLog(state, "wellness-class.update", new() { ["articleId"] = article.Id });
            return article;
        });
    }

    public async Task<WellnessClassArticle> ToggleWellnessClassArticleAsync(string articleId, ToggleWellnessClassArticleRequest request)
    {
        return await MutateAsync(state =>
        {
            var article = FindWellnessClassArticle(state, articleId);
            article.Active = request.Active;
            article.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "wellness-class.toggle", new() { ["articleId"] = article.Id, ["active"] = request.Active.ToString() });
            return article;
        });
    }

    public async Task DeleteWellnessClassArticleAsync(string articleId)
    {
        await MutateAsync(state =>
        {
            var article = FindWellnessClassArticle(state, articleId);
            state.WellnessClassArticles.RemoveAll(item => string.Equals(item.Id, article.Id, StringComparison.OrdinalIgnoreCase));
            AddLog(state, "wellness-class.delete", new() { ["articleId"] = article.Id });
            return 0;
        });
    }

    public async Task<CommonSymptom> CreateCommonSymptomAsync(string secondaryCategoryId, CommonSymptomUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var child = FindSecondaryCategory(state, secondaryCategoryId);
            ValidateCommonSymptomName(request.Name);

            if (child.CommonSymptoms.Any(item => string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前二级症候下已存在同名常见症状。");
            }

            var symptom = new CommonSymptom
            {
                Id = NextId(state, "commonSymptom", "common-"),
                SecondaryCategoryId = child.Id,
                Name = request.Name.Trim(),
                Active = request.Active ?? true,
                SortOrder = request.SortOrder ?? NextCommonSymptomSortOrder(child),
                Remark = NormalizeLimitedText(request.Remark, 300, "常见症状备注"),
                IsUniqueDiagnosis = request.IsUniqueDiagnosis ?? false
            };

            child.CommonSymptoms.Add(symptom);
            NormalizeCommonSymptoms(child);
            AddLog(state, "common-symptom.create", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["commonSymptomId"] = symptom.Id
            });
            return symptom;
        });
    }

    public async Task<CommonSymptom> UpdateCommonSymptomAsync(string commonSymptomId, CommonSymptomUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            ValidateCommonSymptomName(request.Name);
            var (child, symptom) = FindCommonSymptom(state, commonSymptomId);
            var originalChild = child;
            var targetChild = FindSecondaryCategory(state, request.SecondaryCategoryId);

            if (!string.Equals(targetChild.Id, child.Id, StringComparison.OrdinalIgnoreCase))
            {
                child.CommonSymptoms.RemoveAll(item => item.Id == symptom.Id);
                targetChild.CommonSymptoms.Add(symptom);
                child = targetChild;
            }

            if (child.CommonSymptoms.Any(item =>
                    item.Id != symptom.Id &&
                    string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前二级症候下已存在同名常见症状。");
            }

            symptom.SecondaryCategoryId = child.Id;
            symptom.Name = request.Name.Trim();
            symptom.Active = request.Active ?? symptom.Active;
            symptom.SortOrder = request.SortOrder ?? symptom.SortOrder;
            symptom.Remark = NormalizeLimitedText(request.Remark, 300, "常见症状备注");
            symptom.IsUniqueDiagnosis = request.IsUniqueDiagnosis ?? symptom.IsUniqueDiagnosis;

            NormalizeCommonSymptoms(child);
            if (!string.Equals(originalChild.Id, child.Id, StringComparison.OrdinalIgnoreCase))
            {
                NormalizeCommonSymptoms(originalChild);
            }
            AddLog(state, "common-symptom.update", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["commonSymptomId"] = symptom.Id
            });
            return symptom;
        });
    }

    public async Task<CommonSymptom> ToggleCommonSymptomAsync(string commonSymptomId, ToggleCommonSymptomRequest request)
    {
        return await MutateAsync(state =>
        {
            var (child, symptom) = FindCommonSymptom(state, commonSymptomId);
            symptom.Active = request.Active;
            NormalizeCommonSymptoms(child);
            AddLog(state, "common-symptom.toggle", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["commonSymptomId"] = symptom.Id,
                ["active"] = request.Active.ToString()
            });
            return symptom;
        });
    }

    public async Task DeleteCommonSymptomAsync(string commonSymptomId)
    {
        await MutateAsync(state =>
        {
            var (child, symptom) = FindCommonSymptom(state, commonSymptomId);
            child.CommonSymptoms.RemoveAll(item => item.Id == symptom.Id);
            NormalizeCommonSymptoms(child);
            AddLog(state, "common-symptom.delete", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["commonSymptomId"] = symptom.Id
            });
            return 0;
        });
    }

    public async Task<ExtraSymptom> CreateExtraSymptomAsync(string secondaryCategoryId, ExtraSymptomUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            var child = FindSecondaryCategory(state, secondaryCategoryId);
            ValidateExtraSymptomName(request.Name);

            if (child.ExtraSymptoms.Any(item => string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前二级症候下已存在同名附加症状。");
            }

            var symptom = new ExtraSymptom
            {
                Id = NextId(state, "extraSymptom", "extra-"),
                SecondaryCategoryId = child.Id,
                Name = request.Name.Trim(),
                Active = request.Active ?? true,
                SortOrder = request.SortOrder ?? NextExtraSymptomSortOrder(child),
                Remark = NormalizeLimitedText(request.Remark, 300, "附加症状备注")
            };

            child.ExtraSymptoms.Add(symptom);
            NormalizeExtraSymptoms(child);
            AddLog(state, "extra-symptom.create", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["extraSymptomId"] = symptom.Id
            });
            return symptom;
        });
    }

    public async Task<ExtraSymptom> UpdateExtraSymptomAsync(string extraSymptomId, ExtraSymptomUpsertRequest request)
    {
        return await MutateAsync(state =>
        {
            ValidateExtraSymptomName(request.Name);
            var (child, symptom) = FindExtraSymptom(state, extraSymptomId);
            var originalChild = child;
            var targetChild = FindSecondaryCategory(state, request.SecondaryCategoryId);

            if (!string.Equals(targetChild.Id, child.Id, StringComparison.OrdinalIgnoreCase))
            {
                child.ExtraSymptoms.RemoveAll(item => item.Id == symptom.Id);
                targetChild.ExtraSymptoms.Add(symptom);
                child = targetChild;
            }

            if (child.ExtraSymptoms.Any(item =>
                    item.Id != symptom.Id &&
                    string.Equals(item.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("当前二级症候下已存在同名附加症状。");
            }

            symptom.SecondaryCategoryId = child.Id;
            symptom.Name = request.Name.Trim();
            symptom.Active = request.Active ?? symptom.Active;
            symptom.SortOrder = request.SortOrder ?? symptom.SortOrder;
            symptom.Remark = NormalizeLimitedText(request.Remark, 300, "附加症状备注");

            NormalizeExtraSymptoms(child);
            if (!string.Equals(originalChild.Id, child.Id, StringComparison.OrdinalIgnoreCase))
            {
                NormalizeExtraSymptoms(originalChild);
            }
            AddLog(state, "extra-symptom.update", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["extraSymptomId"] = symptom.Id
            });
            return symptom;
        });
    }

    public async Task<ExtraSymptom> ToggleExtraSymptomAsync(string extraSymptomId, ToggleExtraSymptomRequest request)
    {
        return await MutateAsync(state =>
        {
            var (child, symptom) = FindExtraSymptom(state, extraSymptomId);
            symptom.Active = request.Active;
            NormalizeExtraSymptoms(child);
            AddLog(state, "extra-symptom.toggle", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["extraSymptomId"] = symptom.Id,
                ["active"] = request.Active.ToString()
            });
            return symptom;
        });
    }

    public async Task DeleteExtraSymptomAsync(string extraSymptomId)
    {
        await MutateAsync(state =>
        {
            var (child, symptom) = FindExtraSymptom(state, extraSymptomId);
            child.ExtraSymptoms.RemoveAll(item => item.Id == symptom.Id);
            var productLinkCount = 0;
            foreach (var product in state.Products)
            {
                var beforeCount = product.ExtraSymptomIds.Count;
                product.ExtraSymptomIds = product.ExtraSymptomIds
                    .Where(item => !string.Equals(item, symptom.Id, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                productLinkCount += beforeCount - product.ExtraSymptomIds.Count;
            }

            NormalizeExtraSymptoms(child);
            AddLog(state, "extra-symptom.delete", new()
            {
                ["secondaryCategoryId"] = child.Id,
                ["extraSymptomId"] = symptom.Id,
                ["productLinkCount"] = productLinkCount.ToString()
            });
            return 0;
        });
    }

    public async Task<Member> UpdateMemberLevelAsync(string memberId, UpdateMemberLevelRequest request)
    {
        return await MutateAsync(state =>
        {
            var level = ResolveMembershipLevel(state, request.LevelKey);
            var member = state.Members.FirstOrDefault(item => item.Id == memberId) ?? throw new KeyNotFoundException();
            var beforeLevel = ResolveMembershipLevel(state, member.LevelKey);
            member.LevelKey = level.Key;
            AddLog(state, "member.level.update", new()
            {
                ["memberId"] = memberId,
                ["memberName"] = member.Name,
                ["operatorName"] = NormalizeOperatorName(request.OperatorName),
                ["operatorId"] = NormalizeOptionalText(request.OperatorId),
                ["beforeLevelKey"] = beforeLevel.Key,
                ["beforeLevelLabel"] = beforeLevel.Label,
                ["afterLevelKey"] = level.Key,
                ["afterLevelLabel"] = level.Label,
                ["remark"] = NormalizeOptionalText(request.Remark)
            });
            return member;
        });
    }

    public async Task<List<MembershipLevel>> SaveMembershipLevelsAsync(SaveMembershipLevelsRequest request)
    {
        if (request.Levels is null || request.Levels.Count == 0)
        {
            throw new InvalidOperationException("请至少保留一个会员等级。");
        }

        return await MutateAsync(state =>
        {
            var normalized = request.Levels
                .Where(item => !string.IsNullOrWhiteSpace(item.Key))
                .Select((item, index) => new MembershipLevel
                {
                    Key = item.Key.Trim(),
                    Label = string.IsNullOrWhiteSpace(item.Label) ? item.Key.Trim() : item.Label.Trim(),
                    Benefits = item.Benefits?.Trim() ?? string.Empty,
                    SortOrder = item.SortOrder ?? index + 1,
                    Discounts = NormalizeDiscounts(item.Discounts)
                })
                .OrderBy(item => item.SortOrder)
                .ToList();

            if (!normalized.Any(item => item.Key == "standard"))
            {
                throw new InvalidOperationException("必须保留 standard 默认等级。");
            }

            state.MembershipLevels = normalized;
            foreach (var member in state.Members)
            {
                if (!state.MembershipLevels.Any(item => string.Equals(item.Key, member.LevelKey, StringComparison.OrdinalIgnoreCase)))
                {
                    member.LevelKey = "standard";
                }
            }

            AddLog(state, "membership.levels.save", new()
            {
                ["count"] = normalized.Count.ToString()
            });

            return state.MembershipLevels.OrderBy(item => item.SortOrder).ToList();
        });
    }

    public async Task<List<MembershipLevel>> GetMembershipLevelsAsync()
    {
        var state = await store.LoadAsync();
        return state.MembershipLevels
            .OrderBy(item => item.SortOrder)
            .ToList();
    }

    public async Task<List<SearchHotKeyword>> GetSearchHotKeywordsAsync()
    {
        var state = await store.LoadAsync();
        return state.SearchHotKeywords
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Keyword)
            .ToList();
    }

    public async Task<List<SearchHotKeyword>> SaveSearchHotKeywordsAsync(SaveSearchHotKeywordsRequest request)
    {
        var source = request.Keywords ?? [];
        return await MutateAsync(state =>
        {
            var normalized = source
                .Select((item, index) => new SearchHotKeyword
                {
                    Id = string.IsNullOrWhiteSpace(item.Id) ? NextId(state, "searchHotKeyword", "search-hot-") : item.Id.Trim(),
                    Keyword = NormalizeSearchHotKeyword(item.Keyword),
                    SortOrder = item.SortOrder is > 0 ? item.SortOrder.Value : index + 1,
                    Active = item.Active ?? true,
                    UpdatedAt = DateTime.UtcNow
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Keyword))
                .ToList();

            var duplicated = normalized
                .GroupBy(item => item.Keyword, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicated is not null)
            {
                throw new InvalidOperationException($"热门词“{duplicated.Key}”重复，请调整后再保存。");
            }

            state.SearchHotKeywords = normalized
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Keyword)
                .ToList();

            AddLog(state, "search-hot-keywords.save", new()
            {
                ["count"] = state.SearchHotKeywords.Count.ToString()
            });

            return state.SearchHotKeywords;
        });
    }

    public object GetQiniuConfig() => qiniuStorage.GetClientConfig();

    public object GetQiniuUploadToken(QiniuUploadTokenRequest request)
        => qiniuStorage.CreateUploadToken(request.SessionId, request.Type, request.Extension);

    public async Task<object> GetSessionChatMessagesAsync(string sessionId, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        if (!state.Sessions.Any(item => string.Equals(item.Id, sessionId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        return await store.GetSessionChatMessagesAsync(sessionId, page, pageSize);
    }

    public async Task<object> GetMemberOnlineChatMessagesAsync(string memberId, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        if (!state.Members.Any(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        return await store.GetMemberOnlineChatMessagesAsync(memberId, page, pageSize);
    }

    public object GetSessionChatUploadToken(string sessionId, QiniuUploadTokenRequest request)
    {
        var type = string.IsNullOrWhiteSpace(request.Type) ? "chat" : $"chat-{request.Type}";
        return qiniuStorage.CreateUploadToken(sessionId, type, request.Extension);
    }

    public async Task<SessionChatMessage> AddSessionChatMessageAsync(string sessionId, ChatMessageCreateRequest request)
    {
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
        if (!string.Equals(session.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("当前会话不是在线客服会话。");
        }

        if (session.Status is not ("queued" or "active"))
        {
            throw new InvalidOperationException("当前客服会话已结束，不能继续发送消息。");
        }

        var senderRole = request.SenderRole?.Trim().ToLowerInvariant() ?? string.Empty;
        if (senderRole == "member")
        {
            if (!string.Equals(session.MemberId, request.SenderId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会员无权发送该会话消息。");
            }
        }
        else if (senderRole == "consultant")
        {
            if (string.IsNullOrWhiteSpace(session.ConsultantId) ||
                !string.Equals(session.ConsultantId, request.SenderId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前顾问无权发送该会话消息。");
            }
        }
        else
        {
            throw new InvalidOperationException("发送方角色仅支持会员或顾问。");
        }

        SessionChatMessage message;
        await _gate.WaitAsync();
        try
        {
            message = await store.AddSessionChatMessageAsync(sessionId, request);
        }
        finally
        {
            _gate.Release();
        }

        await realtimeNotifier.NotifyChatMessageAsync(sessionId, message);
        await realtimeNotifier.NotifyConsultantQueueChangedAsync(sessionId, session.MemberId);
        await realtimeNotifier.NotifyMemberDashboardChangedAsync(session.MemberId, sessionId);
        return message;
    }

    public async Task<object> MarkSessionChatReadAsync(string sessionId, ChatReadRequest request)
    {
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
        var readerRole = request.ReaderRole?.Trim().ToLowerInvariant() ?? string.Empty;
        if (readerRole == "member")
        {
            if (!string.Equals(session.MemberId, request.ReaderId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前会员无权标记该会话消息。");
            }
        }
        else if (readerRole == "consultant")
        {
            if (!string.Equals(session.ConsultantId, request.ReaderId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前顾问无权标记该会话消息。");
            }
        }
        else
        {
            throw new InvalidOperationException("阅读方角色仅支持会员或顾问。");
        }

        var readAt = await store.MarkSessionChatReadAsync(sessionId, request.ReaderRole, request.ReaderId);
        await realtimeNotifier.NotifyChatReadAsync(sessionId, readerRole, request.ReaderId, readAt);
        return new { ReadAt = readAt };
    }

    public async Task<object> SubmitPlanAsync(string sessionId, PlanRequest request)
    {
        (TherapyPlan Plan, PaymentOrder Payment) result;
        await _gate.WaitAsync();
        try
        {
            result = await store.SubmitPlanDirectAsync(sessionId, request);
        }
        finally
        {
            _gate.Release();
        }

        await SendOnlineChatPlanCardAsync(sessionId, result.Plan, result.Payment);
        await NotifySessionChangedAsync(sessionId, notifyConsultants: true);
        return new { Plan = result.Plan, Payment = result.Payment };
    }

    private async Task SendOnlineChatPlanCardAsync(string sessionId, TherapyPlan plan, PaymentOrder payment)
    {
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => string.Equals(item.Id, sessionId, StringComparison.OrdinalIgnoreCase));
        if (session is null || !string.Equals(session.ServiceMode, "online_chat", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        SessionChatMessage message;
        await _gate.WaitAsync();
        try
        {
            message = await store.AddSessionChatMessageAsync(sessionId, new ChatMessageCreateRequest(
                "system",
                "system",
                "plan_card",
                "顾问已生成调理方案",
                null,
                plan.Id,
                payment.Id));
        }
        finally
        {
            _gate.Release();
        }

        await realtimeNotifier.NotifyChatMessageAsync(sessionId, message);
        await realtimeNotifier.NotifyMemberDashboardChangedAsync(session.MemberId, sessionId);
    }

    public async Task<object> PayAsync(string paymentId, string memberId, bool useWalletBalance)
    {
        (PaymentOrder Payment, FulfillmentOrder Fulfillment) result;
        await _gate.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            result = await store.PayDirectAsync(paymentId, memberId, state.PaymentSettings.WalletPaymentEnabled && useWalletBalance);
        }
        finally
        {
            _gate.Release();
        }

        await realtimeNotifier.NotifyMemberDashboardChangedAsync(memberId, result.Payment.SessionId);
        await realtimeNotifier.NotifyConsultantSessionChangedAsync(result.Payment.SessionId, memberId);
        await realtimeNotifier.NotifyConsultantQueueChangedAsync(result.Payment.SessionId, memberId);

        return new { Payment = result.Payment, Fulfillment = result.Fulfillment };
    }

    public async Task<object> RefundAsync(string paymentId, string? reason)
    {
        (PaymentOrder Payment, FulfillmentOrder? Fulfillment, WalletAccount WalletAccount, WalletTransaction WalletTransaction) result;
        await _gate.WaitAsync();
        try
        {
            result = await store.RefundPaymentDirectAsync(paymentId, reason);
        }
        finally
        {
            _gate.Release();
        }

        if (!string.IsNullOrWhiteSpace(result.Payment.SessionId))
        {
            await realtimeNotifier.NotifyMemberDashboardChangedAsync(result.Payment.MemberId, result.Payment.SessionId);
            await realtimeNotifier.NotifyConsultantSessionChangedAsync(result.Payment.SessionId, result.Payment.MemberId);
            await realtimeNotifier.NotifyConsultantQueueChangedAsync(result.Payment.SessionId, result.Payment.MemberId);
        }

        return new
        {
            Payment = result.Payment,
            Fulfillment = result.Fulfillment,
            Wallet = new
            {
                result.WalletAccount.Id,
                result.WalletAccount.MemberId,
                result.WalletAccount.AvailableBalance,
                result.WalletAccount.TotalInAmount,
                result.WalletAccount.TotalOutAmount,
                result.WalletAccount.UpdatedAt
            },
            Transaction = MapWalletTransaction(result.WalletTransaction)
        };
    }

    public async Task<FulfillmentOrder> ShipAsync(string fulfillmentId, ShipmentRequest request)
    {
        FulfillmentOrder fulfillment;
        await _gate.WaitAsync();
        try
        {
            fulfillment = await store.ShipDirectAsync(fulfillmentId, request);
        }
        finally
        {
            _gate.Release();
        }

        if (!string.IsNullOrWhiteSpace(fulfillment.SessionId))
        {
            await NotifySessionChangedAsync(fulfillment.SessionId, notifyConsultants: false);
        }

        return fulfillment;
    }

    public async Task<FulfillmentOrder> DeliverAsync(string fulfillmentId)
    {
        FulfillmentOrder fulfillment;
        await _gate.WaitAsync();
        try
        {
            fulfillment = await store.DeliverDirectAsync(fulfillmentId);
        }
        finally
        {
            _gate.Release();
        }

        if (!string.IsNullOrWhiteSpace(fulfillment.SessionId))
        {
            await NotifySessionChangedAsync(fulfillment.SessionId, notifyConsultants: false);
        }

        return fulfillment;
    }

    public async Task<object> GetAssetsAsync(string sessionId)
    {
        var state = await store.LoadAsync();
        return new { MediaAssets = state.MediaAssets.Where(item => item.SessionId == sessionId).ToList() };
    }

    public async Task<object> GetMemberTherapyDiaryAsync(string memberId, string? sessionId, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var availableSessions = GetDiaryAvailableSessions(state, memberId).ToList();

        if (!string.IsNullOrWhiteSpace(sessionId) &&
            !availableSessions.Any(item => string.Equals(item.Id, sessionId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("当前调理记录不可发布随访动态。");
        }

        var query = state.TherapyDiaryPosts
            .Where(item => !IsSoftDeleted(item.Status, item.DeletedAt))
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            query = query.Where(item => string.Equals(item.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).ToList();
        var totalCount = ordered.Count;
        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(post => MapTherapyDiaryPost(state, post))
            .ToList();

        return new
        {
            Member = MapDiaryMember(member),
            Sessions = availableSessions.Select(session => MapDiarySession(state, session)).ToList(),
            Items = items,
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount)
        };
    }

    public async Task<object> CreateMemberTherapyDiaryPostAsync(TherapyDiaryPostRequest request)
    {
        var post = await MutateAsync(async state =>
        {
            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, request.MemberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            var session = state.Sessions.FirstOrDefault(item => string.Equals(item.Id, request.SessionId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (!string.Equals(session.MemberId, member.Id, StringComparison.OrdinalIgnoreCase) || !IsDiaryEligibleSession(session))
            {
                throw new InvalidOperationException("请选择可跟进的调理记录。");
            }

            var contentText = NormalizeLimitedText(request.ContentText, 1000, "调理日记文字");
            var attachmentRequests = (request.Attachments ?? [])
                .Where(item => !string.IsNullOrWhiteSpace(item.DataUrl))
                .ToList();

            if (string.IsNullOrWhiteSpace(contentText) && attachmentRequests.Count == 0)
            {
                throw new InvalidOperationException("请至少填写文字，或上传图片、视频、语音中的一种。");
            }

            var now = DateTime.UtcNow;
            var createdPost = new TherapyDiaryPost
            {
                Id = NextId(state, "therapyDiaryPost", "diary-post-"),
                MemberId = member.Id,
                SessionId = session.Id,
                ContentText = contentText,
                Visibility = "member_consultant",
                Status = "published",
                CreatedAt = now,
                UpdatedAt = now
            };
            state.TherapyDiaryPosts.Add(createdPost);

            for (var index = 0; index < attachmentRequests.Count; index++)
            {
                var attachmentRequest = attachmentRequests[index];
                var normalizedType = NormalizeDiaryAttachmentType(attachmentRequest.Type);
                var storageUrl = NormalizeLimitedText(
                    await SaveDiaryAttachmentFileAsync(createdPost.Id, normalizedType, attachmentRequest.DataUrl),
                    500,
                    "调理日记附件地址");
                state.TherapyDiaryAttachments.Add(new TherapyDiaryAttachment
                {
                    Id = NextId(state, "therapyDiaryAttachment", "diary-attachment-"),
                    PostId = createdPost.Id,
                    Type = normalizedType,
                    StorageUrl = storageUrl,
                    SortOrder = index + 1,
                    DurationSeconds = attachmentRequest.DurationSeconds,
                    CreatedAt = now
                });
            }

            AddLog(state, "therapyDiary.post.create", new()
            {
                ["memberId"] = member.Id,
                ["sessionId"] = session.Id,
                ["postId"] = createdPost.Id
            });

            return createdPost;
        });

        var state = await store.LoadAsync();
        return new { Post = MapTherapyDiaryPost(state, state.TherapyDiaryPosts.First(item => item.Id == post.Id)) };
    }

    public async Task<object> AddTherapyDiaryCommentAsync(string postId, TherapyDiaryCommentRequest request)
    {
        var comment = await MutateAsync(state =>
        {
            var post = state.TherapyDiaryPosts.FirstOrDefault(item => string.Equals(item.Id, postId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            if (IsSoftDeleted(post.Status, post.DeletedAt))
            {
                throw new InvalidOperationException("该动态已删除，不能继续回复。");
            }

            var session = state.Sessions.FirstOrDefault(item => string.Equals(item.Id, post.SessionId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            var authorRole = NormalizeDiaryAuthorRole(request.AuthorRole);
            var authorId = NormalizeOptionalText(request.AuthorId);
            var contentText = NormalizeLimitedText(request.ContentText, 1000, "回复内容");
            if (string.IsNullOrWhiteSpace(authorId) || string.IsNullOrWhiteSpace(contentText))
            {
                throw new InvalidOperationException("回复人和回复内容不能为空。");
            }

            if (authorRole == "member" && !string.Equals(authorId, post.MemberId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("会员只能回复自己的调理日记。");
            }

            if (authorRole == "consultant" && !string.Equals(authorId, session.ConsultantId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("顾问只能回复自己接诊会员的调理日记。");
            }

            var created = new TherapyDiaryComment
            {
                Id = NextId(state, "therapyDiaryComment", "diary-comment-"),
                PostId = post.Id,
                AuthorRole = authorRole,
                AuthorId = authorId,
                ContentText = contentText,
                Status = "published",
                CreatedAt = DateTime.UtcNow
            };
            post.UpdatedAt = created.CreatedAt;
            state.TherapyDiaryComments.Add(created);
            AddLog(state, "therapyDiary.comment.create", new()
            {
                ["postId"] = post.Id,
                ["authorRole"] = authorRole,
                ["authorId"] = authorId
            });
            return created;
        });

        return new { Comment = comment };
    }

    public async Task<object> DeleteMemberTherapyDiaryPostAsync(string postId, string memberId)
    {
        var post = await MutateAsync(state =>
        {
            var item = state.TherapyDiaryPosts.FirstOrDefault(post => string.Equals(post.Id, postId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            if (!string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("只能删除自己的调理日记。");
            }

            var now = DateTime.UtcNow;
            item.Status = "deleted";
            item.DeletedAt = now;
            item.UpdatedAt = now;
            AddLog(state, "therapyDiary.post.delete", new() { ["postId"] = item.Id, ["memberId"] = memberId });
            return item;
        });

        return new { Post = post };
    }

    public async Task<object> GetConsultantTherapyDiaryAsync(string consultantId, string? query, bool unrepliedOnly, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        var consultant = state.Consultants.FirstOrDefault(item => string.Equals(item.Id, consultantId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var sessions = state.Sessions
            .Where(item => string.Equals(item.ConsultantId, consultant.Id, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        var keyword = NormalizeOptionalText(query);

        var posts = state.TherapyDiaryPosts
            .Where(item => !IsSoftDeleted(item.Status, item.DeletedAt))
            .Where(item => sessions.ContainsKey(item.SessionId));

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            posts = posts.Where(post =>
            {
                var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, post.MemberId, StringComparison.OrdinalIgnoreCase));
                var session = sessions.GetValueOrDefault(post.SessionId);
                return ContainsKeyword(post.ContentText, keyword)
                    || ContainsKeyword(member?.Name, keyword)
                    || ContainsKeyword(member?.Phone, keyword)
                    || ContainsKeyword(session?.SessionNo, keyword);
            });
        }

        if (unrepliedOnly)
        {
            posts = posts.Where(post => !state.TherapyDiaryComments.Any(comment =>
                string.Equals(comment.PostId, post.Id, StringComparison.OrdinalIgnoreCase) &&
                !IsSoftDeleted(comment.Status, comment.DeletedAt) &&
                string.Equals(comment.AuthorRole, "consultant", StringComparison.OrdinalIgnoreCase)));
        }

        var ordered = posts.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).ToList();
        var totalCount = ordered.Count;
        return new
        {
            Consultant = new { consultant.Id, consultant.Name, consultant.Account },
            Items = ordered
                .Skip((normalizedPage - 1) * normalizedPageSize)
                .Take(normalizedPageSize)
                .Select(post => MapTherapyDiaryPost(state, post))
                .ToList(),
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount)
        };
    }

    public async Task<MediaAsset> SaveAssetAsync(string sessionId, MediaRequest request)
        => await SaveAssetInternalAsync(sessionId, request, notifyConsultants: true);

    private async Task<MediaAsset> SaveAssetInternalAsync(string sessionId, MediaRequest request, bool notifyConsultants)
    {
        var asset = await MutateAsync(async state =>
        {
            var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
            var base64 = request.DataUrl[(request.DataUrl.IndexOf(',') + 1)..];
            var bytes = Convert.FromBase64String(base64);
            var ext = ResolveMediaExtension(request.Type, request.DataUrl);
            string storageUrl;
            var contentType = ResolveMediaContentType(request.Type, request.DataUrl);

            if (qiniuStorage.Enabled)
            {
                try
                {
                    var objectKey = qiniuStorage.BuildObjectKey(session.Id, request.Type, ext);
                    storageUrl = await qiniuStorage.UploadAsync(bytes, objectKey, contentType);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "会话媒体上传七牛失败。");
                    throw new InvalidOperationException("会话媒体上传七牛失败，请检查七牛配置或稍后重试。");
                }
            }
            else
            {
                var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "storage", "assets"));
                Directory.CreateDirectory(root);
                var fileName = $"{session.Id}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{request.Type}.{ext}";
                await File.WriteAllBytesAsync(Path.Combine(root, fileName), bytes);
                storageUrl = $"/storage/assets/{fileName}";
            }

            var media = new MediaAsset
            {
                Id = NextId(state, "media", "media-"),
                SessionId = session.Id,
                Type = NormalizeLimitedText(request.Type, 32, "媒体类型"),
                StorageUrl = NormalizeLimitedText(storageUrl, 500, "媒体地址"),
                CapturedAt = DateTime.UtcNow,
                OperatorId = request.OperatorId ?? "system"
            };
            state.MediaAssets.Add(media);
            if (request.Type is "recording" or "upload_video")
            {
                session.RecordingStatus = "completed";
            }

            AddLog(state, "media.upload", new() { ["sessionId"] = session.Id, ["mediaId"] = media.Id, ["type"] = request.Type });
            return media;
        });

        await NotifySessionChangedAsync(sessionId, notifyConsultants);
        return asset;
    }

    public async Task<MediaAsset> SaveExternalAssetAsync(string sessionId, ExternalMediaRequest request)
    {
        var asset = await MutateAsync(state =>
        {
            var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
            var media = new MediaAsset
            {
                Id = NextId(state, "media", "media-"),
                SessionId = session.Id,
                Type = NormalizeLimitedText(request.Type, 32, "媒体类型"),
                StorageUrl = NormalizeLimitedText(request.StorageUrl, 500, "媒体地址"),
                CapturedAt = DateTime.UtcNow,
                OperatorId = request.OperatorId ?? "system"
            };
            state.MediaAssets.Add(media);
            AddLog(state, "media.external", new() { ["sessionId"] = session.Id, ["mediaId"] = media.Id, ["type"] = request.Type });
            return media;
        });

        await NotifySessionChangedAsync(sessionId, notifyConsultants: true);
        return asset;
    }

    public async Task<object> AddSignalAsync(string sessionId, JsonElement body)
    {
        var payload = body.TryGetProperty("payload", out var payloadElement)
            ? JsonSerializer.Deserialize<Dictionary<string, object?>>(payloadElement.GetRawText(), _jsonOptions)
            : null;
        var request = new SignalDispatchRequest(
            body.GetProperty("fromRole").GetString() ?? string.Empty,
            body.GetProperty("toRole").GetString() ?? string.Empty,
            body.GetProperty("type").GetString() ?? string.Empty,
            payload);

        return await AddSignalAsync(sessionId, request);
    }

    public async Task<object> AddSignalAsync(string sessionId, SignalDispatchRequest request)
    {
        var message = await MutateAsync(state =>
        {
            var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId) ?? throw new KeyNotFoundException();
            var signalMessage = new SignalMessage
            {
                Id = NextId(state, "signal", "signal-"),
                Seq = state.SignalMessages.Count + 1,
                SessionId = session.Id,
                FromRole = request.FromRole,
                ToRole = request.ToRole,
                Type = request.Type,
                Payload = request.Payload ?? [],
                CreatedAt = DateTime.UtcNow
            };
            state.SignalMessages.Add(signalMessage);
            AddLog(state, "signal.dispatch", new()
            {
                ["sessionId"] = session.Id,
                ["signalId"] = signalMessage.Id,
                ["type"] = signalMessage.Type
            });
            return signalMessage;
        });

        if (request.Type.StartsWith("webrtc-", StringComparison.OrdinalIgnoreCase))
        {
            var stateValue = request.Payload is not null
                && request.Payload.TryGetValue("state", out var stateObject)
                && stateObject is not null
                    ? stateObject.ToString()
                    : null;

            logger.LogInformation(
                "RTC signal {SignalType}: session {SessionId} from {FromRole} to {ToRole}{StateSuffix}",
                request.Type,
                sessionId,
                request.FromRole,
                request.ToRole,
                string.IsNullOrWhiteSpace(stateValue) ? string.Empty : $" state={stateValue}");
        }

        await realtimeNotifier.NotifySessionSignalChangedAsync(sessionId, message);
        return new { Message = message };
    }

    public async Task<object> GetSignalsAsync(string sessionId, string role, int afterSeq)
    {
        var state = await store.LoadAsync();
        return new
        {
            Messages = state.SignalMessages
                .Where(item => item.SessionId == sessionId && item.ToRole == role && item.Seq > afterSeq)
                .ToList()
        };
    }

    public async Task<object> GetAdminDashboardAsync(string? query)
    {
        var state = await store.LoadAsync();
        query ??= string.Empty;
        return new
        {
            Stats = new
            {
                Members = state.Members.Count,
                QueuedSessions = state.Sessions.Count(item => item.Status == "queued"),
                ActiveSessions = state.Sessions.Count(item => item.Status == "active"),
                PendingPayments = state.PaymentOrders.Count(item => item.Status == "pending"),
                PendingShipments = state.FulfillmentOrders.Count(item => item.Status == "paid_pending_ship"),
                Recordings = state.MediaAssets.Count(item => item.Type == "recording"),
                Screenshots = state.MediaAssets.Count(item => item.Type == "screenshot")
            },
            Members = state.Members
                .Where(item => string.IsNullOrWhiteSpace(query) || $"{item.Name} {item.Phone}".Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList(),
            Sessions = state.Sessions
                .Where(item =>
                {
                    if (string.IsNullOrWhiteSpace(query)) return true;
                    var member = state.Members.FirstOrDefault(member => member.Id == item.MemberId);
                    var consultant = state.Consultants.FirstOrDefault(consultant => consultant.Id == item.ConsultantId);
                    var text = $"{item.SessionNo} {member?.Name} {consultant?.Name}";
                    return text.Contains(query, StringComparison.OrdinalIgnoreCase);
                })
                .Select(item => Bundle(state, item))
                .Take(30)
                .ToList(),
            Payments = state.PaymentOrders.TakeLast(20).Reverse().ToList(),
            Categories = state.Categories,
            MembershipLevels = state.MembershipLevels.OrderBy(item => item.SortOrder).ToList()
        };
    }

    public async Task<object> GetMemberProfileAsync(string memberId)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => item.Id == memberId) ?? throw new KeyNotFoundException();
        var diaryPosts = state.TherapyDiaryPosts
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .Where(item => !IsSoftDeleted(item.Status, item.DeletedAt))
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Take(50)
            .Select(post => MapTherapyDiaryPost(state, post))
            .ToList();

        return new
        {
            Member = member,
            Sessions = state.Sessions
                .Where(item => item.MemberId == memberId)
                .OrderByDescending(item => item.QueuedAt)
                .Select(item => Bundle(state, item))
                .ToList(),
            TherapyDiaryPosts = diaryPosts
        };
    }

    public async Task<object> GetDiagnosisRecordManagementAsync(
        string? query,
        string? sessionStatus,
        string? serviceMode,
        DateTime? startTime,
        DateTime? endTime,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        var normalizedQuery = query?.Trim();
        var normalizedSessionStatus = sessionStatus?.Trim();
        var normalizedServiceMode = serviceMode?.Trim();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.Sessions
            .Where(session => state.DiagnosisRecords.Any(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase)))
            .Where(session =>
            {
                if (!string.IsNullOrWhiteSpace(normalizedSessionStatus) &&
                    !string.Equals(session.Status, normalizedSessionStatus, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(normalizedServiceMode) &&
                    !string.Equals(session.ServiceMode, normalizedServiceMode, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (startTime.HasValue && session.QueuedAt < startTime.Value)
                {
                    return false;
                }

                if (endTime.HasValue && session.QueuedAt > endTime.Value)
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(normalizedQuery))
                {
                    return true;
                }

                var member = state.Members.FirstOrDefault(item => item.Id == session.MemberId);
                var consultant = state.Consultants.FirstOrDefault(item => item.Id == session.ConsultantId);
                var diagnosis = state.DiagnosisRecords.FirstOrDefault(item => item.SessionId == session.Id);

                var searchText = string.Join(' ', new[]
                {
                    session.Id,
                    session.SessionNo,
                    session.Status,
                    session.ServiceMode,
                    member?.Id,
                    member?.Name,
                    member?.Phone,
                    consultant?.Name,
                    diagnosis?.PrimaryCategoryId,
                    diagnosis?.SecondaryCategoryId,
                    diagnosis?.ExtraSymptoms,
                    diagnosis?.OtherIssues,
                    diagnosis?.ConsultantNotes
                }.Where(value => !string.IsNullOrWhiteSpace(value)));

                return searchText.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase);
            })
            .OrderByDescending(item => item.QueuedAt)
            .ToList();

        var totalCount = records.Count;
        var pagedRecords = records
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => Bundle(state, item))
            .ToList();

        return new
        {
            Stats = new
            {
                TotalRecords = totalCount,
                ActiveSessions = records.Count(item => string.Equals(item.Status, "active", StringComparison.OrdinalIgnoreCase)),
                VideoSessions = records.Count(item => string.Equals(item.ServiceMode, "live_video", StringComparison.OrdinalIgnoreCase)),
                UploadSessions = records.Count(item => string.Equals(item.ServiceMode, "uploaded_media", StringComparison.OrdinalIgnoreCase))
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Categories = state.Categories,
            Records = pagedRecords
        };
    }

    public async Task<object> GetAdminOrderManagementAsync(
        string? query,
        string? paymentStatus,
        string? fulfillmentStatus,
        DateTime? startTime,
        DateTime? endTime,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        var normalizedQuery = query?.Trim();
        var normalizedPaymentStatus = paymentStatus?.Trim();
        var normalizedFulfillmentStatus = fulfillmentStatus?.Trim();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.Sessions
            .Where(session =>
                state.TherapyPlans.Any(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase)) &&
                (state.PaymentOrders.Any(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase)) ||
                 state.FulfillmentOrders.Any(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase))))
            .Where(session =>
            {
                var payment = state.PaymentOrders.FirstOrDefault(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase));
                var fulfillment = state.FulfillmentOrders.FirstOrDefault(item => string.Equals(item.SessionId, session.Id, StringComparison.OrdinalIgnoreCase));
                var member = state.Members.FirstOrDefault(item => item.Id == session.MemberId);

                if (!string.IsNullOrWhiteSpace(normalizedPaymentStatus) &&
                    !string.Equals(payment?.Status, normalizedPaymentStatus, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(normalizedFulfillmentStatus) &&
                    !string.Equals(fulfillment?.Status, normalizedFulfillmentStatus, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (startTime.HasValue && session.QueuedAt < startTime.Value)
                {
                    return false;
                }

                if (endTime.HasValue && session.QueuedAt > endTime.Value)
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(normalizedQuery))
                {
                    return true;
                }

                var searchText = string.Join(' ', new[]
                {
                    session.Id,
                    session.SessionNo,
                    session.ServiceMode,
                    member?.Id,
                    member?.Name,
                    member?.Phone,
                    payment?.Id,
                    payment?.Status,
                    fulfillment?.Id,
                    fulfillment?.Status,
                    fulfillment?.TrackingNo,
                    fulfillment?.Carrier
                }.Where(value => !string.IsNullOrWhiteSpace(value)));

                return searchText.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase);
            })
            .OrderByDescending(item => item.QueuedAt)
            .ToList();

        var totalCount = records.Count;
        var pagedRecords = records
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => Bundle(state, item))
            .ToList();

        return new
        {
            Stats = new
            {
                TotalOrders = totalCount,
                PaidOrders = records.Count(item =>
                    string.Equals(
                        state.PaymentOrders.FirstOrDefault(payment => string.Equals(payment.SessionId, item.Id, StringComparison.OrdinalIgnoreCase))?.Status,
                        "paid",
                        StringComparison.OrdinalIgnoreCase)),
                PendingShipments = records.Count(item =>
                    string.Equals(
                        state.FulfillmentOrders.FirstOrDefault(order => string.Equals(order.SessionId, item.Id, StringComparison.OrdinalIgnoreCase))?.Status,
                        "paid_pending_ship",
                        StringComparison.OrdinalIgnoreCase)),
                DeliveredOrders = records.Count(item =>
                    string.Equals(
                        state.FulfillmentOrders.FirstOrDefault(order => string.Equals(order.SessionId, item.Id, StringComparison.OrdinalIgnoreCase))?.Status,
                        "delivered",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        state.FulfillmentOrders.FirstOrDefault(order => string.Equals(order.SessionId, item.Id, StringComparison.OrdinalIgnoreCase))?.Status,
                        "completed",
                        StringComparison.OrdinalIgnoreCase))
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Records = pagedRecords
        };
    }

    public async Task<object> GetPromoterManagementAsync(string? query, int applicationPage, int applicationPageSize, int promoterPage, int promoterPageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        var (normalizedApplicationPage, normalizedApplicationPageSize) = NormalizePagination(applicationPage, applicationPageSize);
        var (normalizedPromoterPage, normalizedPromoterPageSize) = NormalizePagination(promoterPage, promoterPageSize);

        var members = state.Members
            .Where(item => string.IsNullOrWhiteSpace(query) || BuildPromotionSearchText(item).Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var promoters = members
            .Where(item => string.Equals(item.PromotionRole, "promoter", StringComparison.OrdinalIgnoreCase))
            .Select(item => new
            {
                Member = item,
                DirectMembers = state.Members.Count(child => string.Equals(child.ReferrerMemberId, item.Id, StringComparison.OrdinalIgnoreCase)),
                FrozenCommission = state.CommissionRecords
                    .Where(record => string.Equals(record.BeneficiaryMemberId, item.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(record.Status, "frozen", StringComparison.OrdinalIgnoreCase))
                    .Sum(record => record.Amount),
                SettleableCommission = state.CommissionRecords
                    .Where(record => string.Equals(record.BeneficiaryMemberId, item.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(record.Status, "settleable", StringComparison.OrdinalIgnoreCase))
                    .Sum(record => record.Amount)
            })
            .OrderByDescending(item => item.DirectMembers)
            .ThenBy(item => item.Member.Name)
            .ToList();

        var applications = state.PromotionApplications
            .Where(item =>
                string.Equals(item.ApplicationType, "promoter", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(query) || BuildPromotionSearchText(state.Members.FirstOrDefault(member => member.Id == item.MemberId), item).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                Application = item,
                Member = state.Members.FirstOrDefault(member => member.Id == item.MemberId)
            })
            .ToList();

        var pagedApplications = applications
            .Skip((normalizedApplicationPage - 1) * normalizedApplicationPageSize)
            .Take(normalizedApplicationPageSize)
            .ToList();
        var pagedPromoters = promoters
            .Skip((normalizedPromoterPage - 1) * normalizedPromoterPageSize)
            .Take(normalizedPromoterPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalPromoters = promoters.Count,
                PendingApplications = applications.Count(item => string.Equals(item.Application.Status, "pending", StringComparison.OrdinalIgnoreCase)),
                ActivePromoters = promoters.Count(item => string.Equals(item.Member.PromotionStatus, "active", StringComparison.OrdinalIgnoreCase))
            },
            ApplicationsPagination = BuildPagination(normalizedApplicationPage, normalizedApplicationPageSize, applications.Count),
            PromotersPagination = BuildPagination(normalizedPromoterPage, normalizedPromoterPageSize, promoters.Count),
            Applications = pagedApplications,
            Promoters = pagedPromoters,
            Members = members
        };
    }

    public async Task<object> GetCityAgentManagementAsync(string? query, int applicationPage, int applicationPageSize, int cityAgentPage, int cityAgentPageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        var (normalizedApplicationPage, normalizedApplicationPageSize) = NormalizePagination(applicationPage, applicationPageSize);
        var (normalizedCityAgentPage, normalizedCityAgentPageSize) = NormalizePagination(cityAgentPage, cityAgentPageSize);

        var members = state.Members
            .Where(item => string.IsNullOrWhiteSpace(query) || BuildPromotionSearchText(item).Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var cityAgents = members
            .Where(item => string.Equals(item.PromotionRole, "city_agent", StringComparison.OrdinalIgnoreCase))
            .Select(item => new
            {
                Member = item,
                CityMembers = state.Members.Count(child => string.Equals(child.CityAgentMemberId, item.Id, StringComparison.OrdinalIgnoreCase)),
                FrozenCommission = state.CommissionRecords
                    .Where(record => string.Equals(record.BeneficiaryMemberId, item.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(record.Status, "frozen", StringComparison.OrdinalIgnoreCase))
                    .Sum(record => record.Amount),
                SettleableCommission = state.CommissionRecords
                    .Where(record => string.Equals(record.BeneficiaryMemberId, item.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(record.Status, "settleable", StringComparison.OrdinalIgnoreCase))
                    .Sum(record => record.Amount)
            })
            .OrderBy(item => item.Member.CityName)
            .ThenBy(item => item.Member.Name)
            .ToList();

        var applications = state.PromotionApplications
            .Where(item =>
                string.Equals(item.ApplicationType, "city_agent", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(query) || BuildPromotionSearchText(state.Members.FirstOrDefault(member => member.Id == item.MemberId), item).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                Application = item,
                Member = state.Members.FirstOrDefault(member => member.Id == item.MemberId)
            })
            .ToList();

        var pagedApplications = applications
            .Skip((normalizedApplicationPage - 1) * normalizedApplicationPageSize)
            .Take(normalizedApplicationPageSize)
            .ToList();
        var pagedCityAgents = cityAgents
            .Skip((normalizedCityAgentPage - 1) * normalizedCityAgentPageSize)
            .Take(normalizedCityAgentPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalCityAgents = cityAgents.Count,
                PendingApplications = applications.Count(item => string.Equals(item.Application.Status, "pending", StringComparison.OrdinalIgnoreCase)),
                CoveredCities = cityAgents.Select(item => item.Member.CityName).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            },
            ApplicationsPagination = BuildPagination(normalizedApplicationPage, normalizedApplicationPageSize, applications.Count),
            CityAgentsPagination = BuildPagination(normalizedCityAgentPage, normalizedCityAgentPageSize, cityAgents.Count),
            Applications = pagedApplications,
            CityAgents = pagedCityAgents,
            Members = members
        };
    }

    public async Task<object> GetCommissionManagementAsync(string? query, string? status, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        status = status?.Trim() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.CommissionRecords
            .Where(item =>
                (string.IsNullOrWhiteSpace(status) || string.Equals(item.Status, status, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(query) || BuildCommissionSearchText(state, item).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                Record = item,
                Beneficiary = state.Members.FirstOrDefault(member => member.Id == item.BeneficiaryMemberId),
                SourceMember = state.Members.FirstOrDefault(member => member.Id == item.SourceMemberId),
                Payment = state.PaymentOrders.FirstOrDefault(payment => payment.Id == item.PaymentId)
            })
            .ToList();
        var pagedRecords = records
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalAmount = records.Sum(item => item.Record.Amount),
                FrozenAmount = records.Where(item => string.Equals(item.Record.Status, "frozen", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Record.Amount),
                SettleableAmount = records.Where(item => string.Equals(item.Record.Status, "settleable", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Record.Amount),
                SettledAmount = records.Where(item => string.Equals(item.Record.Status, "settled", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Record.Amount)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, records.Count),
            Records = pagedRecords
        };
    }

    public async Task<object> SettleCommissionAsync(string beneficiaryMemberId, string settledBy = "admin")
    {
        return await MutateAsync(state =>
        {
            var beneficiary = state.Members.FirstOrDefault(item => string.Equals(item.Id, beneficiaryMemberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException("受益会员不存在。");

            var settleableRecords = state.CommissionRecords
                .Where(item =>
                    string.Equals(item.BeneficiaryMemberId, beneficiaryMemberId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Status, "settleable", StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.CreatedAt)
                .ToList();

            if (!settleableRecords.Any())
            {
                throw new InvalidOperationException("当前受益会员没有待结算佣金。");
            }

            var now = DateTime.UtcNow;
            var settlement = new CommissionSettlement
            {
                Id = NextId(state, "commissionSettlement", "commission-settlement-"),
                BeneficiaryMemberId = beneficiaryMemberId,
                TotalAmount = settleableRecords.Sum(item => item.Amount),
                Status = "completed",
                CreatedAt = now,
                CompletedAt = now
            };

            state.CommissionSettlements.Add(settlement);

            foreach (var record in settleableRecords)
            {
                record.Status = "settled";
                record.SettledAt = now;
                record.SettlementId = settlement.Id;
            }

            AddLog(state, "promotion.commission.settle", new()
            {
                ["settlementId"] = settlement.Id,
                ["beneficiaryMemberId"] = beneficiaryMemberId,
                ["settledBy"] = settledBy,
                ["recordCount"] = settleableRecords.Count.ToString(),
                ["totalAmount"] = settlement.TotalAmount.ToString("0.00")
            });

            return new
            {
                Settlement = settlement,
                Beneficiary = beneficiary,
                SettledCount = settleableRecords.Count
            };
        });
    }

    public async Task<object> UploadProductMediaAsync(string productId, ProductMediaUploadRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.MediaType))
        {
            throw new InvalidOperationException("请先选择上传类型。");
        }

        if (string.IsNullOrWhiteSpace(request.DataUrl))
        {
            throw new InvalidOperationException("请先选择要上传的文件。");
        }

        var normalizedMediaType = NormalizeProductMediaType(request.MediaType);
        if (string.IsNullOrWhiteSpace(normalizedMediaType))
        {
            throw new InvalidOperationException("不支持的产品媒体类型。");
        }

        var media = await MutateAsync(async state =>
        {
            var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            var bytes = DecodeDataUrl(request.DataUrl);
            var extension = ResolveProductMediaExtension(normalizedMediaType, request.DataUrl);
            var contentType = ResolveProductMediaContentType(normalizedMediaType, request.DataUrl);
            var storageUrl = NormalizeLimitedText(
                await SaveProductMediaFileAsync(product.Id, normalizedMediaType, bytes, extension, contentType),
                500,
                "产品媒体地址");

            if (string.Equals(normalizedMediaType, "video", StringComparison.OrdinalIgnoreCase))
            {
                state.ProductMedia.RemoveAll(item =>
                    string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.MediaType, "video", StringComparison.OrdinalIgnoreCase));
            }

            if (string.Equals(normalizedMediaType, "cover_image", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var existing in state.ProductMedia.Where(item =>
                             string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(item.MediaType, "cover_image", StringComparison.OrdinalIgnoreCase)))
                {
                    existing.MediaType = "gallery_image";
                    existing.IsCover = false;
                }
            }

            var mediaItem = new ProductMedia
            {
                Id = NextId(state, "productMedia", "product-media-"),
                ProductId = product.Id,
                MediaType = normalizedMediaType,
                StorageUrl = storageUrl,
                SortOrder = NextProductMediaSortOrder(state, product.Id),
                IsCover = string.Equals(normalizedMediaType, "cover_image", StringComparison.OrdinalIgnoreCase),
                CreatedAt = DateTime.UtcNow
            };

            state.ProductMedia.Add(mediaItem);
            AddLog(state, "product-media.upload", new()
            {
                ["productId"] = product.Id,
                ["productMediaId"] = mediaItem.Id,
                ["mediaType"] = mediaItem.MediaType
            });

            return MapProductMedia(mediaItem);
        });

        return media;
    }

    public async Task DeleteProductMediaAsync(string productMediaId)
    {
        await MutateAsync(state =>
        {
            var media = state.ProductMedia.FirstOrDefault(item => string.Equals(item.Id, productMediaId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            state.ProductMedia.RemoveAll(item => string.Equals(item.Id, media.Id, StringComparison.OrdinalIgnoreCase));

            AddLog(state, "product-media.delete", new()
            {
                ["productId"] = media.ProductId,
                ["productMediaId"] = media.Id
            });

            return 0;
        });
    }

    public async Task<object> SetProductMediaCoverAsync(string productMediaId)
    {
        return await MutateAsync(state =>
        {
            var media = state.ProductMedia.FirstOrDefault(item => string.Equals(item.Id, productMediaId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (string.Equals(media.MediaType, "video", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("视频不能设置为主图。");
            }

            foreach (var sibling in state.ProductMedia.Where(item =>
                         string.Equals(item.ProductId, media.ProductId, StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(item.Id, media.Id, StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(item.MediaType, "cover_image", StringComparison.OrdinalIgnoreCase)))
            {
                sibling.MediaType = "gallery_image";
                sibling.IsCover = false;
            }

            media.MediaType = "cover_image";
            media.IsCover = true;

            AddLog(state, "product-media.set-cover", new()
            {
                ["productId"] = media.ProductId,
                ["productMediaId"] = media.Id
            });

            return MapProductMedia(media);
        });
    }

    public async Task<object> ReorderProductGalleryMediaAsync(string productId, SortProductMediaRequest request)
    {
        if (request.MediaIds is null || request.MediaIds.Count == 0)
        {
            throw new InvalidOperationException("请先传入辅图排序列表。");
        }

        return await MutateAsync(state =>
        {
            if (!state.Products.Any(item => string.Equals(item.Id, productId, StringComparison.OrdinalIgnoreCase)))
            {
                throw new KeyNotFoundException();
            }

            var galleryMedia = state.ProductMedia
                .Where(item =>
                    string.Equals(item.ProductId, productId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.MediaType, "gallery_image", StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
                .ToList();

            if (galleryMedia.Count == 0)
            {
                throw new InvalidOperationException("当前产品暂无可排序的辅图。");
            }

            var normalizedIds = request.MediaIds
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var existingIds = galleryMedia.Select(item => item.Id).OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToList();
            var incomingIds = normalizedIds.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToList();

            if (existingIds.Count != incomingIds.Count || !existingIds.SequenceEqual(incomingIds, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("辅图排序列表与当前产品辅图不一致。");
            }

            var orderLookup = normalizedIds
                .Select((id, index) => new { id, sortOrder = index + 1 })
                .ToDictionary(item => item.id, item => item.sortOrder, StringComparer.OrdinalIgnoreCase);

            foreach (var media in galleryMedia)
            {
                media.SortOrder = orderLookup[media.Id];
            }

            AddLog(state, "product-media.reorder", new()
            {
                ["productId"] = productId,
                ["mediaCount"] = normalizedIds.Count.ToString()
            });

            return new
            {
                ProductId = productId,
                Media = galleryMedia
                    .OrderBy(item => item.SortOrder)
                    .Select(MapProductMedia)
                    .ToList()
            };
        });
    }

    public async Task<object> GetCommissionSettlementManagementAsync(string? query, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var settlements = state.CommissionSettlements
            .Where(item =>
            {
                if (string.IsNullOrWhiteSpace(query))
                {
                    return true;
                }

                var beneficiary = state.Members.FirstOrDefault(member => member.Id == item.BeneficiaryMemberId);
                var searchText = string.Join(' ', new[]
                {
                    item.Id,
                    beneficiary?.Name,
                    beneficiary?.Phone,
                    beneficiary?.CityName
                }.Where(value => !string.IsNullOrWhiteSpace(value)));

                return searchText.Contains(query, StringComparison.OrdinalIgnoreCase);
            })
            .OrderByDescending(item => item.CreatedAt)
            .Select(item =>
            {
                var beneficiary = state.Members.FirstOrDefault(member => member.Id == item.BeneficiaryMemberId);
                var commissionRecords = state.CommissionRecords
                    .Where(record => string.Equals(record.SettlementId, item.Id, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(record => record.CreatedAt)
                    .ToList();

                var relatedPayments = commissionRecords
                    .Select(record => state.PaymentOrders.FirstOrDefault(payment => payment.Id == record.PaymentId))
                    .Where(payment => payment is not null)
                    .DistinctBy(payment => payment!.Id)
                    .ToList();

                return new
                {
                    Settlement = item,
                    Beneficiary = beneficiary,
                    RecordCount = commissionRecords.Count,
                    Records = commissionRecords,
                    RelatedPayments = relatedPayments
                };
            })
            .ToList();
        var pagedSettlements = settlements
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalSettlements = settlements.Count,
                TotalAmount = settlements.Sum(item => item.Settlement.TotalAmount),
                TotalBeneficiaries = settlements
                    .Select(item => item.Settlement.BeneficiaryMemberId)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count()
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, settlements.Count),
            Settlements = pagedSettlements
        };
    }

    public async Task<object> GetPointManagementAsync(string? query, string? status, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        status = status?.Trim() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.PointRecords
            .Where(item =>
                (string.IsNullOrWhiteSpace(status) || string.Equals(item.Status, status, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(query) || BuildPointSearchText(state, item).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                Record = item,
                Beneficiary = state.Members.FirstOrDefault(member => member.Id == item.BeneficiaryMemberId),
                SourceMember = state.Members.FirstOrDefault(member => member.Id == item.SourceMemberId),
                Payment = state.PaymentOrders.FirstOrDefault(payment => payment.Id == item.PaymentId)
            })
            .ToList();
        var pagedRecords = records
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalPoints = records.Sum(item => item.Record.Points),
                FrozenPoints = records.Where(item => string.Equals(item.Record.Status, "frozen", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Record.Points),
                SettleablePoints = records.Where(item => string.Equals(item.Record.Status, "settleable", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Record.Points)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, records.Count),
            Records = pagedRecords
        };
    }

    public async Task<PromotionSettings> GetPromotionSettingsAsync()
    {
        var state = await store.LoadAsync();
        return state.PromotionSettings;
    }

    public async Task<MemberHomeSettings> GetMemberHomeSettingsAsync()
    {
        var state = await store.LoadAsync();
        return state.MemberHomeSettings;
    }

    public async Task<MemberHomeSettings> SaveMemberHomeSettingsAsync(MemberHomeSettingsRequest request)
        => await MutateAsync(state =>
        {
            state.MemberHomeSettings ??= new MemberHomeSettings();
            state.MemberHomeSettings.BackgroundImageUrl = NormalizeMemberHomeBackgroundImageUrl(request.BackgroundImageUrl);
            state.MemberHomeSettings.BrandLogoImageUrl = NormalizeMemberHomeBrandLogoImageUrl(request.BrandLogoImageUrl);
            state.MemberHomeSettings.BrandName = NormalizeMemberHomeBrandName(request.BrandName);
            state.MemberHomeSettings.BrandDescription = NormalizeMemberHomeBrandDescription(request.BrandDescription);
            state.MemberHomeSettings.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "member-home-settings.save", new()
            {
                ["backgroundImageUrl"] = state.MemberHomeSettings.BackgroundImageUrl,
                ["brandLogoImageUrl"] = state.MemberHomeSettings.BrandLogoImageUrl,
                ["brandName"] = state.MemberHomeSettings.BrandName,
                ["brandDescription"] = state.MemberHomeSettings.BrandDescription
            });
            return state.MemberHomeSettings;
        });

    public async Task<ConsultationSettings> GetConsultationSettingsAsync()
    {
        var state = await store.LoadAsync();
        return state.ConsultationSettings;
    }

    public async Task<ConsultationSettings> SaveConsultationSettingsAsync(ConsultationSettingsRequest request)
        => await MutateAsync(state =>
        {
            state.ConsultationSettings ??= new ConsultationSettings();
            state.ConsultationSettings.LiveVideoEnabled = request.LiveVideoEnabled;
            var requestedWelcomeMessage = request.OnlineChatWelcomeMessage ?? state.ConsultationSettings.OnlineChatWelcomeMessage;
            state.ConsultationSettings.OnlineChatWelcomeMessage = NormalizeOnlineChatWelcomeMessage(requestedWelcomeMessage);
            state.ConsultationSettings.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "consultation-settings.save", new()
            {
                ["liveVideoEnabled"] = state.ConsultationSettings.LiveVideoEnabled.ToString(),
                ["onlineChatWelcomeMessageEnabled"] = (!string.IsNullOrWhiteSpace(state.ConsultationSettings.OnlineChatWelcomeMessage)).ToString()
            });
            return state.ConsultationSettings;
        });

    public async Task<PaymentSettings> GetPaymentSettingsAsync()
    {
        var state = await store.LoadAsync();
        return state.PaymentSettings;
    }

    public async Task<PaymentSettings> SavePaymentSettingsAsync(PaymentSettingsRequest request)
        => await MutateAsync(state =>
        {
            state.PaymentSettings ??= new PaymentSettings();
            state.PaymentSettings.WalletPaymentEnabled = request.WalletPaymentEnabled;
            state.PaymentSettings.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "payment-settings.save", new()
            {
                ["walletPaymentEnabled"] = state.PaymentSettings.WalletPaymentEnabled.ToString()
            });
            return state.PaymentSettings;
        });

    public async Task<object> GetTreatmentCycleSettingsAsync()
    {
        var state = await store.LoadAsync();
        return BuildTreatmentCycleSettingsResponse(state);
    }

    public async Task<object> GetMallBulkDiscountSettingsAsync()
    {
        var state = await store.LoadAsync();
        return BuildMallBulkDiscountSettingsResponse(state);
    }

    public async Task<object> GetTeaAddonGiftSettingsAsync()
    {
        var state = await store.LoadAsync();
        return BuildTeaAddonGiftSettingsResponse(state);
    }

    public async Task<object> GetFoodMedicineMaterialManagementAsync(
        string? query,
        string? category,
        string? batch,
        string? tag,
        bool? active,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;
        category = category?.Trim() ?? string.Empty;
        batch = batch?.Trim() ?? string.Empty;
        tag = tag?.Trim() ?? string.Empty;
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);
        var tagsByMaterial = BuildFoodMedicineMaterialTagLookup(state);

        var materials = state.FoodMedicineMaterials
            .Where(item =>
            {
                if (!string.IsNullOrWhiteSpace(category) && !string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(batch) && !string.Equals(item.OfficialSourceBatch, batch, StringComparison.OrdinalIgnoreCase)) return false;
                if (active.HasValue && item.Active != active.Value) return false;

                tagsByMaterial.TryGetValue(item.Id, out var itemTags);
                itemTags ??= [];
                if (!string.IsNullOrWhiteSpace(tag) && !itemTags.Any(value => string.Equals(value, tag, StringComparison.OrdinalIgnoreCase))) return false;

                if (string.IsNullOrWhiteSpace(query)) return true;
                var haystack = $"{item.Name} {item.AliasNames} {item.TraditionalDirection} {item.PlainEffectSummary} {string.Join(' ', itemTags)}";
                return haystack.Contains(query, StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Name)
            .Select(item => MapFoodMedicineMaterial(item, tagsByMaterial))
            .ToList();

        var totalCount = materials.Count;
        var pagedMaterials = materials
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return new
        {
            Stats = new
            {
                Total = state.FoodMedicineMaterials.Count,
                Active = state.FoodMedicineMaterials.Count(item => item.Active),
                Inactive = state.FoodMedicineMaterials.Count(item => !item.Active),
                Filtered = totalCount
            },
            Categories = state.FoodMedicineMaterials
                .Select(item => item.Category)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .ToList(),
            Batches = state.FoodMedicineMaterials
                .Select(item => item.OfficialSourceBatch)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .ToList(),
            Tags = state.FoodMedicineMaterialTags
                .Select(item => item.Tag)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .ToList(),
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Materials = pagedMaterials
        };
    }

    public async Task<object> ToggleFoodMedicineMaterialAsync(string materialId, ToggleFoodMedicineMaterialRequest request)
        => await MutateAsync(state =>
        {
            var material = state.FoodMedicineMaterials.FirstOrDefault(item => string.Equals(item.Id, materialId, StringComparison.OrdinalIgnoreCase));
            if (material is null)
            {
                throw new KeyNotFoundException();
            }

            material.Active = request.Active;
            material.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "food-medicine-material.toggle", new()
            {
                ["materialId"] = material.Id,
                ["name"] = material.Name,
                ["active"] = material.Active.ToString()
            });

            return MapFoodMedicineMaterial(material, BuildFoodMedicineMaterialTagLookup(state));
        });

    public async Task<object> UpdateFoodMedicineMaterialAsync(string materialId, FoodMedicineMaterialUpdateRequest request)
        => await MutateAsync(state =>
        {
            var material = state.FoodMedicineMaterials.FirstOrDefault(item => string.Equals(item.Id, materialId, StringComparison.OrdinalIgnoreCase));
            if (material is null)
            {
                throw new KeyNotFoundException();
            }

            var name = NormalizeLimitedText(request.Name ?? material.Name, 60, "材料名称");
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException("材料名称不能为空。");
            }

            if (state.FoodMedicineMaterials.Any(item =>
                    !string.Equals(item.Id, material.Id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("材料名称已存在。");
            }

            material.Name = name;
            material.ImageUrl = NormalizeLimitedText(request.ImageUrl ?? material.ImageUrl, 500, "材料图片");
            material.AliasNames = NormalizeLimitedText(request.AliasNames ?? material.AliasNames, 300, "别名");
            material.OfficialSourceBatch = NormalizeLimitedText(request.OfficialSourceBatch ?? material.OfficialSourceBatch, 40, "来源批次");
            material.Category = NormalizeLimitedText(request.Category ?? material.Category, 40, "材料分类");
            material.NatureFlavor = NormalizeLimitedText(request.NatureFlavor ?? material.NatureFlavor, 80, "性味");
            material.TraditionalDirection = NormalizeLimitedText(request.TraditionalDirection ?? material.TraditionalDirection, 200, "传统调理方向");
            material.PlainEffectSummary = NormalizeLimitedText(request.PlainEffectSummary ?? material.PlainEffectSummary, 500, "功效说明");
            material.SuitableFor = NormalizeLimitedText(request.SuitableFor ?? material.SuitableFor, 500, "适合场景");
            material.UsageSuggestion = NormalizeLimitedText(request.UsageSuggestion ?? material.UsageSuggestion, 500, "食用建议");
            material.Cautions = NormalizeLimitedText(request.Cautions ?? material.Cautions, 600, "注意事项");
            material.NotForMedicalClaim = NormalizeLimitedText(
                string.IsNullOrWhiteSpace(request.NotForMedicalClaim) ? material.NotForMedicalClaim : request.NotForMedicalClaim,
                100,
                "免责声明");
            material.SortOrder = Math.Max(1, request.SortOrder ?? material.SortOrder);
            material.Active = request.Active ?? material.Active;
            material.UpdatedAt = DateTime.UtcNow;

            if (request.Tags is not null)
            {
                var tags = request.Tags
                    .Select(item => NormalizeLimitedText(item, 40, "材料标签"))
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(item => item)
                    .ToList();

                state.FoodMedicineMaterialTags.RemoveAll(item => string.Equals(item.MaterialId, material.Id, StringComparison.OrdinalIgnoreCase));
                state.FoodMedicineMaterialTags.AddRange(tags.Select(tag => new FoodMedicineMaterialTag
                {
                    MaterialId = material.Id,
                    Tag = tag
                }));
            }

            AddLog(state, "food-medicine-material.update", new()
            {
                ["materialId"] = material.Id,
                ["name"] = material.Name
            });

            return MapFoodMedicineMaterial(material, BuildFoodMedicineMaterialTagLookup(state));
        });

    public async Task<object> SaveTreatmentCycleSettingsAsync(TreatmentCycleSettingsRequest request)
        => await MutateAsync(state =>
        {
            var now = DateTime.UtcNow;
            state.TreatmentCycleSettings ??= new TreatmentCycleSettings();

            var options = NormalizeTreatmentCycleOptionRequests(state, request.Options, now);
            if (options.Count == 0)
            {
                throw new InvalidOperationException("请至少保留一个启用的调理周期。");
            }

            var requestedDefaultDays = request.DefaultDays.GetValueOrDefault(state.TreatmentCycleSettings.DefaultDays);
            if (!options.Any(item => item.Active && item.Days == requestedDefaultDays))
            {
                requestedDefaultDays = options.Where(item => item.Active).OrderBy(item => item.SortOrder).ThenBy(item => item.Days).First().Days;
            }

            state.TreatmentCycleOptions = options;
            state.TreatmentCycleSettings.DefaultDays = Math.Clamp(requestedDefaultDays, 1, 365);
            state.TreatmentCycleSettings.PromptText = NormalizeTreatmentCyclePromptText(request.PromptText);
            state.TreatmentCycleSettings.UpdatedAt = now;

            AddLog(state, "treatment-cycle-settings.save", new()
            {
                ["defaultDays"] = state.TreatmentCycleSettings.DefaultDays.ToString(),
                ["optionCount"] = state.TreatmentCycleOptions.Count.ToString()
            });

            return BuildTreatmentCycleSettingsResponse(state);
        });

    public async Task<object> SaveMallBulkDiscountSettingsAsync(MallBulkDiscountSettingsRequest request)
        => await MutateAsync(state =>
        {
            var now = DateTime.UtcNow;
            state.MallBulkDiscountSettings ??= new MallBulkDiscountSettings();
            var options = NormalizeMallBulkDiscountOptionRequests(state, request.Options, now);
            if (!options.Any(item => item.Active))
            {
                throw new InvalidOperationException("请至少保留一个启用的商城规格。");
            }

            var recommendedSeen = false;
            foreach (var option in options.OrderBy(item => item.SortOrder).ThenBy(item => item.PackageSize))
            {
                if (!option.Recommended)
                {
                    continue;
                }

                if (recommendedSeen)
                {
                    option.Recommended = false;
                    continue;
                }

                recommendedSeen = true;
            }

            state.MallBulkDiscountOptions = options;
            state.MallBulkDiscountSettings.UpdatedAt = now;

            AddLog(state, "mall-bulk-discount-settings.save", new()
            {
                ["optionCount"] = state.MallBulkDiscountOptions.Count.ToString()
            });

            return BuildMallBulkDiscountSettingsResponse(state);
        });

    public async Task<object> SaveTeaAddonGiftSettingsAsync(TeaAddonGiftSettingsRequest request)
        => await MutateAsync(state =>
        {
            state.TeaAddonGiftSettings ??= new TeaAddonGiftSettings();
            state.TeaAddonGiftSettings.GlobalFreeEnabled = request.GlobalFreeEnabled;
            state.TeaAddonGiftSettings.UpdatedAt = DateTime.UtcNow;
            AddLog(state, "tea-addon-gift-settings.save", new()
            {
                ["globalFreeEnabled"] = state.TeaAddonGiftSettings.GlobalFreeEnabled.ToString()
            });
            return BuildTeaAddonGiftSettingsResponse(state);
        });

    public async Task<PromotionSettings> SavePromotionSettingsAsync(PromotionSettingsRequest request)
    {
        return await MutateAsync(state =>
        {
            state.PromotionSettings.PromoterCommissionRate = request.PromoterCommissionRate.HasValue
                ? Math.Clamp(request.PromoterCommissionRate.Value, 0m, 100m)
                : state.PromotionSettings.PromoterCommissionRate;
            state.PromotionSettings.CityAgentCommissionRate = request.CityAgentCommissionRate.HasValue
                ? Math.Clamp(request.CityAgentCommissionRate.Value, 0m, 100m)
                : state.PromotionSettings.CityAgentCommissionRate;
            state.PromotionSettings.InvitePointsReward = request.InvitePointsReward.HasValue
                ? Math.Max(0, request.InvitePointsReward.Value)
                : state.PromotionSettings.InvitePointsReward;
            state.PromotionSettings.SettlementDelayDays = request.SettlementDelayDays.HasValue
                ? Math.Max(0, request.SettlementDelayDays.Value)
                : state.PromotionSettings.SettlementDelayDays;
            state.PromotionSettings.UpdatedAt = DateTime.UtcNow;

            AddLog(state, "promotion.settings.save", new()
            {
                ["promoterCommissionRate"] = state.PromotionSettings.PromoterCommissionRate.ToString("0.##"),
                ["cityAgentCommissionRate"] = state.PromotionSettings.CityAgentCommissionRate.ToString("0.##")
            });

            return state.PromotionSettings;
        });
    }

    public async Task<object> GetPromotionRelationManagementAsync(string? query)
    {
        var state = await store.LoadAsync();
        query = query?.Trim() ?? string.Empty;

        var members = state.Members
            .Where(item => string.IsNullOrWhiteSpace(query) || BuildPromotionSearchText(item).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item =>
            {
                var referrer = state.Members.FirstOrDefault(member => member.Id == item.ReferrerMemberId);
                var cityAgent = state.Members.FirstOrDefault(member => member.Id == item.CityAgentMemberId);
                var directMemberCount = state.Members.Count(member => string.Equals(member.ReferrerMemberId, item.Id, StringComparison.OrdinalIgnoreCase));
                var cityTeamCount = state.Members.Count(member => string.Equals(member.CityAgentMemberId, item.Id, StringComparison.OrdinalIgnoreCase));

                return new
                {
                    Member = item,
                    Referrer = referrer,
                    CityAgent = cityAgent,
                    DirectMemberCount = directMemberCount,
                    CityTeamCount = cityTeamCount
                };
            })
            .ToList();

        var promoterCandidates = state.Members
            .Where(item => string.Equals(item.PromotionRole, "promoter", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name)
            .ToList();

        var cityAgentCandidates = state.Members
            .Where(item => string.Equals(item.PromotionRole, "city_agent", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.CityName)
            .ThenBy(item => item.Name)
            .ToList();

        return new
        {
            Stats = new
            {
                TotalMembers = members.Count,
                BoundReferrers = members.Count(item => !string.IsNullOrWhiteSpace(item.Member.ReferrerMemberId)),
                BoundCityAgents = members.Count(item => !string.IsNullOrWhiteSpace(item.Member.CityAgentMemberId)),
                CoveredCities = members.Select(item => item.Member.CityName).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            },
            Members = members,
            PromoterCandidates = promoterCandidates,
            CityAgentCandidates = cityAgentCandidates
        };
    }

    public async Task<PromotionApplication> ReviewPromotionApplicationAsync(string applicationId, ReviewPromotionApplicationRequest request, string reviewedBy = "admin")
    {
        return await MutateAsync(state =>
        {
            var application = state.PromotionApplications.FirstOrDefault(item => string.Equals(item.Id, applicationId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (!string.Equals(application.Status, "pending", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("该申请已处理，不能重复审核。");
            }

            var normalizedStatus = string.Equals(request.Status, "approved", StringComparison.OrdinalIgnoreCase) ? "approved"
                : string.Equals(request.Status, "rejected", StringComparison.OrdinalIgnoreCase) ? "rejected"
                : throw new InvalidOperationException("审核状态仅支持 approved 或 rejected。");

            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, application.MemberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            application.Status = normalizedStatus;
            application.ReviewedBy = reviewedBy;
            application.ReviewNote = request.ReviewNote?.Trim() ?? string.Empty;
            application.ReviewedAt = DateTime.UtcNow;

            if (normalizedStatus == "approved")
            {
                member.PromotionRole = string.Equals(application.ApplicationType, "city_agent", StringComparison.OrdinalIgnoreCase)
                    ? "city_agent"
                    : "promoter";
                member.PromotionStatus = "active";
                member.ProvinceCode = application.ProvinceCode;
                member.ProvinceName = application.ProvinceName;
                member.CityCode = application.CityCode;
                if (!string.IsNullOrWhiteSpace(application.CityName))
                {
                    member.CityName = application.CityName.Trim();
                }
                member.DistrictCode = application.DistrictCode;
                member.DistrictName = application.DistrictName;
            }
            else if (string.Equals(member.PromotionRole, "normal_user", StringComparison.OrdinalIgnoreCase))
            {
                member.PromotionStatus = "rejected";
            }

            AddLog(state, "promotion.application.review", new()
            {
                ["applicationId"] = application.Id,
                ["memberId"] = application.MemberId,
                ["status"] = application.Status
            });

            return application;
        });
    }

    public async Task<Member> UpdatePromotionBindingAsync(string memberId, UpdatePromotionBindingRequest request)
    {
        return await MutateAsync(state =>
        {
            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            var beforeReferrerId = member.ReferrerMemberId ?? string.Empty;
            var beforeCityAgentId = member.CityAgentMemberId ?? string.Empty;
            var beforeCityName = member.CityName ?? string.Empty;
            var beforeRegionName = BuildRegionDisplayName(member.ProvinceName, member.CityName, member.DistrictName);

            Member? referrer = null;
            if (!string.IsNullOrWhiteSpace(request.ReferrerMemberId))
            {
                if (string.Equals(request.ReferrerMemberId, memberId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("推荐人不能绑定自己。");
                }

                referrer = state.Members.FirstOrDefault(item => string.Equals(item.Id, request.ReferrerMemberId, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("推荐人不存在。");

                if (!IsPromotionCommissionRole(referrer.PromotionRole))
                {
                    throw new InvalidOperationException("推荐人必须是专业推广员或城市代理商。");
                }
            }

            Member? cityAgent = null;
            if (!string.IsNullOrWhiteSpace(request.CityAgentMemberId))
            {
                if (string.Equals(request.CityAgentMemberId, memberId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("城市代理不能绑定自己。");
                }

                cityAgent = state.Members.FirstOrDefault(item => string.Equals(item.Id, request.CityAgentMemberId, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("城市代理不存在。");

                if (!string.Equals(cityAgent.PromotionRole, "city_agent", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("绑定对象不是城市代理商。");
                }
            }

            var selectedRegion = ResolveRegionSelection(state, request.ProvinceCode, request.CityCode, request.DistrictCode, requireCity: false);
            member.ReferrerMemberId = referrer?.Id ?? string.Empty;
            member.CityAgentMemberId = cityAgent?.Id ?? string.Empty;
            if (selectedRegion.HasSelection)
            {
                ApplyMemberRegion(member, selectedRegion.Province, selectedRegion.City, selectedRegion.District);
            }
            else
            {
                member.CityName = !string.IsNullOrWhiteSpace(request.CityName)
                    ? request.CityName.Trim()
                    : cityAgent?.CityName ?? member.CityName ?? string.Empty;
            }

            AddLog(state, "promotion.binding.update", new()
            {
                ["memberId"] = member.Id,
                ["memberName"] = member.Name,
                ["operatorName"] = NormalizeOperatorName(request.OperatorName),
                ["operatorId"] = NormalizeOptionalText(request.OperatorId),
                ["beforeReferrerMemberId"] = beforeReferrerId,
                ["beforeReferrerName"] = ResolveMemberName(state, beforeReferrerId),
                ["afterReferrerMemberId"] = member.ReferrerMemberId,
                ["afterReferrerName"] = ResolveMemberName(state, member.ReferrerMemberId),
                ["beforeCityAgentMemberId"] = beforeCityAgentId,
                ["beforeCityAgentName"] = ResolveMemberName(state, beforeCityAgentId),
                ["afterCityAgentMemberId"] = member.CityAgentMemberId,
                ["afterCityAgentName"] = ResolveMemberName(state, member.CityAgentMemberId),
                ["beforeCityName"] = beforeCityName,
                ["afterCityName"] = member.CityName ?? string.Empty,
                ["beforeRegionName"] = beforeRegionName,
                ["afterRegionName"] = BuildRegionDisplayName(member.ProvinceName, member.CityName, member.DistrictName),
                ["remark"] = NormalizeOptionalText(request.Remark)
            });

            return member;
        });
    }

    public async Task<Member> UpdateMemberRegionAsync(string memberId, MemberRegionUpdateDto request)
    {
        return await MutateAsync(state =>
        {
            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();
            var beforeRegionName = BuildRegionDisplayName(member.ProvinceName, member.CityName, member.DistrictName);
            var selectedRegion = ResolveRegionSelection(state, request.ProvinceCode, request.CityCode, request.DistrictCode, requireCity: true);
            if (!selectedRegion.HasSelection)
            {
                throw new InvalidOperationException("请选择省份和城市。");
            }

            var addressDetail = NormalizeOptionalText(request.AddressDetail);
            if (addressDetail.Length > 300)
            {
                throw new InvalidOperationException("详细地址最多300个字。");
            }

            ApplyMemberRegion(member, selectedRegion.Province, selectedRegion.City, selectedRegion.District);
            member.AddressDetail = addressDetail;

            AddLog(state, "member.region.update", new()
            {
                ["memberId"] = member.Id,
                ["memberName"] = member.Name,
                ["beforeRegionName"] = beforeRegionName,
                ["afterRegionName"] = BuildRegionDisplayName(member.ProvinceName, member.CityName, member.DistrictName),
                ["addressDetail"] = member.AddressDetail
            });

            return member;
        });
    }

    public async Task<object> GetMemberPromotionDashboardAsync(string memberId)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        var applications = state.PromotionApplications
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ToList();
        var settlements = state.CommissionSettlements
            .Where(item => string.Equals(item.BeneficiaryMemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ToList();

        return new
        {
            Member = member,
            Settings = state.PromotionSettings,
            Applications = applications,
            Settlements = settlements,
            InviteCode = member.InviteCode,
            InviteRegisterUrl = BuildInviteRegisterUrl(member.InviteCode),
            Summary = new
            {
                DirectMembers = state.Members.Count(item => string.Equals(item.ReferrerMemberId, memberId, StringComparison.OrdinalIgnoreCase)),
                CityMembers = state.Members.Count(item => string.Equals(item.CityAgentMemberId, memberId, StringComparison.OrdinalIgnoreCase))
            }
        };
    }

    public async Task<object> GetMemberInviteCardAsync(string memberId)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        return new
        {
            MemberId = member.Id,
            InviteCode = member.InviteCode,
            InviteRegisterUrl = BuildInviteRegisterUrl(member.InviteCode)
        };
    }

    public async Task<object> GetMemberWalletAsync(string memberId)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        var walletAccount = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));
        var recentTransactions = state.WalletTransactions
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .Take(20)
            .ToList();
        var transferableSettlements = state.CommissionSettlements
            .Where(item =>
                string.Equals(item.BeneficiaryMemberId, memberId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
                !item.TransferredToWallet)
            .OrderByDescending(item => item.CompletedAt ?? item.CreatedAt)
            .ToList();

        return new
        {
            Member = member,
            Summary = new
            {
                AvailableBalance = walletAccount?.AvailableBalance ?? 0m,
                TotalInAmount = walletAccount?.TotalInAmount ?? 0m,
                TotalOutAmount = walletAccount?.TotalOutAmount ?? 0m
            },
            TransferableSettlements = transferableSettlements.Select(item => new
            {
                item.Id,
                item.TotalAmount,
                item.Status,
                item.CreatedAt,
                item.CompletedAt,
                WalletTransferredAt = item.WalletTransferredAt
            }),
            RecentTransactions = recentTransactions.Select(MapWalletTransaction)
        };
    }

    public async Task<PromotionApplication> ApplyPromoterAsync(string memberId, PromotionApplicationRequest request)
    {
        return await CreatePromotionApplicationAsync(memberId, "promoter", request);
    }

    public async Task<PromotionApplication> ApplyCityAgentAsync(string memberId, PromotionApplicationRequest request)
    {
        return await CreatePromotionApplicationAsync(memberId, "city_agent", request);
    }

    public async Task<object> GetMemberPointRecordsAsync(string memberId)
    {
        var state = await store.LoadAsync();
        if (!state.Members.Any(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        var records = state.PointRecords
            .Where(item => string.Equals(item.BeneficiaryMemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ToList();

        return new
        {
            Summary = new
            {
                TotalPoints = records.Sum(item => item.Points),
                RecordCount = records.Count
            },
            Records = records
        };
    }

    public async Task<object> GetMemberCommissionRecordsAsync(string memberId)
    {
        var state = await store.LoadAsync();
        if (!state.Members.Any(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        var records = state.CommissionRecords
            .Where(item => string.Equals(item.BeneficiaryMemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ToList();

        return new
        {
            Summary = new
            {
                FrozenAmount = records.Where(item => string.Equals(item.Status, "frozen", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Amount),
                SettleableAmount = records.Where(item => string.Equals(item.Status, "settleable", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Amount),
                SettledAmount = records.Where(item => string.Equals(item.Status, "settled", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Amount)
            },
            Records = records
        };
    }

    public async Task<object> GetMemberWalletTransactionsAsync(
        string memberId,
        string? keyword,
        string? type,
        DateTime? startTime,
        DateTime? endTime,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        if (!state.Members.Any(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KeyNotFoundException();
        }

        var normalizedKeyword = keyword?.Trim();
        var normalizedType = type?.Trim().ToLowerInvariant();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var query = state.WalletTransactions
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(normalizedKeyword))
        {
            query = query.Where(item =>
                item.Id.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase) ||
                item.ReferenceId.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase) ||
                item.Remark.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(normalizedType))
        {
            query = query.Where(item => string.Equals(item.Type, normalizedType, StringComparison.OrdinalIgnoreCase));
        }

        if (startTime.HasValue)
        {
            query = query.Where(item => item.CreatedAt >= startTime.Value);
        }

        if (endTime.HasValue)
        {
            query = query.Where(item => item.CreatedAt <= endTime.Value);
        }

        var ordered = query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).ToList();
        var totalCount = ordered.Count;
        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(MapWalletTransaction)
            .ToList();
        var account = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));

        return new
        {
            Summary = new
            {
                AvailableBalance = account?.AvailableBalance ?? 0m,
                TotalInAmount = account?.TotalInAmount ?? 0m,
                TotalOutAmount = account?.TotalOutAmount ?? 0m
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Records = items
        };
    }

    public async Task<object> TransferSettlementToWalletAsync(WalletTransferCreateDto request)
    {
        var result = await store.TransferSettlementToWalletAsync(request.MemberId, request.SettlementId);
        return new
        {
            Wallet = new
            {
                result.WalletAccount.Id,
                result.WalletAccount.MemberId,
                result.WalletAccount.AvailableBalance,
                result.WalletAccount.TotalInAmount,
                result.WalletAccount.TotalOutAmount,
                result.WalletAccount.UpdatedAt
            },
            TransferRecord = new
            {
                result.TransferRecord.Id,
                result.TransferRecord.SettlementId,
                result.TransferRecord.Amount,
                result.TransferRecord.CreatedAt
            },
            Transaction = MapWalletTransaction(result.WalletTransaction),
            Settlement = new
            {
                result.Settlement.Id,
                result.Settlement.TotalAmount,
                result.Settlement.Status,
                result.Settlement.TransferredToWallet,
                result.Settlement.WalletTransferredAt,
                result.Settlement.WalletTransferRecordId
            }
        };
    }

    public async Task<object> GetAdminWalletsAsync(string? query, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        var normalizedQuery = query?.Trim();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var items = state.Members
            .Select(member =>
            {
                var account = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, member.Id, StringComparison.OrdinalIgnoreCase));
                return new
                {
                    MemberId = member.Id,
                    MemberName = member.Name,
                    MemberPhone = member.Phone,
                    member.CityName,
                    member.PromotionRole,
                    AvailableBalance = account?.AvailableBalance ?? 0m,
                    TotalInAmount = account?.TotalInAmount ?? 0m,
                    TotalOutAmount = account?.TotalOutAmount ?? 0m,
                    UpdatedAt = account?.UpdatedAt,
                    HasWallet = account is not null
                };
            });

        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            items = items.Where(item =>
                item.MemberId.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.MemberName.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.MemberPhone.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = items.OrderByDescending(item => item.AvailableBalance).ThenBy(item => item.MemberName).ToList();
        var totalCount = ordered.Count;
        var pagedItems = ordered.Skip((normalizedPage - 1) * normalizedPageSize).Take(normalizedPageSize).ToList();

        return new
        {
            Summary = new
            {
                TotalMembers = totalCount,
                WalletAccountCount = state.WalletAccounts.Count,
                TotalAvailableBalance = state.WalletAccounts.Sum(item => item.AvailableBalance),
                TotalInAmount = state.WalletAccounts.Sum(item => item.TotalInAmount),
                TotalOutAmount = state.WalletAccounts.Sum(item => item.TotalOutAmount)
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Items = pagedItems
        };
    }

    public async Task<object> GetAdminWalletAsync(string memberId)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        var account = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));
        var transactions = state.WalletTransactions
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .Take(50)
            .Select(MapWalletTransaction)
            .ToList();
        var transfers = state.WalletTransferRecords
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ToList();

        return new
        {
            Member = member,
            Summary = new
            {
                AvailableBalance = account?.AvailableBalance ?? 0m,
                TotalInAmount = account?.TotalInAmount ?? 0m,
                TotalOutAmount = account?.TotalOutAmount ?? 0m
            },
            TransferRecords = transfers,
            Transactions = transactions
        };
    }

    public async Task<object> GetAdminWalletTransferRecordsAsync(string memberId, int page, int pageSize)
    {
        var state = await store.LoadAsync();
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();
        var account = state.WalletAccounts.FirstOrDefault(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase));
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.WalletTransferRecords
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .ToList();
        var totalCount = records.Count;

        var items = records
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item => new
            {
                item.Id,
                item.SettlementId,
                item.MemberId,
                item.WalletAccountId,
                item.WalletTransactionId,
                item.Amount,
                item.CreatedAt
            })
            .ToList();

        return new
        {
            Member = member,
            Summary = new
            {
                AvailableBalance = account?.AvailableBalance ?? 0m,
                TotalInAmount = account?.TotalInAmount ?? 0m,
                TotalOutAmount = account?.TotalOutAmount ?? 0m
            },
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Items = items
        };
    }

    public async Task<object> AdminRechargeWalletAsync(AdminWalletRechargeCreateDto request)
    {
        var amount = decimal.Round(request.Amount, 2);
        if (amount <= 0)
        {
            throw new InvalidOperationException("充值金额必须大于 0。");
        }

        var result = await store.RechargeWalletAsync(
            request.MemberId,
            amount,
            request.Remark?.Trim() ?? string.Empty,
            NormalizeOperatorName(request.OperatorName),
            NormalizeOptionalText(request.OperatorId));
        return new
        {
            Wallet = new
            {
                result.WalletAccount.Id,
                result.WalletAccount.MemberId,
                result.WalletAccount.AvailableBalance,
                result.WalletAccount.TotalInAmount,
                result.WalletAccount.TotalOutAmount,
                result.WalletAccount.UpdatedAt
            },
            Transaction = MapWalletTransaction(result.WalletTransaction)
        };
    }

    public async Task<object> GetAdminWalletTransactionsAsync(
        string? query,
        string? type,
        string? memberId,
        DateTime? startTime,
        DateTime? endTime,
        int page,
        int pageSize)
    {
        var state = await store.LoadAsync();
        var normalizedQuery = query?.Trim();
        var normalizedType = type?.Trim().ToLowerInvariant();
        var normalizedMemberId = memberId?.Trim();
        var (normalizedPage, normalizedPageSize) = NormalizePagination(page, pageSize);

        var records = state.WalletTransactions.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            records = records.Where(item =>
                item.Id.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.ReferenceId.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                item.Remark.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                state.Members.FirstOrDefault(member => string.Equals(member.Id, item.MemberId, StringComparison.OrdinalIgnoreCase))?.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) == true ||
                state.Members.FirstOrDefault(member => string.Equals(member.Id, item.MemberId, StringComparison.OrdinalIgnoreCase))?.Phone.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) == true);
        }

        if (!string.IsNullOrWhiteSpace(normalizedType))
        {
            records = records.Where(item => string.Equals(item.Type, normalizedType, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(normalizedMemberId))
        {
            records = records.Where(item => string.Equals(item.MemberId, normalizedMemberId, StringComparison.OrdinalIgnoreCase));
        }

        if (startTime.HasValue)
        {
            records = records.Where(item => item.CreatedAt >= startTime.Value);
        }

        if (endTime.HasValue)
        {
            records = records.Where(item => item.CreatedAt <= endTime.Value);
        }

        var ordered = records
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .ToList();
        var totalCount = ordered.Count;

        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(item =>
            {
                var member = state.Members.FirstOrDefault(x => string.Equals(x.Id, item.MemberId, StringComparison.OrdinalIgnoreCase));
                return new
                {
                    item.Id,
                    item.MemberId,
                    MemberName = member?.Name ?? "--",
                    MemberPhone = member?.Phone ?? "--",
                    item.Type,
                    TypeLabel = WalletTransactionTypeLabel(item.Type),
                    item.Amount,
                    item.BalanceAfter,
                    item.Direction,
                    item.ReferenceType,
                    item.ReferenceId,
                    item.Remark,
                    item.CreatedAt
                };
            })
            .ToList();

        return new
        {
            Pagination = BuildPagination(normalizedPage, normalizedPageSize, totalCount),
            Items = items
        };
    }

    public async Task<object> GetInvitePreviewAsync(string inviteCode)
    {
        var normalizedCode = inviteCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedCode))
        {
            throw new KeyNotFoundException();
        }

        var state = await store.LoadAsync();
        var inviter = state.Members.FirstOrDefault(item => string.Equals(item.InviteCode, normalizedCode, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

        return new
        {
            Valid = true,
            InviteCode = inviter.InviteCode,
            InviterName = inviter.Name,
            InviteRegisterUrl = BuildInviteRegisterUrl(inviter.InviteCode)
        };
    }

    private async Task<PromotionApplication> CreatePromotionApplicationAsync(string memberId, string applicationType, PromotionApplicationRequest request)
    {
        return await MutateAsync(state =>
        {
            var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException();

            if (state.PromotionApplications.Any(item =>
                    string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.ApplicationType, applicationType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Status, "pending", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("你已有同类型待审核申请，请勿重复提交。");
            }

            var province = string.IsNullOrWhiteSpace(request.ProvinceCode)
                ? null
                : state.RegionProvinces.FirstOrDefault(item => item.Active && string.Equals(item.Code, request.ProvinceCode.Trim(), StringComparison.OrdinalIgnoreCase));
            var city = string.IsNullOrWhiteSpace(request.CityCode)
                ? null
                : state.RegionCities.FirstOrDefault(item => item.Active && string.Equals(item.Code, request.CityCode.Trim(), StringComparison.OrdinalIgnoreCase));
            var district = string.IsNullOrWhiteSpace(request.DistrictCode)
                ? null
                : state.RegionDistricts.FirstOrDefault(item => item.Active && string.Equals(item.Code, request.DistrictCode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (province is not null && city is not null && !string.Equals(city.ProvinceCode, province.Code, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("省市归属不匹配。");
            }
            if (city is not null && district is not null && !string.Equals(district.CityCode, city.Code, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("市区归属不匹配。");
            }

            var application = new PromotionApplication
            {
                Id = NextId(state, "promotionApplication", "promotion-application-"),
                MemberId = memberId,
                ApplicationType = applicationType,
                ProvinceCode = province?.Code ?? member.ProvinceCode,
                ProvinceName = province?.Name ?? member.ProvinceName,
                CityCode = city?.Code ?? member.CityCode,
                CityName = city?.Name ?? request.CityName?.Trim() ?? member.CityName,
                DistrictCode = district?.Code ?? member.DistrictCode,
                DistrictName = district?.Name ?? member.DistrictName,
                Reason = request.Reason?.Trim() ?? string.Empty,
                Status = "pending",
                CreatedAt = DateTime.UtcNow
            };

            state.PromotionApplications.Add(application);
            if (string.Equals(member.PromotionRole, "normal_user", StringComparison.OrdinalIgnoreCase))
            {
                member.PromotionStatus = "pending";
            }

            AddLog(state, "promotion.application.create", new()
            {
                ["applicationId"] = application.Id,
                ["memberId"] = memberId,
                ["applicationType"] = applicationType
            });

            return application;
        });
    }

    private static (RegionProvince? Province, RegionCity? City, RegionDistrict? District, bool HasSelection) ResolveRegionSelection(
        PlatformState state,
        string? provinceCode,
        string? cityCode,
        string? districtCode,
        bool requireCity)
    {
        var normalizedProvinceCode = provinceCode?.Trim() ?? string.Empty;
        var normalizedCityCode = cityCode?.Trim() ?? string.Empty;
        var normalizedDistrictCode = districtCode?.Trim() ?? string.Empty;
        var hasSelection = !string.IsNullOrWhiteSpace(normalizedProvinceCode) ||
            !string.IsNullOrWhiteSpace(normalizedCityCode) ||
            !string.IsNullOrWhiteSpace(normalizedDistrictCode);

        if (!hasSelection)
        {
            return (null, null, null, false);
        }

        if (string.IsNullOrWhiteSpace(normalizedProvinceCode))
        {
            throw new InvalidOperationException("请选择省份。");
        }

        var province = state.RegionProvinces.FirstOrDefault(item =>
            item.Active && string.Equals(item.Code, normalizedProvinceCode, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("省份不存在或已停用。");

        RegionCity? city = null;
        if (!string.IsNullOrWhiteSpace(normalizedCityCode))
        {
            city = state.RegionCities.FirstOrDefault(item =>
                item.Active && string.Equals(item.Code, normalizedCityCode, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("城市不存在或已停用。");

            if (!string.Equals(city.ProvinceCode, province.Code, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("省市归属不匹配。");
            }
        }
        else if (requireCity)
        {
            throw new InvalidOperationException("请选择城市。");
        }

        RegionDistrict? district = null;
        if (!string.IsNullOrWhiteSpace(normalizedDistrictCode))
        {
            if (city is null)
            {
                throw new InvalidOperationException("请选择城市后再选择区县。");
            }

            district = state.RegionDistricts.FirstOrDefault(item =>
                item.Active && string.Equals(item.Code, normalizedDistrictCode, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("区县不存在或已停用。");

            if (!string.Equals(district.CityCode, city.Code, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("市区归属不匹配。");
            }
        }

        return (province, city, district, true);
    }

    private static void ApplyMemberRegion(Member member, RegionProvince? province, RegionCity? city, RegionDistrict? district)
    {
        member.ProvinceCode = province?.Code ?? string.Empty;
        member.ProvinceName = province?.Name ?? string.Empty;
        member.CityCode = city?.Code ?? string.Empty;
        member.CityName = city?.Name ?? string.Empty;
        member.DistrictCode = district?.Code ?? string.Empty;
        member.DistrictName = district?.Name ?? string.Empty;
    }

    private static string BuildRegionDisplayName(string? provinceName, string? cityName, string? districtName)
    {
        return string.Join(" / ", new[] { provinceName, cityName, districtName }
            .Select(item => item?.Trim() ?? string.Empty)
            .Where(item => !string.IsNullOrWhiteSpace(item)));
    }

    private async Task<T> MutateAsync<T>(Func<PlatformState, T> mutation)
    {
        await _gate.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            var result = mutation(state);
            await store.SaveAsync(state);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<T> MutateAsync<T>(Func<PlatformState, Task<T>> mutation)
    {
        await _gate.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            var result = await mutation(state);
            await store.SaveAsync(state);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task NotifySessionChangedAsync(string sessionId, bool notifyConsultants)
    {
        var state = await store.LoadAsync();
        var session = state.Sessions.FirstOrDefault(item => item.Id == sessionId);
        if (session is null)
        {
            return;
        }

        await realtimeNotifier.NotifyMemberDashboardChangedAsync(session.MemberId, session.Id);
        if (notifyConsultants)
        {
            await realtimeNotifier.NotifyConsultantQueueChangedAsync(session.Id, session.MemberId);
            await realtimeNotifier.NotifyConsultantSessionChangedAsync(session.Id, session.MemberId);
        }
    }

    private static SessionBundle Bundle(PlatformState state, ConsultationSession session) => new()
    {
        Session = session,
        Member = state.Members.FirstOrDefault(item => item.Id == session.MemberId),
        Consultant = state.Consultants.FirstOrDefault(item => item.Id == session.ConsultantId),
        Diagnosis = state.DiagnosisRecords.FirstOrDefault(item => item.SessionId == session.Id),
        Plan = state.TherapyPlans.FirstOrDefault(item => item.SessionId == session.Id),
        Payment = state.PaymentOrders.FirstOrDefault(item => item.SessionId == session.Id),
        Fulfillment = state.FulfillmentOrders.FirstOrDefault(item => item.SessionId == session.Id),
        MediaAssets = state.MediaAssets.Where(item => item.SessionId == session.Id).ToList()
    };

    private static (int Page, int PageSize) NormalizePagination(int page, int pageSize)
        => (Math.Max(1, page), Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100));

    private static object BuildPagination(int page, int pageSize, int totalCount)
    {
        var totalPages = totalCount <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = totalPages
        };
    }

    private static string NextId(PlatformState state, string key, string prefix)
    {
        if (!state.Meta.NextIds.ContainsKey(key))
        {
            state.Meta.NextIds[key] = 1;
        }

        var value = state.Meta.NextIds[key];
        state.Meta.NextIds[key] = value + 1;
        return $"{prefix}{value}";
    }

    private static void AddLog(PlatformState state, string action, Dictionary<string, string> payload)
    {
        var normalizedAction = NormalizeLimitedText(action, 60, "操作类型");
        var payloadJson = JsonSerializer.Serialize(payload);
        if (payloadJson.Length > 2000)
        {
            throw new InvalidOperationException("操作日志内容最多2000个字符。");
        }

        state.ActionLogs.Add(new ActionLog
        {
            Id = Guid.NewGuid().ToString("N")[..18],
            Action = normalizedAction,
            Payload = payload,
            CreatedAt = DateTime.UtcNow
        });
    }

    private static string NormalizeOperatorName(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? "管理员" : normalized;
    }

    private static string NormalizeOptionalText(string? value)
        => value?.Trim() ?? string.Empty;

    private static string NormalizeLimitedText(string? value, int maxLength, string fieldName)
    {
        var normalized = NormalizeOptionalText(value);
        if (normalized.Length > maxLength)
        {
            throw new InvalidOperationException($"{fieldName}最多{maxLength}个字符。");
        }

        return normalized;
    }

    private static string NormalizeOnlineChatWelcomeMessage(string? value)
        => NormalizeLimitedText(value, 500, "在线客服欢迎语");

    private static CustomerFeedback BuildCustomerFeedbackFromRequest(
        PlatformState state,
        CustomerFeedbackUpsertRequest request,
        CustomerFeedback? existing)
    {
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, request.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("请选择有效的调理大类。");
        var secondary = primary.Children.FirstOrDefault(item => string.Equals(item.Id, request.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("请选择该调理大类下有效的二级分类。");

        var anonymousName = NormalizeLimitedText(request.AnonymousName, 60, "匿名客户标签");
        if (string.IsNullOrWhiteSpace(anonymousName))
        {
            throw new InvalidOperationException("匿名客户标签不能为空。");
        }

        var title = NormalizeLimitedText(request.Title, 100, "反馈标题");
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidOperationException("反馈标题不能为空。");
        }

        return new CustomerFeedback
        {
            Id = existing?.Id ?? string.Empty,
            PrimaryCategoryId = primary.Id,
            SecondaryCategoryId = secondary.Id,
            CommonSymptomIds = NormalizeCustomerFeedbackSymptomIds(secondary.CommonSymptoms.Select(item => item.Id), request.CommonSymptomIds, "常见症状"),
            ExtraSymptomIds = NormalizeCustomerFeedbackSymptomIds(secondary.ExtraSymptoms.Select(item => item.Id), request.ExtraSymptomIds, "附加症状"),
            AnonymousName = anonymousName,
            AgeRange = NormalizeLimitedText(request.AgeRange, 20, "年龄段"),
            DirectionText = string.Empty,
            CycleText = NormalizeLimitedText(request.CycleText, 50, "调理周期"),
            StartTreatmentAt = request.StartTreatmentAt,
            Title = title,
            Summary = string.Empty,
            Content = string.Empty,
            EffectTags = string.Empty,
            SortOrder = request.SortOrder ?? existing?.SortOrder ?? NextCustomerFeedbackSortOrder(state, secondary.Id),
            Featured = request.Featured ?? existing?.Featured ?? true,
            Active = request.Active ?? existing?.Active ?? true,
            CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static int NextCustomerFeedbackSortOrder(PlatformState state, string secondaryCategoryId)
    {
        var maxSortOrder = state.CustomerFeedbacks
            .Where(item => string.Equals(item.SecondaryCategoryId, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.SortOrder)
            .DefaultIfEmpty(0)
            .Max();

        return maxSortOrder + 1;
    }

    private static List<string> NormalizeCustomerFeedbackSymptomIds(IEnumerable<string> validIds, List<string>? requestedIds, string fieldName)
    {
        var validSet = validIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normalized = (requestedIds ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var invalid = normalized.FirstOrDefault(item => !validSet.Contains(item));
        if (!string.IsNullOrWhiteSpace(invalid))
        {
            throw new InvalidOperationException($"{fieldName}包含不属于当前二级分类的词条。");
        }

        return normalized;
    }

    private static bool CustomerFeedbackMatchesKeyword(PlatformState state, CustomerFeedback feedback, string keyword)
    {
        var (primary, secondary) = ResolveFeedbackCategories(state, feedback);
        var symptomNames = ResolveFeedbackSymptomNames(secondary, feedback);
        return ContainsKeyword(feedback.AnonymousName, keyword) ||
            ContainsKeyword(feedback.AgeRange, keyword) ||
            ContainsKeyword(feedback.DirectionText, keyword) ||
            ContainsKeyword(feedback.CycleText, keyword) ||
            ContainsKeyword(feedback.Title, keyword) ||
            ContainsKeyword(feedback.Summary, keyword) ||
            ContainsKeyword(feedback.Content, keyword) ||
            ContainsKeyword(feedback.EffectTags, keyword) ||
            ContainsKeyword(primary?.Name, keyword) ||
            ContainsKeyword(secondary?.Name, keyword) ||
            symptomNames.Common.Any(item => ContainsKeyword(item, keyword)) ||
            symptomNames.Extra.Any(item => ContainsKeyword(item, keyword));
    }

    private static object MapAdminCustomerFeedback(PlatformState state, CustomerFeedback feedback)
    {
        var (primary, secondary) = ResolveFeedbackCategories(state, feedback);
        var symptomNames = ResolveFeedbackSymptomNames(secondary, feedback);
        var media = MapCustomerFeedbackMediaList(state, feedback.Id);
        var beforeMedia = MapCustomerFeedbackMediaStage(media, "before");
        var afterMedia = MapCustomerFeedbackMediaStage(media, "after");
        return new
        {
            feedback.Id,
            feedback.PrimaryCategoryId,
            feedback.SecondaryCategoryId,
            PrimaryCategoryName = primary?.Name ?? "--",
            SecondaryCategoryName = secondary?.Name ?? "--",
            feedback.CommonSymptomIds,
            feedback.ExtraSymptomIds,
            CommonSymptomNames = symptomNames.Common,
            ExtraSymptomNames = symptomNames.Extra,
            feedback.AnonymousName,
            feedback.AgeRange,
            feedback.DirectionText,
            feedback.CycleText,
            feedback.StartTreatmentAt,
            feedback.Title,
            feedback.Summary,
            feedback.Content,
            feedback.EffectTags,
            EffectTagList = SplitFeedbackTags(feedback.EffectTags),
            Media = media,
            BeforeMedia = beforeMedia,
            AfterMedia = afterMedia,
            feedback.SortOrder,
            feedback.Featured,
            feedback.Active,
            feedback.CreatedAt,
            feedback.UpdatedAt
        };
    }

    private static object MapMemberCustomerFeedbackCard(PlatformState state, CustomerFeedback feedback)
    {
        var (primary, secondary) = ResolveFeedbackCategories(state, feedback);
        var symptomNames = ResolveFeedbackSymptomNames(secondary, feedback);
        var media = MapCustomerFeedbackMediaList(state, feedback.Id);
        var beforeMedia = MapCustomerFeedbackMediaStage(media, "before");
        var afterMedia = MapCustomerFeedbackMediaStage(media, "after");
        return new
        {
            feedback.Id,
            feedback.AnonymousName,
            feedback.AgeRange,
            DirectionText = string.IsNullOrWhiteSpace(feedback.DirectionText)
                ? $"{primary?.Name ?? ""} · {secondary?.Name ?? ""}".Trim(' ', '·')
                : feedback.DirectionText,
            feedback.CycleText,
            feedback.StartTreatmentAt,
            feedback.Title,
            feedback.Summary,
            EffectTags = SplitFeedbackTags(feedback.EffectTags),
            Media = media,
            BeforeMedia = beforeMedia,
            AfterMedia = afterMedia,
            HasVideo = CustomerFeedbackHasVideo(state, feedback.Id),
            PrimaryCategoryId = primary?.Id ?? feedback.PrimaryCategoryId,
            PrimaryCategoryName = primary?.Name ?? "",
            SecondaryCategoryId = secondary?.Id ?? feedback.SecondaryCategoryId,
            SecondaryCategoryName = secondary?.Name ?? "",
            CommonSymptoms = symptomNames.Common,
            ExtraSymptoms = symptomNames.Extra,
            feedback.UpdatedAt
        };
    }

    private static object MapMemberCustomerFeedbackDetail(PlatformState state, CustomerFeedback feedback)
    {
        var (primary, secondary) = ResolveFeedbackCategories(state, feedback);
        var symptomNames = ResolveFeedbackSymptomNames(secondary, feedback);
        var media = MapCustomerFeedbackMediaList(state, feedback.Id);
        var beforeMedia = MapCustomerFeedbackMediaStage(media, "before");
        var afterMedia = MapCustomerFeedbackMediaStage(media, "after");
        return new
        {
            feedback.Id,
            feedback.AnonymousName,
            feedback.AgeRange,
            DirectionText = string.IsNullOrWhiteSpace(feedback.DirectionText)
                ? $"{primary?.Name ?? ""} · {secondary?.Name ?? ""}".Trim(' ', '·')
                : feedback.DirectionText,
            feedback.CycleText,
            feedback.StartTreatmentAt,
            feedback.Title,
            feedback.Summary,
            feedback.Content,
            EffectTags = SplitFeedbackTags(feedback.EffectTags),
            Media = media,
            BeforeMedia = beforeMedia,
            AfterMedia = afterMedia,
            HasVideo = CustomerFeedbackHasVideo(state, feedback.Id),
            PrimaryCategoryId = primary?.Id ?? feedback.PrimaryCategoryId,
            PrimaryCategoryName = primary?.Name ?? "",
            SecondaryCategoryId = secondary?.Id ?? feedback.SecondaryCategoryId,
            SecondaryCategoryName = secondary?.Name ?? "",
            CommonSymptoms = symptomNames.Common,
            ExtraSymptoms = symptomNames.Extra,
            feedback.UpdatedAt
        };
    }

    private static object MapFeedbackCategoryOption(SyndromeCategory category)
        => new
        {
            category.Id,
            category.Name,
            category.Description,
            category.Active,
            Children = category.Children
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Name)
                .Select(child => new
                {
                    child.Id,
                    child.Name,
                    child.Description,
                    child.Active,
                    CommonSymptoms = child.CommonSymptoms.OrderBy(item => item.SortOrder).Select(item => new { item.Id, item.Name, item.Active }).ToList(),
                    ExtraSymptoms = child.ExtraSymptoms.OrderBy(item => item.SortOrder).Select(item => new { item.Id, item.Name, item.Active }).ToList()
                })
                .ToList()
        };

    private static (SyndromeCategory? Primary, SyndromeChildCategory? Secondary) ResolveFeedbackCategories(PlatformState state, CustomerFeedback feedback)
    {
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, feedback.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase));
        var secondary = primary?.Children.FirstOrDefault(item => string.Equals(item.Id, feedback.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? state.Categories.SelectMany(item => item.Children).FirstOrDefault(item => string.Equals(item.Id, feedback.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase));
        return (primary, secondary);
    }

    private static (List<string> Common, List<string> Extra) ResolveFeedbackSymptomNames(SyndromeChildCategory? secondary, CustomerFeedback feedback)
    {
        if (secondary is null)
        {
            return ([], []);
        }

        var common = secondary.CommonSymptoms
            .Where(item => feedback.CommonSymptomIds.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .Select(item => item.Name)
            .ToList();
        var extra = secondary.ExtraSymptoms
            .Where(item => feedback.ExtraSymptomIds.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .Select(item => item.Name)
            .ToList();
        return (common, extra);
    }

    private static List<string> SplitFeedbackTags(string? value)
        => (value ?? string.Empty)
            .Split(['，', ',', '、', '|', '/', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

    private static void ReplaceCustomerFeedbackMedia(PlatformState state, string feedbackId, List<CustomerFeedbackMediaRequest>? mediaItems)
    {
        state.CustomerFeedbackMedia.RemoveAll(item => string.Equals(item.FeedbackId, feedbackId, StringComparison.OrdinalIgnoreCase));

        var normalized = (mediaItems ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item.StorageUrl))
            .Select((item, index) => new CustomerFeedbackMedia
            {
                Id = string.IsNullOrWhiteSpace(item.Id) ? NextId(state, "customerFeedbackMedia", "feedback-media-") : item.Id.Trim(),
                FeedbackId = feedbackId,
                MediaType = NormalizeCustomerFeedbackMediaType(item.MediaType),
                MediaStage = NormalizeCustomerFeedbackMediaStage(item.MediaStage),
                StorageUrl = NormalizeLimitedText(item.StorageUrl, 500, "客户反馈媒体地址"),
                SortOrder = item.SortOrder is > 0 ? item.SortOrder.Value : index + 1,
                CreatedAt = DateTime.UtcNow
            })
            .Where(item => !string.IsNullOrWhiteSpace(item.MediaType))
            .Where(item => !string.IsNullOrWhiteSpace(item.MediaStage))
            .OrderBy(item => item.MediaStage == "after" ? 1 : 0)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .GroupBy(item => item.MediaStage, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            }))
            .ToList();

        state.CustomerFeedbackMedia.AddRange(normalized);
    }

    private static string NormalizeCustomerFeedbackMediaType(string? mediaType)
    {
        var normalized = mediaType?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized switch
        {
            "image" or "cover_image" or "gallery_image" => "image",
            "video" => "video",
            _ => string.Empty
        };
    }

    private static string NormalizeCustomerFeedbackMediaStage(string? mediaStage)
    {
        var normalized = mediaStage?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized switch
        {
            "after" or "post" or "after_treatment" or "treatment_after" => "after",
            "before" or "pre" or "before_treatment" or "treatment_before" => "before",
            _ => "before"
        };
    }

    private static List<object> MapCustomerFeedbackMediaList(PlatformState state, string feedbackId)
        => state.CustomerFeedbackMedia
            .Where(item => string.Equals(item.FeedbackId, feedbackId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.MediaStage == "after" ? 1 : 0)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Select(MapCustomerFeedbackMedia)
            .ToList();

    private static List<object> MapCustomerFeedbackMediaStage(List<object> media, string stage)
        => media
            .Where(item =>
            {
                var property = item.GetType().GetProperty("MediaStage");
                return string.Equals(property?.GetValue(item)?.ToString(), stage, StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

    private static object MapCustomerFeedbackMedia(CustomerFeedbackMedia media)
        => new
        {
            media.Id,
            media.FeedbackId,
            media.MediaType,
            media.MediaStage,
            media.StorageUrl,
            media.SortOrder,
            media.CreatedAt
        };

    private static bool CustomerFeedbackHasVideo(PlatformState state, string feedbackId)
        => state.CustomerFeedbackMedia.Any(item =>
            string.Equals(item.FeedbackId, feedbackId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.MediaType, "video", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<ConsultationSession> GetDiaryAvailableSessions(PlatformState state, string memberId)
        => state.Sessions
            .Where(item => string.Equals(item.MemberId, memberId, StringComparison.OrdinalIgnoreCase))
            .Where(IsDiaryEligibleSession)
            .OrderByDescending(item => item.EndedAt ?? item.AcceptedAt ?? item.QueuedAt);

    private static bool IsDiaryEligibleSession(ConsultationSession session)
    {
        if (string.Equals(session.Status, "queued", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(session.Status, "cancelled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(session.Status, "expired", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(session.ConsultantId) || session.EndedAt.HasValue || !string.IsNullOrWhiteSpace(session.PlanId);
    }

    private static bool IsSoftDeleted(string? status, DateTime? deletedAt)
        => deletedAt.HasValue || string.Equals(status, "deleted", StringComparison.OrdinalIgnoreCase);

    private static bool ContainsKeyword(string? source, string keyword)
        => !string.IsNullOrWhiteSpace(source) && source.Contains(keyword, StringComparison.OrdinalIgnoreCase);

    private static string ResolveMemberName(PlatformState state, string? memberId)
    {
        if (string.IsNullOrWhiteSpace(memberId))
        {
            return string.Empty;
        }

        return state.Members.FirstOrDefault(item => string.Equals(item.Id, memberId, StringComparison.OrdinalIgnoreCase))?.Name ?? string.Empty;
    }

    private static object MapDiaryMember(Member member) => new
    {
        member.Id,
        member.Name,
        member.Phone,
        member.LevelKey,
        member.PromotionRole,
        member.CityName
    };

    private static object MapDiarySession(PlatformState state, ConsultationSession session)
    {
        var consultant = state.Consultants.FirstOrDefault(item => string.Equals(item.Id, session.ConsultantId, StringComparison.OrdinalIgnoreCase));
        return new
        {
            session.Id,
            session.SessionNo,
            session.ServiceMode,
            session.Status,
            session.QueuedAt,
            session.AcceptedAt,
            session.EndedAt,
            session.PlanId,
            session.PaymentId,
            Consultant = consultant is null ? null : new { consultant.Id, consultant.Name, consultant.Account }
        };
    }

    private static object MapTherapyDiaryPost(PlatformState state, TherapyDiaryPost post)
    {
        var member = state.Members.FirstOrDefault(item => string.Equals(item.Id, post.MemberId, StringComparison.OrdinalIgnoreCase));
        var session = state.Sessions.FirstOrDefault(item => string.Equals(item.Id, post.SessionId, StringComparison.OrdinalIgnoreCase));
        var attachments = state.TherapyDiaryAttachments
            .Where(item => string.Equals(item.PostId, post.Id, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .Select(item => new
            {
                item.Id,
                item.PostId,
                item.Type,
                TypeLabel = DiaryAttachmentTypeLabel(item.Type),
                item.StorageUrl,
                item.SortOrder,
                item.DurationSeconds,
                item.CreatedAt
            })
            .ToList();
        var comments = state.TherapyDiaryComments
            .Where(item => string.Equals(item.PostId, post.Id, StringComparison.OrdinalIgnoreCase))
            .Where(item => !IsSoftDeleted(item.Status, item.DeletedAt))
            .OrderBy(item => item.CreatedAt)
            .Select(item => new
            {
                item.Id,
                item.PostId,
                item.AuthorRole,
                AuthorRoleLabel = DiaryAuthorRoleLabel(item.AuthorRole),
                item.AuthorId,
                AuthorName = ResolveDiaryAuthorName(state, item.AuthorRole, item.AuthorId),
                item.ContentText,
                item.Status,
                item.CreatedAt
            })
            .ToList();

        return new
        {
            post.Id,
            post.MemberId,
            Member = member is null ? null : MapDiaryMember(member),
            post.SessionId,
            Session = session is null ? null : MapDiarySession(state, session),
            post.ContentText,
            post.Visibility,
            post.Status,
            post.CreatedAt,
            post.UpdatedAt,
            Attachments = attachments,
            Comments = comments,
            ConsultantReplied = comments.Any(item => string.Equals(item.AuthorRole, "consultant", StringComparison.OrdinalIgnoreCase))
        };
    }

    private static string ResolveDiaryAuthorName(PlatformState state, string role, string authorId)
        => role switch
        {
            "member" => state.Members.FirstOrDefault(item => string.Equals(item.Id, authorId, StringComparison.OrdinalIgnoreCase))?.Name ?? "会员",
            "consultant" => state.Consultants.FirstOrDefault(item => string.Equals(item.Id, authorId, StringComparison.OrdinalIgnoreCase))?.Name ?? "顾问",
            "admin" => state.Admins.FirstOrDefault(item => string.Equals(item.Id, authorId, StringComparison.OrdinalIgnoreCase))?.Name ?? "管理员",
            _ => "系统"
        };

    private static string NormalizeDiaryAttachmentType(string? type)
    {
        var normalized = NormalizeOptionalText(type).ToLowerInvariant();
        return normalized switch
        {
            "video" => "video",
            "audio" or "voice" or "voice_note" => "audio",
            _ => "image"
        };
    }

    private static string DiaryAttachmentTypeLabel(string type) => type switch
    {
        "video" => "视频",
        "audio" => "语音",
        _ => "图片"
    };

    private static string NormalizeDiaryAuthorRole(string? role)
    {
        var normalized = NormalizeOptionalText(role).ToLowerInvariant();
        return normalized is "consultant" or "admin" ? normalized : "member";
    }

    private static string DiaryAuthorRoleLabel(string role) => role switch
    {
        "consultant" => "顾问",
        "admin" => "管理员",
        _ => "会员"
    };

    private static object MapWalletTransaction(WalletTransaction transaction) => new
    {
        transaction.Id,
        transaction.MemberId,
        transaction.Type,
        TypeLabel = WalletTransactionTypeLabel(transaction.Type),
        transaction.Amount,
        transaction.BalanceAfter,
        transaction.Direction,
        transaction.ReferenceType,
        transaction.ReferenceId,
        transaction.Remark,
        transaction.CreatedAt
    };

    private static object MapProductMedia(ProductMedia media) => new
    {
        media.Id,
        media.ProductId,
        media.MediaType,
        MediaTypeLabel = ProductMediaTypeLabel(media.MediaType),
        media.StorageUrl,
        media.SortOrder,
        media.IsCover,
        media.CreatedAt
    };

    private static Dictionary<string, List<ProductMedia>> BuildProductMediaLookup(PlatformState state)
        => state.ProductMedia
            .GroupBy(item => item.ProductId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(item => item.SortOrder).ThenBy(item => item.CreatedAt).ToList(),
                StringComparer.OrdinalIgnoreCase);

    private static object MapMemberProductCard(
        PlatformState state,
        Dictionary<string, List<ProductMedia>> productMediaLookup,
        Product product)
    {
        productMediaLookup.TryGetValue(product.Id, out var media);
        var cover = ResolveProductCoverMedia(media);
        var role = ResolveProductRole(product);
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, product.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase));
        var secondary = primary?.Children.FirstOrDefault(item => string.Equals(item.Id, product.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase));

        return new
        {
            product.Id,
            product.Sku,
            product.ProductNumber,
            product.Name,
            product.Line,
            product.Price,
            product.BaseSalesCount,
            SalesCount = Math.Max(0, product.BaseSalesCount),
            product.HomeRecommended,
            product.HomeRecommendSortOrder,
            product.HomeRecommendBadge,
            product.HomeRecommendText,
            product.TeaAddonGiftEnabled,
            product.SuitableFor,
            product.Contraindications,
            product.PrimaryCategoryId,
            PrimaryCategoryName = primary?.Name ?? string.Empty,
            product.SecondaryCategoryId,
            SecondaryCategoryName = secondary?.Name ?? string.Empty,
            ExtraSymptomIds = product.ExtraSymptomIds,
            ExtraSymptomNames = product.ExtraSymptomIds
                .Select(id => CreateExtraSymptomLookup(state).TryGetValue(id, out var name) ? name : string.Empty)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList(),
            ProductRole = role,
            ProductRoleLabel = role == "addon" ? "附品" : "主品",
            IsTeaDrink = false,
            CoverImageUrl = cover?.StorageUrl ?? string.Empty,
            GalleryImageCount = media?.Count(item => string.Equals(item.MediaType, "gallery_image", StringComparison.OrdinalIgnoreCase)) ?? 0,
            HasVideo = media?.Any(item => string.Equals(item.MediaType, "video", StringComparison.OrdinalIgnoreCase)) ?? false
        };
    }

    private static object MapTeaTreatmentSolution(
        PlatformState state,
        Dictionary<string, List<ProductMedia>> productMediaLookup,
        TeaTreatmentSolution solution)
    {
        var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, solution.ProductId, StringComparison.OrdinalIgnoreCase));
        productMediaLookup.TryGetValue(solution.ProductId, out var media);
        var cover = ResolveProductCoverMedia(media);

        return new
        {
            solution.Id,
            solution.SecondaryCategoryId,
            solution.ProductId,
            ImageUrl = string.IsNullOrWhiteSpace(solution.ImageUrl) ? cover?.StorageUrl ?? string.Empty : solution.ImageUrl,
            solution.Name,
            solution.Description,
            solution.Days,
            solution.Price,
            solution.Tags,
            solution.SortOrder,
            solution.Active,
            solution.CreatedAt,
            solution.UpdatedAt,
            ProductName = product?.Name ?? string.Empty,
            ProductPrice = product?.Price ?? 0m
        };
    }

    private static object MapWellnessClassArticle(PlatformState state, WellnessClassArticle article, bool includeDetail)
    {
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, article.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase));
        var secondary = primary?.Children.FirstOrDefault(item => string.Equals(item.Id, article.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase));

        return new
        {
            article.Id,
            article.Title,
            article.Summary,
            article.CoverImageUrl,
            article.VideoUrl,
            ContentHtml = includeDetail ? article.ContentHtml : string.Empty,
            article.PrimaryCategoryId,
            PrimaryCategoryName = primary?.Name ?? string.Empty,
            article.SecondaryCategoryId,
            SecondaryCategoryName = secondary?.Name ?? string.Empty,
            article.RelatedSolutionIds,
            article.AuthorName,
            article.VideoDurationSeconds,
            article.ViewCount,
            article.Tags,
            article.SortOrder,
            article.Featured,
            article.BannerFeatured,
            article.Active,
            article.PublishedAt,
            article.CreatedAt,
            article.UpdatedAt,
            HasVideo = !string.IsNullOrWhiteSpace(article.VideoUrl)
        };
    }

    private static List<object> ResolveWellnessRelatedSolutions(PlatformState state, WellnessClassArticle article)
    {
        var productMediaLookup = BuildProductMediaLookup(state);
        var manual = article.RelatedSolutionIds
            .Select(id => state.TeaTreatmentSolutions.FirstOrDefault(item => item.Active && string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(item => item is not null)
            .Cast<TeaTreatmentSolution>()
            .ToList();

        var solutions = manual.Count > 0
            ? manual
            : state.TeaTreatmentSolutions
                .Where(item => item.Active &&
                    (!string.IsNullOrWhiteSpace(article.SecondaryCategoryId)
                        ? string.Equals(item.SecondaryCategoryId, article.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase)
                        : IsSolutionInPrimaryCategory(state, item, article.PrimaryCategoryId)))
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
                .Take(3)
                .ToList();

        return solutions.Select(item => MapTeaTreatmentSolution(state, productMediaLookup, item)).ToList();
    }

    private static bool IsSolutionInPrimaryCategory(PlatformState state, TeaTreatmentSolution solution, string primaryCategoryId)
        => state.Categories
            .FirstOrDefault(item => string.Equals(item.Id, primaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?.Children.Any(child => string.Equals(child.Id, solution.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase)) == true;

    private static string WalletTransactionTypeLabel(string type) => type switch
    {
        "settlement_transfer_in" => "结算单转入",
        "admin_recharge" => "后台充值",
        "order_payment_out" => "订单支付扣款",
        "order_refund_in" => "订单退款退回",
        _ => "钱包流水"
    };

    private static string ProductMediaTypeLabel(string type) => type switch
    {
        "cover_image" => "主图",
        "gallery_image" => "辅图",
        "video" => "视频",
        _ => "产品媒体"
    };

    private static string MapUploadAssetType(string kind) => kind switch
    {
        "image" => "upload_image",
        "video" => "upload_video",
        "audio" => "voice_note",
        _ => "upload_image"
    };

    private static SyndromeChildCategory FindSecondaryCategory(PlatformState state, string secondaryCategoryId)
        => state.Categories
            .SelectMany(item => item.Children)
            .FirstOrDefault(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

    private static TeaTreatmentSolution? ResolveTeaTreatmentSolutionForProduct(PlatformState state, Product product, string? solutionId)
    {
        var solutions = state.TeaTreatmentSolutions
            .Where(item =>
                item.Active &&
                string.Equals(item.ProductId, product.Id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.SecondaryCategoryId, product.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .ToList();

        if (!string.IsNullOrWhiteSpace(solutionId))
        {
            return solutions.FirstOrDefault(item => string.Equals(item.Id, solutionId.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("所选调理方案不存在或已停用。");
        }

        return solutions.FirstOrDefault();
    }

    private static TeaTreatmentSolution FindTeaTreatmentSolution(PlatformState state, string solutionId)
        => state.TeaTreatmentSolutions.FirstOrDefault(item => string.Equals(item.Id, solutionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

    private static (SyndromeChildCategory Child, ExtraSymptom Symptom) FindExtraSymptom(PlatformState state, string extraSymptomId)
    {
        foreach (var child in state.Categories.SelectMany(item => item.Children))
        {
            var symptom = child.ExtraSymptoms.FirstOrDefault(item => string.Equals(item.Id, extraSymptomId, StringComparison.OrdinalIgnoreCase));
            if (symptom is not null)
            {
                return (child, symptom);
            }
        }

        throw new KeyNotFoundException();
    }

    private static (SyndromeChildCategory Child, CommonSymptom Symptom) FindCommonSymptom(PlatformState state, string commonSymptomId)
    {
        foreach (var child in state.Categories.SelectMany(item => item.Children))
        {
            var symptom = child.CommonSymptoms.FirstOrDefault(item => string.Equals(item.Id, commonSymptomId, StringComparison.OrdinalIgnoreCase));
            if (symptom is not null)
            {
                return (child, symptom);
            }
        }

        throw new KeyNotFoundException();
    }

    private static void ValidateCommonSymptomName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("常见症状名称不能为空。");
        }

        NormalizeLimitedText(name, 60, "常见症状名称");
    }

    private static void ValidateExtraSymptomName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("附加症状名称不能为空。");
        }

        NormalizeLimitedText(name, 60, "附加症状名称");
    }

    private static void ValidatePrimaryCategoryName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("调理大类名称不能为空。");
        }

        NormalizeLimitedText(name, 60, "调理大类名称");
    }

    private static void ValidateSecondaryCategoryName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("二级分类名称不能为空。");
        }

        NormalizeLimitedText(name, 60, "二级分类名称");
    }

    private static string NormalizeCategoryDescription(string? description)
        => NormalizeLimitedText(description, 200, "一句话描述");

    private static string NormalizeImageUrl(string? value, string fieldName)
    {
        var normalized = NormalizeLimitedText(value, 500, fieldName);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        if (normalized.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("/", StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        throw new InvalidOperationException($"{fieldName}必须是图片地址或图片 dataUrl。");
    }

    private static string NormalizeMediaUrl(string? value, string fieldName)
    {
        var normalized = NormalizeLimitedText(value, 500, fieldName);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        if (normalized.StartsWith("data:video/", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("/", StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        throw new InvalidOperationException($"{fieldName}必须是视频地址或视频 dataUrl。");
    }

    private static string NormalizeMemberHomeBackgroundImageUrl(string? value)
    {
        var normalized = NormalizeImageUrl(value, "会员端首页背景图");
        return string.IsNullOrWhiteSpace(normalized) ? "/assets/member-home-bg.svg" : normalized;
    }

    private static string NormalizeMemberHomeBrandLogoImageUrl(string? value)
        => NormalizeImageUrl(value, "会员端首页 Logo");

    private static string NormalizeMemberHomeBrandName(string? value)
    {
        var normalized = NormalizeLimitedText(value, 30, "会员端首页品牌名");
        return string.IsNullOrWhiteSpace(normalized) ? "一方食养馆" : normalized;
    }

    private static string NormalizeMemberHomeBrandDescription(string? value)
    {
        var normalized = NormalizeLimitedText(value, 60, "会员端首页品牌描述");
        return string.IsNullOrWhiteSpace(normalized) ? "一人一方 · 药膳食养会员制" : normalized;
    }

    private static string NormalizePrimaryCategoryHomeGroup(string? homeGroup)
    {
        var normalized = string.IsNullOrWhiteSpace(homeGroup)
            ? "common_disease"
            : homeGroup.Trim().ToLowerInvariant();

        return normalized switch
        {
            "viscera" => "viscera",
            "common_disease" => "common_disease",
            "nodule_polyp" => "nodule_polyp",
            _ => throw new InvalidOperationException("首页分区归属只能选择五脏六腑、常见病症或结节息肉。")
        };
    }

    private static string NormalizeHomeSectionId(PlatformState state, string? homeSectionId, string? fallbackHomeGroup)
    {
        var normalized = homeSectionId?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            var section = state.HomeCategorySections.FirstOrDefault(item => string.Equals(item.Id, normalized, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("请选择有效的首页分区。");
            return section.Id;
        }

        var fallbackGroup = NormalizePrimaryCategoryHomeGroup(fallbackHomeGroup);
        return fallbackGroup switch
        {
            "viscera" => "home-section-viscera",
            "nodule_polyp" => "home-section-nodule",
            _ => "home-section-common"
        };
    }

    private static string NormalizeHomeGroupFromSection(PlatformState state, string? homeSectionId, string? fallbackHomeGroup)
    {
        var normalized = homeSectionId?.Trim() ?? string.Empty;
        var section = state.HomeCategorySections.FirstOrDefault(item => string.Equals(item.Id, normalized, StringComparison.OrdinalIgnoreCase));
        if (section is null)
        {
            return NormalizePrimaryCategoryHomeGroup(fallbackHomeGroup);
        }

        return section.RouteType switch
        {
            "viscera" => "viscera",
            "nodule" => "nodule_polyp",
            _ => "common_disease"
        };
    }

    private static List<object> BuildHomeCategorySectionsResponse(PlatformState state)
    {
        var categories = state.Categories
            .Where(category => category.Active)
            .Select(CloneCategoryWithDefaultLogo)
            .ToList();

        return state.HomeCategorySections
            .Where(section => section.Active)
            .OrderBy(section => section.SortOrder)
            .ThenBy(section => section.Id)
            .Select(section => new
            {
                section.Id,
                section.Code,
                section.Title,
                section.Subtitle,
                section.MoreLabel,
                section.RouteType,
                section.SortOrder,
                Items = categories
                    .Where(category => string.Equals(category.HomeSectionId, section.Id, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(category => category.SortOrder)
                    .ThenBy(category => category.Id)
                    .ToList()
            })
            .Where(section => section.Items.Count > 0)
            .Cast<object>()
            .ToList();
    }

    private static SyndromeCategory CloneCategoryWithDefaultLogo(SyndromeCategory category) => new()
    {
        Id = category.Id,
        Name = category.Name,
        Description = category.Description,
        LogoImageUrl = ResolveDefaultCategoryLogoImageUrl(category),
        HomeGroup = category.HomeGroup,
        HomeSectionId = category.HomeSectionId,
        FunctionDescriptionEnabled = category.FunctionDescriptionEnabled,
        FunctionDescriptionHtml = category.FunctionDescriptionHtml,
        SortOrder = category.SortOrder,
        Active = category.Active,
        Children = category.Children
    };

    private static string ResolveDefaultCategoryLogoImageUrl(SyndromeCategory category)
    {
        if (!string.IsNullOrWhiteSpace(category.LogoImageUrl))
        {
            return category.LogoImageUrl;
        }

        return category.Name switch
        {
            "肝" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-1.png",
            "心" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-2.png",
            "肾" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-3.png",
            "肺" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-4.png",
            "脾胃" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-5.png",
            "胆" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-6.png",
            "小肠大肠" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-7.png",
            "膀胱三焦" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-8.png",
            "亚健康" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-9.png",
            "高频病症上" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-10.png",
            "高频病症下" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-11.png",
            "四高问题" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-12.png",
            "疼痛问题" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-13.png",
            "女性问题" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-14.png",
            "男性问题" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-15.png",
            "疑难病症" => "http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-16.png",
            _ => string.Empty
        };
    }

    private static readonly HashSet<string> AllowedFunctionDescriptionFontSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        "14px",
        "16px",
        "18px",
        "20px",
        "24px"
    };

    private static string NormalizeFunctionDescriptionHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var sanitized = html.Trim();
        sanitized = Regex.Replace(sanitized, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        sanitized = Regex.Replace(sanitized, @"<\s*(script|style|iframe|object|embed|link|meta)[^>]*>.*?<\s*/\s*\1\s*>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        sanitized = Regex.Replace(sanitized, @"<[^>]+>", NormalizeFunctionDescriptionTag, RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(sanitized, @"\s{2,}", " ").Trim();

        if (sanitized.Length > 2000)
        {
            throw new InvalidOperationException("功能描述最多 2000 个字符。");
        }

        return sanitized;
    }

    private static string NormalizeFunctionDescriptionTag(Match match)
    {
        var tag = match.Value;
        var tagMatch = Regex.Match(tag, @"^<\s*(/?)\s*([a-z0-9]+)([^>]*)/?>$", RegexOptions.IgnoreCase);
        if (!tagMatch.Success)
        {
            return string.Empty;
        }

        var closing = tagMatch.Groups[1].Value == "/";
        var name = tagMatch.Groups[2].Value.ToLowerInvariant();
        var attributes = tagMatch.Groups[3].Value;

        return name switch
        {
            "p" => closing ? "</p>" : "<p>",
            "br" => "<br>",
            "strong" or "b" => closing ? "</strong>" : "<strong>",
            "span" => closing ? "</span>" : BuildAllowedFunctionDescriptionSpan(attributes),
            _ => string.Empty
        };
    }

    private static string BuildAllowedFunctionDescriptionSpan(string attributes)
    {
        var styles = new List<string>();
        var styleMatch = Regex.Match(attributes, @"style\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
        if (styleMatch.Success)
        {
            var style = styleMatch.Groups[1].Value;
            var fontSizeMatch = Regex.Match(style, @"font-size\s*:\s*(14px|16px|18px|20px|24px)", RegexOptions.IgnoreCase);
            if (fontSizeMatch.Success && AllowedFunctionDescriptionFontSizes.Contains(fontSizeMatch.Groups[1].Value))
            {
                styles.Add($"font-size: {fontSizeMatch.Groups[1].Value.ToLowerInvariant()};");
            }

            var fontWeightMatch = Regex.Match(style, @"font-weight\s*:\s*(600|700|800|bold)", RegexOptions.IgnoreCase);
            if (fontWeightMatch.Success)
            {
                var fontWeight = fontWeightMatch.Groups[1].Value.Equals("bold", StringComparison.OrdinalIgnoreCase) ? "700" : fontWeightMatch.Groups[1].Value;
                styles.Add($"font-weight: {fontWeight};");
            }
        }

        return styles.Count == 0
            ? "<span>"
            : $"<span style=\"{string.Join(" ", styles)}\">";
    }

    private static string NormalizeTongueDescription(string? description)
        => NormalizeLimitedText(description, 500, "舌象描述");

    private static string NormalizeSearchHotKeyword(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            throw new InvalidOperationException("热门词不能为空。");
        }

        return NormalizeLimitedText(keyword, 30, "热门词");
    }

    private static string NormalizeTreatmentCyclePromptText(string? promptText)
    {
        var normalized = NormalizeLimitedText(promptText, 200, "调理周期提示语");
        return string.IsNullOrWhiteSpace(normalized) ? DefaultTreatmentCyclePromptText : normalized;
    }

    private static List<TreatmentCycleOption> NormalizeTreatmentCycleOptionRequests(PlatformState state, List<TreatmentCycleOptionRequest>? requests, DateTime now)
    {
        var source = requests is { Count: > 0 }
            ? requests
            : DefaultTreatmentCycleOptions()
                .Select(item => new TreatmentCycleOptionRequest(item.Id, item.Days, item.Label, item.SortOrder, item.Active))
                .ToList();
        var seenDays = new HashSet<int>();
        var options = new List<TreatmentCycleOption>();

        foreach (var (request, index) in source.Select((item, index) => (item, index)))
        {
            var days = Math.Clamp(request.Days.GetValueOrDefault(), 1, 365);
            if (!seenDays.Add(days))
            {
                throw new InvalidOperationException("调理周期天数不能重复。");
            }

            var label = NormalizeLimitedText(request.Label, 50, "调理周期说明");
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new InvalidOperationException("调理周期说明不能为空。");
            }

            options.Add(new TreatmentCycleOption
            {
                Id = string.IsNullOrWhiteSpace(request.Id) ? NextId(state, "treatmentCycleOption", "cycle-option-") : request.Id.Trim(),
                Days = days,
                Label = label,
                SortOrder = Math.Max(1, request.SortOrder ?? index + 1),
                Active = request.Active ?? true,
                UpdatedAt = now
            });
        }

        return options
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Days)
            .ToList();
    }

    private static List<TreatmentCycleOption> DefaultTreatmentCycleOptions()
    {
        var now = DateTime.UtcNow;
        return
        [
            new() { Id = "cycle-option-10", Days = 10, Label = "尝试体验装", SortOrder = 1, Active = true, UpdatedAt = now },
            new() { Id = "cycle-option-20", Days = 20, Label = "精准调理周期", SortOrder = 2, Active = true, UpdatedAt = now },
            new() { Id = "cycle-option-30", Days = 30, Label = "慢性调理大周期", SortOrder = 3, Active = true, UpdatedAt = now }
        ];
    }

    private static List<MallBulkDiscountOption> NormalizeMallBulkDiscountOptionRequests(PlatformState state, List<MallBulkDiscountOptionRequest>? requests, DateTime now)
    {
        var source = requests is { Count: > 0 }
            ? requests
            : DefaultMallBulkDiscountOptions()
                .Select(item => new MallBulkDiscountOptionRequest(item.Id, item.PackageSize, item.Label, item.DiscountRate, item.SortOrder, item.Active, item.Recommended))
                .ToList();
        var seenPackageSizes = new HashSet<int>();
        var options = new List<MallBulkDiscountOption>();

        foreach (var (request, index) in source.Select((item, index) => (item, index)))
        {
            var packageSize = Math.Clamp(request.PackageSize.GetValueOrDefault(), 1, 999);
            if (!seenPackageSizes.Add(packageSize))
            {
                throw new InvalidOperationException("商城规格份数不能重复。");
            }

            var label = NormalizeLimitedText(request.Label, 30, "商城规格名称");
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new InvalidOperationException("商城规格名称不能为空。");
            }

            var discountRate = request.DiscountRate.GetValueOrDefault(100m);
            if (discountRate < 1m || discountRate > 100m)
            {
                throw new InvalidOperationException("商城多购折扣率必须在 1 到 100 之间。");
            }

            options.Add(new MallBulkDiscountOption
            {
                Id = string.IsNullOrWhiteSpace(request.Id) ? NextId(state, "mallBulkDiscountOption", "mall-bulk-") : request.Id.Trim(),
                PackageSize = packageSize,
                Label = label,
                DiscountRate = decimal.Round(discountRate, 2),
                SortOrder = Math.Max(1, request.SortOrder ?? index + 1),
                Active = request.Active ?? true,
                Recommended = request.Recommended ?? false,
                UpdatedAt = now
            });
        }

        return options
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.PackageSize)
            .ToList();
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

    private static object BuildTreatmentCycleSettingsResponse(PlatformState state)
    {
        var settings = state.TreatmentCycleSettings ?? new TreatmentCycleSettings();
        var options = (state.TreatmentCycleOptions.Count == 0 ? DefaultTreatmentCycleOptions() : state.TreatmentCycleOptions)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Days)
            .Select(item => new
            {
                item.Id,
                item.Days,
                item.Label,
                item.SortOrder,
                item.Active,
                item.UpdatedAt
            })
            .ToList();
        var activeOptions = options.Where(item => item.Active).ToList();
        var defaultDays = activeOptions.Any(item => item.Days == settings.DefaultDays)
            ? settings.DefaultDays
            : activeOptions.FirstOrDefault()?.Days ?? 20;

        return new
        {
            DefaultDays = defaultDays,
            PromptText = string.IsNullOrWhiteSpace(settings.PromptText) ? DefaultTreatmentCyclePromptText : settings.PromptText,
            Options = options,
            ActiveOptions = activeOptions,
            UpdatedAt = settings.UpdatedAt == default ? DateTime.UtcNow : settings.UpdatedAt
        };
    }

    private static object BuildMallBulkDiscountSettingsResponse(PlatformState state)
    {
        var settings = state.MallBulkDiscountSettings ?? new MallBulkDiscountSettings();
        var options = (state.MallBulkDiscountOptions.Count == 0 ? DefaultMallBulkDiscountOptions() : state.MallBulkDiscountOptions)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.PackageSize)
            .Select(item => new
            {
                item.Id,
                item.PackageSize,
                item.Label,
                item.DiscountRate,
                item.SortOrder,
                item.Active,
                item.Recommended,
                item.UpdatedAt
            })
            .ToList();
        var activeOptions = options.Where(item => item.Active).ToList();

        return new
        {
            Options = options,
            ActiveOptions = activeOptions,
            UpdatedAt = settings.UpdatedAt == default ? DateTime.UtcNow : settings.UpdatedAt
        };
    }

    private static object BuildTeaAddonGiftSettingsResponse(PlatformState state)
    {
        var settings = state.TeaAddonGiftSettings ?? new TeaAddonGiftSettings();
        return new
        {
            settings.GlobalFreeEnabled,
            UpdatedAt = settings.UpdatedAt == default ? DateTime.UtcNow : settings.UpdatedAt
        };
    }

    private static MallBulkDiscountOption ResolveMallBulkDiscountOption(PlatformState state, int? packageSize)
    {
        var options = (state.MallBulkDiscountOptions.Count == 0 ? DefaultMallBulkDiscountOptions() : state.MallBulkDiscountOptions)
            .Where(item => item.Active)
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.PackageSize)
            .ToList();
        if (options.Count == 0)
        {
            options = DefaultMallBulkDiscountOptions();
        }

        var requestedPackageSize = Math.Max(1, packageSize ?? options.First().PackageSize);
        return options.FirstOrDefault(item => item.PackageSize == requestedPackageSize) ?? options.First();
    }

    private static Dictionary<string, List<string>> BuildFoodMedicineMaterialTagLookup(PlatformState state)
        => state.FoodMedicineMaterialTags
            .Where(item => !string.IsNullOrWhiteSpace(item.MaterialId) && !string.IsNullOrWhiteSpace(item.Tag))
            .GroupBy(item => item.MaterialId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(item => item.Tag)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(item => item)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

    private static object MapFoodMedicineMaterial(FoodMedicineMaterial material, Dictionary<string, List<string>> tagsByMaterial)
    {
        tagsByMaterial.TryGetValue(material.Id, out var tags);
        return new
        {
            material.Id,
            material.Name,
            material.AliasNames,
            material.OfficialSourceBatch,
            material.Category,
            material.ImageUrl,
            material.NatureFlavor,
            material.TraditionalDirection,
            material.PlainEffectSummary,
            material.SuitableFor,
            material.UsageSuggestion,
            material.Cautions,
            material.NotForMedicalClaim,
            material.SortOrder,
            material.Active,
            material.UpdatedAt,
            Tags = tags ?? new List<string>()
        };
    }

    private static List<object> MapProductIngredients(List<ProductFoodMedicineIngredient> ingredients)
        => ingredients
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.MaterialName)
            .Select(item => new
            {
                item.Id,
                item.ProductId,
                item.MaterialId,
                item.MaterialName,
                item.MaterialCategory,
                item.MaterialOfficialSourceBatch,
                item.AmountGrams,
                Unit = "g",
                item.SortOrder,
                item.CreatedAt,
                item.UpdatedAt
            })
            .Cast<object>()
            .ToList();

    private static object MapMemberProductIngredient(PlatformState state, ProductFoodMedicineIngredient ingredient)
    {
        var material = state.FoodMedicineMaterials.FirstOrDefault(item => string.Equals(item.Id, ingredient.MaterialId, StringComparison.OrdinalIgnoreCase));
        return new
        {
            ingredient.MaterialId,
            MaterialName = material?.Name ?? ingredient.MaterialName,
            Category = material?.Category ?? ingredient.MaterialCategory,
            OfficialSourceBatch = material?.OfficialSourceBatch ?? ingredient.MaterialOfficialSourceBatch,
            ImageUrl = material?.ImageUrl ?? string.Empty,
            NatureFlavor = material?.NatureFlavor ?? string.Empty,
            TraditionalDirection = material?.TraditionalDirection ?? string.Empty,
            SortOrder = ingredient.SortOrder
        };
    }

    private static object MapAdminProductForMutation(PlatformState state, Product product)
    {
        var extraSymptomLookup = CreateExtraSymptomLookup(state);
        var productMediaLookup = BuildProductMediaLookup(state);
        productMediaLookup.TryGetValue(product.Id, out var media);
        var cover = ResolveProductCoverMedia(media);
        var galleryCount = media?.Count(entry => string.Equals(entry.MediaType, "gallery_image", StringComparison.OrdinalIgnoreCase)) ?? 0;
        var hasVideo = media?.Any(entry => string.Equals(entry.MediaType, "video", StringComparison.OrdinalIgnoreCase)) ?? false;

        return new
        {
            product.Id,
            product.Sku,
            product.ProductNumber,
            product.Name,
            product.Line,
            product.Price,
            product.BaseSalesCount,
            product.SortOrder,
            product.PrimaryCategoryId,
            product.SecondaryCategoryId,
            product.Tags,
            product.SuitableFor,
            product.Contraindications,
            product.HomeRecommended,
            product.HomeRecommendSortOrder,
            product.HomeRecommendBadge,
            product.HomeRecommendText,
            product.TeaAddonGiftEnabled,
            product.Active,
            product.CreatedAt,
            ExtraSymptomIds = product.ExtraSymptomIds,
            ExtraSymptomNames = product.ExtraSymptomIds
                .Select(id => extraSymptomLookup.TryGetValue(id, out var symptomName) ? symptomName : string.Empty)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList(),
            ProductRole = ResolveProductRole(product),
            ProductRoleLabel = ResolveProductRole(product) == "addon" ? "附品" : "主品",
            CoverImageUrl = cover?.StorageUrl ?? string.Empty,
            GalleryImageCount = galleryCount,
            HasVideo = hasVideo,
            IngredientCount = product.Ingredients.Count,
            Ingredients = MapProductIngredients(product.Ingredients)
        };
    }

    private static List<object> BuildActiveSearchHotKeywords(PlatformState state)
        => state.SearchHotKeywords
            .Where(item => item.Active && !string.IsNullOrWhiteSpace(item.Keyword))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Keyword)
            .Select(item => new
            {
                item.Id,
                item.Keyword,
                item.SortOrder
            })
            .Cast<object>()
            .ToList();

    private static string NormalizeImageDataUrl(string? imageUrl)
    {
        var normalized = (imageUrl ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        if (!normalized.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) &&
            !Uri.TryCreate(normalized, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("舌象照片格式不正确，请上传图片或填写有效图片地址。");
        }

        return NormalizeLimitedText(normalized, 500, "舌象照片地址");
    }

    private static WellnessClassArticle FindWellnessClassArticle(PlatformState state, string articleId)
        => state.WellnessClassArticles.FirstOrDefault(item => string.Equals(item.Id, articleId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException();

    private static void ApplyWellnessClassArticleRequest(PlatformState state, WellnessClassArticle article, WellnessClassArticleUpsertRequest request, DateTime now)
    {
        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, request.PrimaryCategoryId?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("请选择课堂所属调理大类。");
        var secondaryId = request.SecondaryCategoryId?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(secondaryId) &&
            !primary.Children.Any(item => string.Equals(item.Id, secondaryId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("所选二级分类不属于当前调理大类。");
        }

        article.Title = NormalizeLimitedText(request.Title, 120, "课堂标题");
        if (string.IsNullOrWhiteSpace(article.Title))
        {
            throw new InvalidOperationException("请填写课堂标题。");
        }

        article.Summary = NormalizeLimitedText(request.Summary, 500, "课堂摘要");
        article.CoverImageUrl = NormalizeImageUrl(request.CoverImageUrl, "课堂封面图");
        article.VideoUrl = NormalizeMediaUrl(request.VideoUrl, "课堂视频地址");
        article.ContentHtml = NormalizeFunctionDescriptionHtml(request.ContentHtml);
        article.PrimaryCategoryId = primary.Id;
        article.SecondaryCategoryId = secondaryId;
        article.RelatedSolutionIds = NormalizeExistingSolutionIds(state, request.RelatedSolutionIds);
        article.AuthorName = NormalizeLimitedText(request.AuthorName, 80, "作者/食养师");
        article.VideoDurationSeconds = Math.Max(0, request.VideoDurationSeconds ?? article.VideoDurationSeconds);
        article.Tags = NormalizeWellnessClassTags(request.Tags);
        article.SortOrder = request.SortOrder ?? (article.SortOrder > 0 ? article.SortOrder : NextWellnessClassSortOrder(state));
        article.Featured = request.Featured ?? article.Featured;
        article.BannerFeatured = request.BannerFeatured ?? article.BannerFeatured;
        article.Active = request.Active ?? article.Active;
        article.PublishedAt = request.PublishedAt?.ToUniversalTime() ?? (article.PublishedAt == default ? now : article.PublishedAt);
        article.UpdatedAt = now;
    }

    private static List<string> NormalizeExistingSolutionIds(PlatformState state, IEnumerable<string>? ids)
        => (ids ?? [])
            .Select(item => item?.Trim() ?? string.Empty)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(id => state.TeaTreatmentSolutions.Any(solution => string.Equals(solution.Id, id, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    private static List<string> NormalizeWellnessClassTags(IEnumerable<string>? tags)
        => (tags ?? [])
            .Select(item => NormalizeLimitedText(item, 30, "课堂标签"))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

    private static void ValidateProductRequest(PlatformState state, ProductUpsertRequest request, string? ignoreProductId = null)
    {
        if (string.IsNullOrWhiteSpace(request.Sku))
        {
            throw new InvalidOperationException("产品SKU不能为空。");
        }
        NormalizeLimitedText(request.Sku, 50, "产品SKU");

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new InvalidOperationException("产品名称不能为空。");
        }
        NormalizeLimitedText(request.Name, 60, "产品名称");

        if (string.IsNullOrWhiteSpace(request.Line))
        {
            throw new InvalidOperationException("请选择产品线。");
        }
        NormalizeLimitedText(request.Line, 50, "产品线");
        NormalizeLimitedText(request.SuitableFor, 300, "适用人群");
        NormalizeLimitedText(request.Contraindications, 300, "禁忌说明");

        if (request.Price <= 0)
        {
            throw new InvalidOperationException("产品价格必须大于0。");
        }

        if (request.BaseSalesCount is < 0 or > 999999)
        {
            throw new InvalidOperationException("基础销售包数必须在0到999999之间。");
        }

        if (string.IsNullOrWhiteSpace(request.PrimaryCategoryId))
        {
            throw new InvalidOperationException("请选择归属调理大类。");
        }

        var primary = state.Categories.FirstOrDefault(item => string.Equals(item.Id, request.PrimaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("所选调理大类不存在。");

        if (string.IsNullOrWhiteSpace(request.SecondaryCategoryId))
        {
            throw new InvalidOperationException("请选择归属二级分类。");
        }

        var secondary = primary.Children.FirstOrDefault(item => string.Equals(item.Id, request.SecondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("所选二级分类不属于当前调理大类。");

        var normalizedSku = request.Sku.Trim();
        if (state.Products.Any(item =>
                !string.Equals(item.Id, ignoreProductId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Sku, normalizedSku, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("已存在相同SKU的产品。");
        }

        var extraSymptomIds = request.ExtraSymptomIds?
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        var validExtraSymptomIds = secondary.ExtraSymptoms.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (extraSymptomIds.Any(item => !validExtraSymptomIds.Contains(item)))
        {
            throw new InvalidOperationException("附加症状必须归属于当前二级分类。");
        }
    }

    private static int NextPrimaryCategorySortOrder(PlatformState state)
        => state.Categories.Count == 0 ? 1 : state.Categories.Max(item => item.SortOrder) + 1;

    private static void NormalizePrimaryCategories(PlatformState state)
    {
        state.Categories = state.Categories
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            })
            .ToList();
    }

    private static int NextSecondaryCategorySortOrder(SyndromeCategory category)
        => category.Children.Count == 0 ? 1 : category.Children.Max(item => item.SortOrder) + 1;

    private static void NormalizeSecondaryCategories(SyndromeCategory category)
    {
        category.Children = category.Children
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            })
            .ToList();
    }

    private static int NextExtraSymptomSortOrder(SyndromeChildCategory child)
        => child.ExtraSymptoms.Count == 0 ? 1 : child.ExtraSymptoms.Max(item => item.SortOrder) + 1;

    private static int NextCommonSymptomSortOrder(SyndromeChildCategory child)
        => child.CommonSymptoms.Count == 0 ? 1 : child.CommonSymptoms.Max(item => item.SortOrder) + 1;

    private static void NormalizeCommonSymptoms(SyndromeChildCategory child)
    {
        child.CommonSymptoms = child.CommonSymptoms
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            })
            .ToList();
    }

    private static void NormalizeExtraSymptoms(SyndromeChildCategory child)
    {
        child.ExtraSymptoms = child.ExtraSymptoms
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            })
            .ToList();
    }

    private static void NormalizeTeaTreatmentSolutions(PlatformState state)
    {
        state.TeaTreatmentSolutions = state.TeaTreatmentSolutions
            .Where(item => !string.IsNullOrWhiteSpace(item.SecondaryCategoryId) && !string.IsNullOrWhiteSpace(item.ProductId))
            .OrderBy(item => item.SecondaryCategoryId)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = item.SortOrder <= 0 ? index + 1 : item.SortOrder;
                item.Tags = NormalizeTeaTreatmentSolutionTags(item.Tags);
                if (item.CreatedAt == default) item.CreatedAt = DateTime.UtcNow;
                if (item.UpdatedAt == default) item.UpdatedAt = item.CreatedAt;
                return item;
            })
            .ToList();
    }

    private static void NormalizeWellnessClassArticles(PlatformState state)
    {
        state.WellnessClassArticles = state.WellnessClassArticles
            .Where(item => !string.IsNullOrWhiteSpace(item.Id) && !string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(item.PrimaryCategoryId))
            .OrderBy(item => item.SortOrder)
            .ThenByDescending(item => item.PublishedAt)
            .ThenByDescending(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = item.SortOrder <= 0 ? index + 1 : item.SortOrder;
                item.RelatedSolutionIds = NormalizeExistingSolutionIds(state, item.RelatedSolutionIds);
                item.Tags = NormalizeWellnessClassTags(item.Tags);
                item.Summary ??= string.Empty;
                item.CoverImageUrl ??= string.Empty;
                item.VideoUrl ??= string.Empty;
                item.ContentHtml ??= string.Empty;
                item.SecondaryCategoryId ??= string.Empty;
                item.AuthorName ??= string.Empty;
                item.VideoDurationSeconds = Math.Max(0, item.VideoDurationSeconds);
                item.ViewCount = Math.Max(0, item.ViewCount);
                if (item.PublishedAt == default) item.PublishedAt = DateTime.UtcNow;
                if (item.CreatedAt == default) item.CreatedAt = item.PublishedAt;
                if (item.UpdatedAt == default) item.UpdatedAt = item.CreatedAt;
                return item;
            })
            .ToList();
    }

    private static int NextTeaTreatmentSolutionSortOrder(PlatformState state, string secondaryCategoryId)
        => state.TeaTreatmentSolutions
            .Where(item => string.Equals(item.SecondaryCategoryId, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.SortOrder)
            .DefaultIfEmpty(0)
            .Max() + 1;

    private static int NextWellnessClassSortOrder(PlatformState state)
        => state.WellnessClassArticles.Select(item => item.SortOrder).DefaultIfEmpty(0).Max() + 1;

    private static Product ValidateTeaTreatmentSolutionProduct(PlatformState state, string secondaryCategoryId, string? productId)
    {
        var normalizedProductId = productId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedProductId))
        {
            throw new InvalidOperationException("请选择对应的药膳茶饮主产品。");
        }

        var product = state.Products.FirstOrDefault(item => string.Equals(item.Id, normalizedProductId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("所选产品不存在。");

        if (!product.Active || !IsCustomTeaProduct(product) || ResolveProductRole(product) != "primary" ||
            !string.Equals(product.SecondaryCategoryId, secondaryCategoryId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("解决方案只能绑定当前二级分类下启用的药膳茶饮主产品。");
        }

        return product;
    }

    private static string NormalizeTeaTreatmentSolutionName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("请填写解决方案名称。");
        }

        return NormalizeLimitedText(value, 80, "解决方案名称");
    }

    private static int NormalizeTeaTreatmentSolutionDays(int? days)
    {
        var normalized = days.GetValueOrDefault();
        if (normalized <= 0 || normalized > 365)
        {
            throw new InvalidOperationException("解决方案天数必须在 1 到 365 天之间。");
        }

        return normalized;
    }

    private static decimal NormalizeTeaTreatmentSolutionPrice(decimal? price)
    {
        var normalized = decimal.Round(price.GetValueOrDefault(), 2);
        if (normalized < 0)
        {
            throw new InvalidOperationException("解决方案价格不能小于 0。");
        }

        return normalized;
    }

    private static List<string> NormalizeTeaTreatmentSolutionTags(List<string>? tags)
        => tags?
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .SelectMany(item => item.Split(['、', '，', ',', '|', '/', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => NormalizeLimitedText(item, 30, "解决方案标签"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(6)
            .ToList() ?? [];

    private static int NextProductSortOrder(PlatformState state)
        => state.Products.Count == 0 ? 1 : state.Products.Max(item => item.SortOrder) + 1;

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

    private static void EnsureProductNumbers(PlatformState state)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var needsNumber = new List<Product>();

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

    private static bool IsValidProductNumber(string value)
        => value.Length == 4 && value.All(char.IsDigit);

    private static void NormalizeProducts(PlatformState state)
    {
        EnsureProductNumbers(state);

        state.Products = state.Products
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                item.ExtraSymptomIds = item.ExtraSymptomIds
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                item.Tags = item.Tags
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                item.Ingredients = item.Ingredients
                    .Where(value => !string.IsNullOrWhiteSpace(value.MaterialId) && value.AmountGrams > 0)
                    .OrderBy(value => value.SortOrder)
                    .ThenBy(value => value.MaterialName)
                    .Select((value, ingredientIndex) =>
                    {
                        value.ProductId = item.Id;
                        value.SortOrder = ingredientIndex + 1;
                        return value;
                    })
                    .ToList();
                return item;
            })
            .ToList();
    }

    private static List<string> NormalizeProductTags(List<string>? tags)
        => tags?
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => NormalizeLimitedText(item, 50, "产品标签"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

    private static List<ProductFoodMedicineIngredient> NormalizeProductIngredients(
        PlatformState state,
        string productId,
        List<ProductFoodMedicineIngredientRequest>? requests,
        List<ProductFoodMedicineIngredient> existingIngredients)
    {
        var normalized = new List<ProductFoodMedicineIngredient>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existingByMaterial = existingIngredients
            .GroupBy(item => item.MaterialId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var (request, index) in (requests ?? []).Select((item, index) => (item, index)))
        {
            var materialId = request.MaterialId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(materialId))
            {
                continue;
            }

            if (!seen.Add(materialId))
            {
                throw new InvalidOperationException("同一产品不能重复选择相同的药食同源材料。");
            }

            var material = state.FoodMedicineMaterials.FirstOrDefault(item => string.Equals(item.Id, materialId, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("所选药食同源材料不存在。");

            var amountGrams = decimal.Round(request.AmountGrams.GetValueOrDefault(), 3);
            if (amountGrams <= 0)
            {
                throw new InvalidOperationException($"{material.Name} 的单份克数必须大于0。");
            }

            existingByMaterial.TryGetValue(material.Id, out var existing);
            normalized.Add(new ProductFoodMedicineIngredient
            {
                Id = existing?.Id ?? NextId(state, "productIngredient", "product-ingredient-"),
                ProductId = productId,
                MaterialId = material.Id,
                MaterialName = material.Name,
                MaterialCategory = material.Category,
                MaterialOfficialSourceBatch = material.OfficialSourceBatch,
                AmountGrams = amountGrams,
                SortOrder = Math.Max(1, request.SortOrder ?? index + 1),
                CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        return normalized
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.MaterialName)
            .Select((item, index) =>
            {
                item.SortOrder = index + 1;
                return item;
            })
            .ToList();
    }

    private static List<string> NormalizeProductExtraSymptomIds(PlatformState state, string secondaryCategoryId, List<string>? extraSymptomIds)
    {
        var secondary = FindSecondaryCategory(state, secondaryCategoryId);
        var validIds = secondary.ExtraSymptoms.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return extraSymptomIds?
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .Where(validIds.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];
    }

    private static int NextProductMediaSortOrder(PlatformState state, string productId)
        => state.ProductMedia
            .Where(item => string.Equals(item.ProductId, productId, StringComparison.OrdinalIgnoreCase))
            .DefaultIfEmpty()
            .Max(item => item?.SortOrder ?? 0) + 1;

    private static ProductMedia? ResolveProductCoverMedia(List<ProductMedia>? media)
    {
        if (media is null || media.Count == 0)
        {
            return null;
        }

        return media
            .Where(item => !string.Equals(item.MediaType, "video", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.IsCover ? 0 : 1)
            .ThenBy(item => string.Equals(item.MediaType, "cover_image", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.CreatedAt)
            .FirstOrDefault();
    }

    private static string NormalizeProductMediaType(string? mediaType)
    {
        var normalized = mediaType?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized switch
        {
            "cover_image" or "gallery_image" or "video" => normalized,
            _ => string.Empty
        };
    }

    private static byte[] DecodeDataUrl(string dataUrl)
    {
        var commaIndex = dataUrl.IndexOf(',');
        if (commaIndex < 0 || commaIndex == dataUrl.Length - 1)
        {
            throw new InvalidOperationException("上传数据格式无效。");
        }

        return Convert.FromBase64String(dataUrl[(commaIndex + 1)..]);
    }

    private static string ResolveProductMediaExtension(string mediaType, string dataUrl)
    {
        var mime = ResolveMimeType(dataUrl);
        if (string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase))
        {
            if (mime.Contains("mp4", StringComparison.OrdinalIgnoreCase)) return "mp4";
            if (mime.Contains("ogg", StringComparison.OrdinalIgnoreCase)) return "ogv";
            return "webm";
        }

        if (mime.Contains("jpeg", StringComparison.OrdinalIgnoreCase)) return "jpg";
        if (mime.Contains("webp", StringComparison.OrdinalIgnoreCase)) return "webp";
        if (mime.Contains("gif", StringComparison.OrdinalIgnoreCase)) return "gif";
        return "png";
    }

    private static string ResolveProductMediaContentType(string mediaType, string dataUrl)
    {
        var mime = ResolveMimeType(dataUrl);
        if (!string.IsNullOrWhiteSpace(mime))
        {
            return mime;
        }

        return string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase)
            ? "video/webm"
            : "image/png";
    }

    private async Task<string> SaveProductMediaFileAsync(string productId, string mediaType, byte[] bytes, string extension, string contentType)
    {
        if (qiniuStorage.Enabled)
        {
            try
            {
                var objectKey = qiniuStorage.BuildObjectKey($"product-{productId}", mediaType, extension);
                return await qiniuStorage.UploadAsync(bytes, objectKey, contentType);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "产品媒体上传七牛失败。");
                throw new InvalidOperationException("产品媒体上传七牛失败，请检查七牛配置或稍后重试。");
            }
        }

        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "storage", "products"));
        Directory.CreateDirectory(root);
        var fileName = $"{productId}-{mediaType}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.{extension}";
        await File.WriteAllBytesAsync(Path.Combine(root, fileName), bytes);
        return $"/storage/products/{fileName}";
    }

    private async Task<string> SaveCustomerFeedbackMediaFileAsync(string mediaType, byte[] bytes, string extension, string contentType)
    {
        if (qiniuStorage.Enabled)
        {
            try
            {
                var objectKey = qiniuStorage.BuildObjectKey("customer-feedback", mediaType, extension);
                return await qiniuStorage.UploadAsync(bytes, objectKey, contentType);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "客户反馈媒体上传七牛失败。");
                throw new InvalidOperationException("客户反馈媒体上传七牛失败，请检查七牛配置或稍后重试。");
            }
        }

        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "storage", "customer-feedbacks"));
        Directory.CreateDirectory(root);
        var fileName = $"{mediaType}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.{extension}";
        await File.WriteAllBytesAsync(Path.Combine(root, fileName), bytes);
        return $"/storage/customer-feedbacks/{fileName}";
    }

    private async Task<string> SaveDiaryAttachmentFileAsync(string postId, string attachmentType, string dataUrl)
    {
        var base64Index = dataUrl.IndexOf(',');
        if (base64Index < 0)
        {
            throw new InvalidOperationException("调理日记附件格式不正确。");
        }

        var bytes = Convert.FromBase64String(dataUrl[(base64Index + 1)..]);
        var mediaType = attachmentType switch
        {
            "video" => "upload_video",
            "audio" => "voice_note",
            _ => "upload_image"
        };
        var extension = ResolveMediaExtension(mediaType, dataUrl);
        var contentType = ResolveMediaContentType(mediaType, dataUrl);

        if (qiniuStorage.Enabled)
        {
            try
            {
                var objectKey = qiniuStorage.BuildObjectKey($"therapy-diary-{postId}", attachmentType, extension);
                return await qiniuStorage.UploadAsync(bytes, objectKey, contentType);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "调理日记附件上传七牛失败。");
                throw new InvalidOperationException("调理日记附件上传七牛失败，请检查七牛配置或稍后重试。");
            }
        }

        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "storage", "therapy-diary"));
        Directory.CreateDirectory(root);
        var fileName = $"{postId}-{attachmentType}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.{extension}";
        await File.WriteAllBytesAsync(Path.Combine(root, fileName), bytes);
        return $"/storage/therapy-diary/{fileName}";
    }

    private static string ResolveMediaExtension(string type, string dataUrl)
    {
        var mime = ResolveMimeType(dataUrl);
        if (type is "recording" or "upload_video") return mime.Contains("mp4") ? "mp4" : "webm";
        if (type == "voice_note") return mime.Contains("mp4") ? "m4a" : mime.Contains("mpeg") ? "mp3" : "webm";
        if (mime.Contains("jpeg")) return "jpg";
        if (mime.Contains("webp")) return "webp";
        return "png";
    }

    private static string ResolveMediaContentType(string type, string dataUrl)
    {
        var mime = ResolveMimeType(dataUrl);
        if (!string.IsNullOrWhiteSpace(mime)) return mime;
        return type switch
        {
            "recording" or "upload_video" => "video/webm",
            "voice_note" => "audio/webm",
            _ => "image/png"
        };
    }

    private static string ResolveMimeType(string dataUrl)
    {
        var marker = "data:";
        if (!dataUrl.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var semicolonIndex = dataUrl.IndexOf(';');
        if (semicolonIndex < 0)
        {
            return string.Empty;
        }

        return dataUrl[marker.Length..semicolonIndex];
    }

    private static string? ResolveMemberId(PlatformState state, string? memberId, string? sessionId)
    {
        if (!string.IsNullOrWhiteSpace(memberId))
        {
            return memberId;
        }

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            return state.Sessions.FirstOrDefault(item => item.Id == sessionId)?.MemberId;
        }

        return null;
    }

    private static MembershipLevel ResolveMembershipLevel(PlatformState state, string? levelKey)
    {
        var resolvedKey = string.IsNullOrWhiteSpace(levelKey) ? "standard" : levelKey;
        return state.MembershipLevels.FirstOrDefault(item => string.Equals(item.Key, resolvedKey, StringComparison.OrdinalIgnoreCase))
            ?? SeedData.BuildMembershipLevels().First(item => item.Key == "standard");
    }

    private static decimal ResolveDiscountRate(MembershipLevel level, string categoryKey)
    {
        return level.Discounts.FirstOrDefault(item => string.Equals(item.CategoryKey, categoryKey, StringComparison.OrdinalIgnoreCase))?.DiscountRate ?? 100m;
    }

    public async Task CleanupStaleQueuedSessionsAsync()
    {
        var timeoutSeconds = Math.Max(5, sessionPresenceOptions.Value.QueuedHeartbeatTimeoutSeconds);
        var expiredSessions = await store.ExpireStaleQueuedSessionsAsync(timeoutSeconds);
        if (expiredSessions.Count > 0)
        {
            logger.LogInformation("Cleaned up {ExpiredCount} stale session presence entries.", expiredSessions.Count);

            foreach (var expiredSession in expiredSessions)
            {
                await realtimeNotifier.NotifyConsultantQueueChangedAsync(expiredSession.SessionId, expiredSession.MemberId);
                if (!string.IsNullOrWhiteSpace(expiredSession.MemberId))
                {
                    await realtimeNotifier.NotifyMemberDashboardChangedAsync(expiredSession.MemberId, expiredSession.SessionId);
                }
            }
        }
    }

    private static bool IsPromotionCommissionRole(string? role)
        => string.Equals(role, "promoter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "city_agent", StringComparison.OrdinalIgnoreCase);

    private static string ResolvePromotionRoleLabel(string? role) => role switch
    {
        "promoter" => "专业推广员",
        "city_agent" => "城市代理商",
        _ => "普通用户"
    };

    private string BuildInviteRegisterUrl(string? inviteCode)
    {
        if (string.IsNullOrWhiteSpace(inviteCode))
        {
            return string.Empty;
        }

        var baseUrl = publicEndpointsOptions.Value.MemberApp.BaseUrl?.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return string.Empty;
        }

        return $"{baseUrl}/register?invite={Uri.EscapeDataString(inviteCode)}";
    }

    private static string BuildPromotionSearchText(Member? member, PromotionApplication? application = null)
        => string.Join(' ', new[]
        {
            member?.Id,
            member?.Name,
            member?.Phone,
            member?.CityName,
            application?.Id,
            application?.CityName,
            application?.Reason
        }.Where(item => !string.IsNullOrWhiteSpace(item)));

    private static string BuildCommissionSearchText(PlatformState state, CommissionRecord record)
    {
        var beneficiary = state.Members.FirstOrDefault(item => item.Id == record.BeneficiaryMemberId);
        var sourceMember = state.Members.FirstOrDefault(item => item.Id == record.SourceMemberId);
        var payment = state.PaymentOrders.FirstOrDefault(item => item.Id == record.PaymentId);

        return string.Join(' ', new[]
        {
            record.Id,
            record.PaymentId,
            payment?.SessionId,
            beneficiary?.Name,
            beneficiary?.Phone,
            sourceMember?.Name,
            sourceMember?.Phone,
            record.CityName
        }.Where(item => !string.IsNullOrWhiteSpace(item)));
    }

    private static string BuildPointSearchText(PlatformState state, PointRecord record)
    {
        var beneficiary = state.Members.FirstOrDefault(item => item.Id == record.BeneficiaryMemberId);
        var sourceMember = state.Members.FirstOrDefault(item => item.Id == record.SourceMemberId);
        var payment = state.PaymentOrders.FirstOrDefault(item => item.Id == record.PaymentId);

        return string.Join(' ', new[]
        {
            record.Id,
            record.PaymentId,
            payment?.SessionId,
            beneficiary?.Name,
            beneficiary?.Phone,
            sourceMember?.Name,
            sourceMember?.Phone
        }.Where(item => !string.IsNullOrWhiteSpace(item)));
    }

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
        if (line.Contains("茶饮", StringComparison.OrdinalIgnoreCase) || line.Contains("茶", StringComparison.OrdinalIgnoreCase))
        {
            return "tea";
        }

        if (line.Contains("滋补", StringComparison.OrdinalIgnoreCase))
        {
            return "tonic";
        }

        if (line.Contains("美食", StringComparison.OrdinalIgnoreCase) || line.Contains("药膳", StringComparison.OrdinalIgnoreCase))
        {
            return "food";
        }

        if (line.Contains("婊嬭ˉ", StringComparison.OrdinalIgnoreCase))
        {
            return "tonic";
        }

        if (line.Contains("缇庨", StringComparison.OrdinalIgnoreCase))
        {
            return "food";
        }

        return "tea";
    }

    private static Dictionary<string, int> BuildPaidProductPackCounts(PlatformState state)
    {
        var paidPlanIds = state.PaymentOrders
            .Where(item => string.Equals(item.Status, "paid", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.PlanId)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return state.TherapyPlans
            .Where(plan => paidPlanIds.Contains(plan.Id))
            .SelectMany(plan => plan.PlanItems)
            .Where(item => !string.IsNullOrWhiteSpace(item.ProductId))
            .GroupBy(item => item.ProductId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => Math.Max(1, item.Quantity) * Math.Max(0, item.Days)),
                StringComparer.OrdinalIgnoreCase);
    }

    private static string ResolveProductRole(Product product)
        => product.ExtraSymptomIds.Count > 0 ? "addon" : "primary";

    private static readonly string[] MallProductLines = ["24节气茶饮", "药膳滋补", "药膳美食"];

    private static bool IsCustomTeaProduct(Product product)
        => string.Equals(product.Line, "药膳茶饮", StringComparison.OrdinalIgnoreCase);

    private static bool IsMallProduct(Product product)
        => product.Active && !IsCustomTeaProduct(product);

    private static bool IsTeaDrinkProduct(Product product)
        => product.Sku.StartsWith("TY", StringComparison.OrdinalIgnoreCase) ||
           product.Line.Contains("茶饮", StringComparison.OrdinalIgnoreCase) ||
           product.Line.Contains("茶", StringComparison.OrdinalIgnoreCase) ||
           product.Line.Contains("鑼堕ギ", StringComparison.OrdinalIgnoreCase);

    private static int ExtractEntityNumber(string id, string prefix)
    {
        if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[prefix.Length..], out var value))
        {
            return value;
        }

        return Math.Abs(id.GetHashCode());
    }

    private static Dictionary<string, string> CreateExtraSymptomLookup(PlatformState state)
        => state.Categories
            .SelectMany(item => item.Children)
            .SelectMany(item => item.ExtraSymptoms)
            .ToDictionary(item => item.Id, item => item.Name, StringComparer.OrdinalIgnoreCase);

    private static List<string> ResolveSelectedExtraSymptomIds(PlatformState state, string secondaryCategoryId, string? explicitExtraSymptomIds, DiagnosisRecord? diagnosis)
    {
        var selectedIds = ParseDelimitedValues(explicitExtraSymptomIds);
        if (selectedIds.Count > 0)
        {
            return selectedIds;
        }

        if (string.IsNullOrWhiteSpace(secondaryCategoryId) || diagnosis is null)
        {
            return [];
        }

        var secondary = state.Categories
            .SelectMany(item => item.Children)
            .FirstOrDefault(item => string.Equals(item.Id, secondaryCategoryId, StringComparison.OrdinalIgnoreCase));
        if (secondary is null)
        {
            return [];
        }

        var selectedNames = ParseDelimitedValues(diagnosis.ExtraSymptoms);
        return secondary.ExtraSymptoms
            .Where(item => selectedNames.Contains(item.Name, StringComparer.OrdinalIgnoreCase))
            .Select(item => item.Id)
            .ToList();
    }

    private static List<string> ParseDelimitedValues(string? raw)
        => string.IsNullOrWhiteSpace(raw)
            ? []
            : raw
                .Split(['、', '，', ',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    private static List<MemberCategoryDiscount> NormalizeDiscounts(List<MemberCategoryDiscountRequest>? discounts)
    {
        var defaults = new Dictionary<string, MemberCategoryDiscount>(StringComparer.OrdinalIgnoreCase)
        {
            ["tea"] = new() { CategoryKey = "tea", CategoryLabel = "鑽喅鑼堕ギ", DiscountRate = 100m },
            ["tonic"] = new() { CategoryKey = "tonic", CategoryLabel = "鑽喅婊嬭ˉ", DiscountRate = 100m },
            ["food"] = new() { CategoryKey = "food", CategoryLabel = "鑽喅缇庨", DiscountRate = 100m }
        };

        foreach (var discount in discounts ?? [])
        {
            if (string.IsNullOrWhiteSpace(discount.CategoryKey))
            {
                continue;
            }

            defaults[discount.CategoryKey] = new MemberCategoryDiscount
            {
                CategoryKey = discount.CategoryKey.Trim(),
                CategoryLabel = string.IsNullOrWhiteSpace(discount.CategoryLabel) ? defaults.GetValueOrDefault(discount.CategoryKey)?.CategoryLabel ?? discount.CategoryKey : discount.CategoryLabel.Trim(),
                DiscountRate = Math.Clamp(discount.DiscountRate, 1m, 100m)
            };
        }

        return defaults.Values.ToList();
    }
}


