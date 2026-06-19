import QRCode from "qrcode";
import { computed, nextTick, onBeforeUnmount, onMounted, reactive, ref, watch } from "vue";
import { apiOrigin, apiUrl } from "../services/api";
import { createMemberRealtimeConnection, isRealtimeConnected } from "../services/realtime";
import { normalizeMemberProduct, productMediaType, productMediaUrl, productPriceLabel } from "./useProducts";
import { calculateExternalPayAmount, calculateWalletUsedAmount } from "./useWallet";
import { invokeWechatJsapiPay, normalizeWechatPayParams } from "./useWechatPay";
import { normalizeMemberPath } from "../utils/router";

export function useMemberAppContext() {
  const storageKey = "tea-member-mobile";
  const notifiedPlanKey = "tea-member-last-plan";
  const redirectPathKey = "tea-member-redirect-path";
  const addressReturnPathKey = "tea-member-address-return-path";
  const memberVideoRestoreKey = "tea-member-live-video-restore";
  const wechatBindReturnPath = "/wechat-bind";
  const authPublicPaths = new Set(["/login", "/register"]);

  function isPublicPath(path) {
    const normalized = normalizePath(path);
    return authPublicPaths.has(normalized)
      || normalized === "/customer-feedbacks"
      || normalized.startsWith("/customer-feedbacks/")
      || normalized === "/nodule-polyp"
      || normalized.startsWith("/nodule-polyp/")
      || normalized === "/wellness-classroom"
      || normalized.startsWith("/wellness-classroom/");
  }
  
  function readStoredMember() {
    try {
      const raw = JSON.parse(localStorage.getItem(storageKey) || "null");
      const user = raw?.user || raw?.User || raw?.member || raw?.Member || raw;
      if (user && ("password" in user || "Password" in user)) {
        delete user.password;
        delete user.Password;
        localStorage.setItem(storageKey, JSON.stringify(user));
      }
      return user?.id || user?.Id ? user : null;
    } catch {
      return null;
    }
  }

  function resolveLogoImageUrl(value) {
    if (!value) return "";
    if (/^(https?:|data:)/i.test(value)) return value;
    return apiUrl(value);
  }

  function resolveMemberHomeImageUrl(value) {
    if (!value) return "/assets/member-home-bg.svg";
    if (/^(https?:|data:)/i.test(value)) return value;
    if (value.startsWith("/storage/")) return apiUrl(value);
    return value;
  }

  const member = ref(readStoredMember());
  const dashboard = ref(null);
  const memberDashboardLoaded = ref(false);
  const categories = ref([]);
  const serverHomeCategorySections = ref([]);
  const membershipLevels = ref([]);
  const memberHomeConfig = ref({
    hideUnpaidPlanAfterHours: 24,
    backgroundImageUrl: "/assets/member-home-bg.svg",
    brandLogoImageUrl: "",
    brandName: "一方食养馆",
    brandDescription: "一人一方 · 药膳食养会员制",
    liveVideoEnabled: true
  });
  const paymentSettings = ref({
    walletPaymentEnabled: true
  });
  const treatmentCycleSettings = ref({
    defaultDays: 20,
    promptText: "客服将根据您的情况给您联系，调整调理周期。",
    options: [
      { id: "cycle-option-10", days: 10, label: "尝试体验装", sortOrder: 1, active: true },
      { id: "cycle-option-20", days: 20, label: "精准调理周期", sortOrder: 2, active: true },
      { id: "cycle-option-30", days: 30, label: "慢性调理大周期", sortOrder: 3, active: true }
    ]
  });
  const mallBulkDiscountSettings = ref({
    options: [
      { id: "mall-bulk-1", packageSize: 1, label: "1份装", discountRate: 98, sortOrder: 1, active: true, recommended: false },
      { id: "mall-bulk-3", packageSize: 3, label: "3份装", discountRate: 92, sortOrder: 2, active: true, recommended: false },
      { id: "mall-bulk-5", packageSize: 5, label: "5份装", discountRate: 88, sortOrder: 3, active: true, recommended: true }
    ]
  });
  const teaAddonGiftSettings = ref({
    globalFreeEnabled: false
  });
  const busy = ref(false);
  const feedback = ref("");
  const realtimeConnection = ref(null);
  const joinedSessionId = ref("");
  const initialPath = normalizePath(window.location.pathname);
  const currentPath = ref(member.value || isPublicPath(initialPath) ? initialPath : "/login");
  const registerInviteCode = ref(readInviteCodeFromSearch());
  const inviteQrCodeDataUrl = ref("");
  const invitePreview = ref({
    valid: false,
    inviteCode: "",
    inviterName: "",
    inviteRegisterUrl: ""
  });
  const inviteCardData = ref({
    inviteCode: "",
    inviteRegisterUrl: ""
  });
  const searchSelectionKey = "tea-member-search-selection";
  const onlineChatSearchIntentKey = "online-chat-search-intent";
  const searchForm = reactive({
    query: ""
  });
  const searchLoading = ref(false);
  const searchError = ref("");
  const searchResults = ref({
    items: [],
    pagination: {
      page: 1,
      pageSize: 20,
      totalCount: 0,
      totalPages: 0
    }
  });
  const selectedSearchResult = ref(null);
  const selectedSearchExtraSymptomIds = ref([]);
  const selectedSearchCycleDays = ref(20);
  const searchDetailProductsLoading = ref(false);
  const selectedCustomerFeedback = ref(null);
  const customerFeedbackLoading = ref(false);
  const featuredDiaryLoading = ref(false);
  const featuredDiaryData = ref({
    items: [],
    totalCount: 0
  });
  const searchDebounceHandle = ref(null);
  const searchHotKeywords = ref([]);
  
  const diaryFileInput = ref(null);
  const therapyDiaryData = ref({
    sessions: [],
    items: [],
    pagination: {
      page: 1,
      pageSize: 20,
      totalCount: 0,
      totalPages: 0
    }
  });
  const therapyDiaryLoading = ref(false);
  const therapyDiaryCommentDrafts = ref({});
  const therapyDiaryForm = reactive({
    sessionId: "",
    contentText: "",
    assets: []
  });
  const onlineChatMessages = ref([]);
  const onlineChatTimelineItems = computed(() => buildChatTimelineItems(onlineChatMessages.value));
  const onlineChatLoading = ref(false);
  const onlineChatBusy = ref(false);
  const onlineChatText = ref("");
  const onlineChatMode = ref("text");
  const onlineChatFileInput = ref(null);
  const onlineChatVoiceState = ref("idle");
  const onlineChatVoiceRecorder = ref(null);
  const onlineChatVoiceStream = ref(null);
  const onlineChatVoiceChunks = ref([]);
  const onlineChatVoiceStartedAt = ref(0);
  const onlineChatVoiceSeconds = ref(0);
  const onlineChatVoiceTimer = ref(null);
  const onlineChatVoiceStartY = ref(0);
  const onlineChatVoiceCancelReady = ref(false);
  const onlineChatPresenceTimer = ref(null);
  const onlineChatPresenceSessionId = ref("");
  const wechatBindStatus = ref("");
  const wechatBindMessage = ref("");
  
  const memberLocalVideoRef = ref(null);
  const memberRemoteAudioRef = ref(null);
  const rtcConfig = ref(null);
  const memberPeerConnection = ref(null);
  const memberLocalStream = ref(null);
  const memberRemoteAudioStream = ref(null);
  const memberRecorder = ref(null);
  const memberRecordedChunks = ref([]);
  const memberCallState = ref("idle");
  const memberMicPermissionDenied = ref(false);
  const memberCameraPermissionDenied = ref(false);
  const memberVideoIntent = ref(false);
  const memberNow = ref(Date.now());
  const memberNowTimerHandle = ref(null);
  const memberWaitStartedAt = ref(0);
  const memberConnectingStartedAt = ref(0);
  const memberConnectedStartedAt = ref(0);
  const memberNegotiationTimeoutHandle = ref(null);
  const memberNegotiationRetryCount = ref(0);
  const memberNegotiationInFlight = ref(false);
  const memberPendingIceCandidates = ref([]);
  const memberReadyFallbackHandle = ref(null);
  const memberRtcStageStartedAt = ref(0);
  const memberFirstIceCandidateLogged = ref(false);
  const memberHeartbeatHandle = ref(null);
  const memberHeartbeatInFlight = ref(false);
  const MEMBER_NEGOTIATION_TIMEOUT_MS = 10000;
  const MEMBER_READY_FALLBACK_MS = 2000;
  const MEMBER_WAITING_HEARTBEAT_MS = 5000;
  const ONLINE_CHAT_PRESENCE_HEARTBEAT_MS = 5000;
  
  const walletData = ref({
    member: null,
    summary: {
      availableBalance: 0,
      totalInAmount: 0,
      totalOutAmount: 0
    },
    transferableSettlements: [],
    recentTransactions: []
  });
  const walletPaymentSelected = ref(false);
  const homeProducts = ref([]);
  const homeProductsLoading = ref(false);
  const mallProducts = ref([]);
  const mallProductsLoading = ref(false);
  const mallPagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
  const mallFilters = reactive({
    line: "",
    query: "",
    sort: ""
  });
  const wellnessClassroomData = ref({
    categories: [],
    banners: [],
    featured: [],
    items: [],
    pagination: {
      page: 1,
      pageSize: 20,
      totalCount: 0,
      totalPages: 0
    }
  });
  const wellnessClassroomLoading = ref(false);
  const wellnessClassDetail = ref(null);
  const wellnessClassDetailLoading = ref(false);
  const selectedWellnessPrimaryCategoryId = ref("");
  const selectedProductDetail = ref(null);
  const selectedProductLoading = ref(false);
  const selectedTeaAddonSymptomIds = ref([]);
  const productOrderPayment = ref(null);
  const productPurchaseForm = reactive({
    quantity: 1,
    days: 7,
    packageSize: 1,
    useWalletBalance: false
  });
  
  const registerForm = reactive({
    name: "",
    phone: "",
    password: "",
    gender: "女",
    provinceCode: "",
    cityCode: "",
    districtCode: ""
  });
  
  const loginForm = reactive({
    phone: "",
    password: ""
  });
  
  const profileRegionForm = reactive({
    provinceCode: "",
    cityCode: "",
    districtCode: "",
    addressDetail: ""
  });
  const profileRegionHydrating = ref(false);
  const teaAddressSheetVisible = ref(false);
  const addressSettingsBackPath = ref(sessionStorage.getItem(addressReturnPathKey) || "/profile");
  const productCheckoutForm = reactive({
    note: ""
  });

  const regionOptions = reactive({
    provinces: [],
    registerCities: [],
    registerDistricts: [],
    profileCities: [],
    profileDistricts: []
  });
  
  const homeQuickEntries = [
    { id: "diagnosis", icon: "舌", title: "舌诊面诊", subtitle: "视频连线辨体质", action: () => navigate("/consultation") },
    { id: "online-chat", icon: "聊", title: "在线客服", subtitle: "文字语音问顾问", action: () => enterOnlineChat() },
    { id: "tea", icon: "茶", title: "养生茶饮", subtitle: "日常轻调理", action: () => setFeedback("养生茶饮专题页稍后接入。") },
    { id: "food", icon: "膳", title: "药膳滋补", subtitle: "温和进补方案", action: () => setFeedback("药膳滋补专题页稍后接入。") },
    { id: "records", icon: "档", title: "健康档案", subtitle: "查看调理记录", action: () => navigate("/records") }
  ];
  
  function normalizePath(pathname) {
    return normalizeMemberPath(pathname);
  }
  
  function readMemberVideoRestoreState() {
    try {
      return JSON.parse(sessionStorage.getItem(memberVideoRestoreKey) || "null");
    } catch {
      return null;
    }
  }
  
  function clearMemberVideoRestoreState() {
    sessionStorage.removeItem(memberVideoRestoreKey);
  }
  
  function persistMemberVideoRestoreState(session = currentSession.value) {
    const memberId = activeMemberId();
    const sessionId = session?.id || "";
    const serviceMode = session?.serviceMode || "";
    const sessionStatus = session?.status || "";
    if (!memberId || !sessionId || serviceMode !== "live_video" || !memberVideoIntent.value || !["queued", "active"].includes(sessionStatus)) {
      clearMemberVideoRestoreState();
      return;
    }
  
    sessionStorage.setItem(memberVideoRestoreKey, JSON.stringify({
      memberId,
      sessionId,
      serviceMode,
      sessionStatus,
      memberVideoIntent: true,
      updatedAt: Date.now()
    }));
  }
  
  const publicPaths = authPublicPaths;
  
  function rememberRedirectPath(path) {
    const normalized = normalizePath(path);
    if (!isPublicPath(normalized)) {
      sessionStorage.setItem(redirectPathKey, normalized);
    }
  }
  
  function consumeRedirectPath() {
    const saved = sessionStorage.getItem(redirectPathKey);
    sessionStorage.removeItem(redirectPathKey);
    return saved ? normalizePath(saved) : "/";
  }
  
  function resolveAccessiblePath(path) {
    const normalized = normalizePath(path);
    const isAuthPublic = publicPaths.has(normalized);
    const isPublic = isPublicPath(normalized);
  
    if (!isPublic && !member.value) {
      rememberRedirectPath(normalized);
      return "/login";
    }
  
    if (isAuthPublic && member.value) {
      return "/";
    }
  
    return normalized;
  }
  
  function syncAccessiblePath(path, replace = false) {
    const next = resolveAccessiblePath(path);
    const requested = String(path || "/");
    const requestedPath = normalizePath(requested);
    const targetUrl = next === requestedPath ? requested : next;
    const browserUrl = `${window.location.pathname}${window.location.search}`;
  
    if (replace) {
      if (browserUrl !== targetUrl) {
        window.history.replaceState({}, "", targetUrl);
      }
    } else if (browserUrl !== targetUrl) {
      window.history.pushState({}, "", targetUrl);
    }
  
    currentPath.value = next;
  }
  
  function navigate(path) {
    syncAccessiblePath(path, false);
  }

  function readTeaSolutionIdFromSearch() {
    return new URLSearchParams(window.location.search).get("solutionId") || "";
  }
  
  function handlePopState() {
    registerInviteCode.value = readInviteCodeFromSearch();
    void refreshInvitePreview();
    syncAccessiblePath(window.location.pathname, true);
  }
  
  function readInviteCodeFromSearch() {
    const params = new URLSearchParams(window.location.search);
    return String(params.get("invite") || "").trim().toUpperCase();
  }
  
  function readDiseaseSearchQuery() {
    const params = new URLSearchParams(window.location.search);
    return String(params.get("query") || "").trim();
  }
  
  function normalizeSearchItem(item) {
    return {
      primaryCategoryId: item.primaryCategoryId || item.PrimaryCategoryId || "",
      primaryCategoryName: item.primaryCategoryName || item.PrimaryCategoryName || "",
      primaryDescription: item.primaryDescription || item.PrimaryDescription || "",
      secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
      secondaryCategoryName: item.secondaryCategoryName || item.SecondaryCategoryName || "",
      secondaryDescription: item.secondaryDescription || item.SecondaryDescription || "",
      secondaryLogoImageUrl: item.secondaryLogoImageUrl || item.SecondaryLogoImageUrl || item.logoImageUrl || item.LogoImageUrl || "",
      tongueImageUrl: item.tongueImageUrl || item.TongueImageUrl || "",
      tongueDescription: item.tongueDescription || item.TongueDescription || "",
      matchedCommonSymptoms: item.matchedCommonSymptoms || item.MatchedCommonSymptoms || [],
      matchedExtraSymptoms: item.matchedExtraSymptoms || item.MatchedExtraSymptoms || [],
      relatedProducts: item.relatedProducts || item.RelatedProducts || [],
      customerFeedbacks: item.customerFeedbacks || item.CustomerFeedbacks || [],
      matchReasonLabel: item.matchReasonLabel || item.MatchReasonLabel || "相关匹配"
    };
  }
  
  function normalizeSearchProduct(item) {
    const defaultDays = Number(item.defaultDays ?? item.DefaultDays ?? 15) || 15;
    const rawDailyPrice = Number(item.dailyPrice ?? item.DailyPrice ?? item.price ?? item.Price ?? 0);
    const rawTotalPrice = Number(item.totalPrice ?? item.TotalPrice ?? 0);
    const dailyPrice = rawDailyPrice > 0
      ? rawDailyPrice
      : (rawTotalPrice > 0 && defaultDays > 0 ? rawTotalPrice / defaultDays : 0);
    return {
      id: item.id || item.Id || "",
      name: item.name || item.Name || "",
      line: item.line || item.Line || "",
      suitableFor: item.suitableFor || item.SuitableFor || "",
      contraindications: item.contraindications || item.Contraindications || "",
      price: item.price ?? item.Price ?? 0,
      dailyPrice,
      defaultDays,
      totalPrice: rawTotalPrice > 0 ? rawTotalPrice : dailyPrice * defaultDays,
      salesCount: Number(item.salesCount ?? item.SalesCount ?? 0) || 0,
      productRole: item.productRole || item.ProductRole || "primary",
      productRoleLabel: item.productRoleLabel || item.ProductRoleLabel || "主品",
      extraSymptomIds: item.extraSymptomIds || item.ExtraSymptomIds || [],
      extraSymptomNames: item.extraSymptomNames || item.ExtraSymptomNames || [],
      matchedExtraSymptomIds: item.matchedExtraSymptomIds || item.MatchedExtraSymptomIds || [],
      matchedExtraSymptomCount: Number(item.matchedExtraSymptomCount ?? item.MatchedExtraSymptomCount ?? 0) || 0
    };
  }

  function normalizeTeaSolution(item) {
    return {
      id: item.id || item.Id || "",
      secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
      productId: item.productId || item.ProductId || "",
      imageUrl: item.imageUrl || item.ImageUrl || "",
      name: item.name || item.Name || "",
      description: item.description || item.Description || "",
      days: Number(item.days ?? item.Days ?? 0) || 0,
      price: Number(item.price ?? item.Price ?? 0) || 0,
      tags: item.tags || item.Tags || [],
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? 0) || 0,
      active: typeof (item.active ?? item.Active) === "boolean" ? (item.active ?? item.Active) : true,
      productName: item.productName || item.ProductName || "",
      productPrice: Number(item.productPrice ?? item.ProductPrice ?? 0) || 0
    };
  }

  function normalizeWellnessCategory(item, index = 0) {
    return {
      id: item.id || item.Id || "",
      name: item.name || item.Name || "",
      description: item.description || item.Description || "",
      logoImageUrl: item.logoImageUrl || item.LogoImageUrl ? resolveLogoImageUrl(item.logoImageUrl || item.LogoImageUrl) : "",
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1
    };
  }

  function normalizeWellnessClassArticle(item) {
    return {
      id: item.id || item.Id || "",
      title: item.title || item.Title || "",
      summary: item.summary || item.Summary || "",
      coverImageUrl: item.coverImageUrl || item.CoverImageUrl ? resolveMemberHomeImageUrl(item.coverImageUrl || item.CoverImageUrl) : "",
      videoUrl: item.videoUrl || item.VideoUrl ? resolveMemberHomeImageUrl(item.videoUrl || item.VideoUrl) : "",
      contentHtml: item.contentHtml || item.ContentHtml || "",
      primaryCategoryId: item.primaryCategoryId || item.PrimaryCategoryId || "",
      primaryCategoryName: item.primaryCategoryName || item.PrimaryCategoryName || "",
      secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
      secondaryCategoryName: item.secondaryCategoryName || item.SecondaryCategoryName || "",
      relatedSolutionIds: item.relatedSolutionIds || item.RelatedSolutionIds || [],
      authorName: item.authorName || item.AuthorName || "食养课堂",
      videoDurationSeconds: Number(item.videoDurationSeconds ?? item.VideoDurationSeconds ?? 0) || 0,
      viewCount: Number(item.viewCount ?? item.ViewCount ?? 0) || 0,
      tags: item.tags || item.Tags || [],
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? 0) || 0,
      featured: Boolean(item.featured ?? item.Featured),
      bannerFeatured: Boolean(item.bannerFeatured ?? item.BannerFeatured),
      active: typeof (item.active ?? item.Active) === "boolean" ? (item.active ?? item.Active) : true,
      publishedAt: item.publishedAt || item.PublishedAt || "",
      hasVideo: Boolean(item.hasVideo ?? item.HasVideo ?? item.videoUrl ?? item.VideoUrl)
    };
  }
  
  function normalizeSearchSymptom(item) {
    return {
      id: item.id || item.Id || item.name || item.Name || "",
      name: item.name || item.Name || "",
      remark: item.remark || item.Remark || "",
      isUniqueDiagnosis: Boolean(item.isUniqueDiagnosis ?? item.IsUniqueDiagnosis)
    };
  }

  function normalizeCustomerFeedbackMedia(items) {
    return (items || [])
      .map((item, index) => ({
        id: item.id || item.Id || `media-${index}`,
        mediaType: String(item.mediaType || item.MediaType || "image").toLowerCase() === "video" ? "video" : "image",
        mediaStage: String(item.mediaStage || item.MediaStage || "before").toLowerCase() === "after" ? "after" : "before",
        storageUrl: item.storageUrl || item.StorageUrl || "",
        sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1,
        createdAt: item.createdAt || item.CreatedAt || ""
      }))
      .filter((item) => item.storageUrl)
      .sort((left, right) => left.sortOrder - right.sortOrder);
  }

  function normalizeCustomerFeedback(item) {
    const rawEffectTags = item.effectTags || item.EffectTags || [];
    const effectTags = Array.isArray(rawEffectTags)
      ? rawEffectTags
      : String(rawEffectTags || "")
          .split(/[，,、\s]+/)
          .map((tag) => tag.trim())
          .filter(Boolean);
    const media = normalizeCustomerFeedbackMedia(item.media || item.Media || []);
    const beforeMedia = normalizeCustomerFeedbackMedia(item.beforeMedia || item.BeforeMedia || media.filter((mediaItem) => mediaItem.mediaStage === "before"));
    const afterMedia = normalizeCustomerFeedbackMedia(item.afterMedia || item.AfterMedia || media.filter((mediaItem) => mediaItem.mediaStage === "after"));
    const firstAfterImage = afterMedia.find((mediaItem) => mediaItem.mediaType === "image");
    const firstBeforeImage = beforeMedia.find((mediaItem) => mediaItem.mediaType === "image");
    const firstImage = firstAfterImage || firstBeforeImage || media.find((mediaItem) => mediaItem.mediaType === "image");

    return {
      id: item.id || item.Id || "",
      anonymousName: item.anonymousName || item.AnonymousName || "",
      ageRange: item.ageRange || item.AgeRange || "",
      directionText: item.directionText || item.DirectionText || "",
      cycleText: item.cycleText || item.CycleText || "",
      startTreatmentAt: item.startTreatmentAt || item.StartTreatmentAt || "",
      title: item.title || item.Title || "",
      summary: item.summary || item.Summary || "",
      content: item.content || item.Content || "",
      effectTags,
      media,
      beforeMedia,
      afterMedia,
      coverMediaUrl: firstImage?.storageUrl || "",
      hasVideo: (item.hasVideo ?? item.HasVideo ?? media.some((mediaItem) => mediaItem.mediaType === "video")) ||
        beforeMedia.concat(afterMedia).some((mediaItem) => mediaItem.mediaType === "video"),
      primaryCategoryId: item.primaryCategoryId || item.PrimaryCategoryId || "",
      primaryCategoryName: item.primaryCategoryName || item.PrimaryCategoryName || "",
      secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
      secondaryCategoryName: item.secondaryCategoryName || item.SecondaryCategoryName || "",
      commonSymptoms: item.commonSymptoms || item.CommonSymptoms || [],
      extraSymptoms: item.extraSymptoms || item.ExtraSymptoms || [],
      updatedAt: item.updatedAt || item.UpdatedAt || ""
    };
  }
  
  function normalizeSearchHotKeywords(items) {
    return (items || [])
      .map((item) => ({
        id: item.id || item.Id || item.keyword || item.Keyword || "",
        keyword: item.keyword || item.Keyword || "",
        sortOrder: Number(item.sortOrder || item.SortOrder || 0)
      }))
      .filter((item) => item.keyword)
      .sort((left, right) => Number(left.sortOrder || 0) - Number(right.sortOrder || 0));
  }

  function normalizeTreatmentCycleSettings(settings) {
    const rawOptions = settings?.activeOptions || settings?.ActiveOptions || settings?.options || settings?.Options || [];
    const options = rawOptions
      .map((item, index) => ({
        id: item.id || item.Id || `cycle-option-${item.days || item.Days || index + 1}`,
        days: Math.max(1, Number(item.days ?? item.Days ?? 0) || 0),
        label: item.label || item.Label || "",
        sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1,
        active: item.active ?? item.Active ?? true
      }))
      .filter((item) => item.days > 0 && item.label && item.active !== false)
      .sort((left, right) => left.sortOrder - right.sortOrder || left.days - right.days);
    const fallbackOptions = [
      { id: "cycle-option-10", days: 10, label: "尝试体验装", sortOrder: 1, active: true },
      { id: "cycle-option-20", days: 20, label: "精准调理周期", sortOrder: 2, active: true },
      { id: "cycle-option-30", days: 30, label: "慢性调理大周期", sortOrder: 3, active: true }
    ];
    const activeOptions = options.length ? options : fallbackOptions;
    const defaultDays = Number(settings?.defaultDays ?? settings?.DefaultDays ?? 20) || 20;
    return {
      defaultDays: activeOptions.some((item) => item.days === defaultDays) ? defaultDays : activeOptions[0].days,
      promptText: settings?.promptText || settings?.PromptText || "客服将根据您的情况给您联系，调整调理周期。",
      options: activeOptions
    };
  }

  function normalizeMallBulkDiscountSettings(settings) {
    const rawOptions = settings?.activeOptions || settings?.ActiveOptions || settings?.options || settings?.Options || [];
    const options = rawOptions
      .map((item, index) => ({
        id: item.id || item.Id || `mall-bulk-${item.packageSize || item.PackageSize || index + 1}`,
        packageSize: Math.max(1, Number(item.packageSize ?? item.PackageSize ?? 0) || 0),
        label: item.label || item.Label || "",
        discountRate: Math.min(100, Math.max(1, Number(item.discountRate ?? item.DiscountRate ?? 100) || 100)),
        sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1,
        active: item.active ?? item.Active ?? true,
        recommended: item.recommended ?? item.Recommended ?? false
      }))
      .filter((item) => item.packageSize > 0 && item.label && item.active !== false)
      .sort((left, right) => left.sortOrder - right.sortOrder || left.packageSize - right.packageSize);
    const fallbackOptions = [
      { id: "mall-bulk-1", packageSize: 1, label: "1份装", discountRate: 98, sortOrder: 1, active: true, recommended: false },
      { id: "mall-bulk-3", packageSize: 3, label: "3份装", discountRate: 92, sortOrder: 2, active: true, recommended: false },
      { id: "mall-bulk-5", packageSize: 5, label: "5份装", discountRate: 88, sortOrder: 3, active: true, recommended: true }
    ];
    return {
      options: options.length ? options : fallbackOptions
    };
  }

  function normalizeTeaAddonGiftSettings(settings) {
    return {
      globalFreeEnabled: settings?.globalFreeEnabled ?? settings?.GlobalFreeEnabled ?? false
    };
  }
  
  function buildSearchDetailFromCategories(secondaryId) {
    for (const category of categories.value || []) {
      const children = category.children || category.Children || [];
      const secondary = children.find((item) => String(item.id || item.Id) === String(secondaryId));
      if (!secondary || secondary.active === false || secondary.Active === false || category.active === false || category.Active === false) {
        continue;
      }
  
      return {
        primaryCategoryId: category.id || category.Id || "",
        primaryCategoryName: category.name || category.Name || "",
        primaryDescription: category.description || category.Description || "",
        secondaryCategoryId: secondary.id || secondary.Id || "",
        secondaryCategoryName: secondary.name || secondary.Name || "",
        secondaryDescription: secondary.description || secondary.Description || "",
        secondaryLogoImageUrl: secondary.logoImageUrl || secondary.LogoImageUrl || "",
        tongueImageUrl: secondary.tongueImageUrl || secondary.TongueImageUrl || "",
        tongueDescription: secondary.tongueDescription || secondary.TongueDescription || "",
        matchedCommonSymptoms: (secondary.commonSymptoms || secondary.CommonSymptoms || [])
          .filter((item) => item.active !== false && item.Active !== false)
          .map(normalizeSearchSymptom),
        matchedExtraSymptoms: (secondary.extraSymptoms || secondary.ExtraSymptoms || [])
          .filter((item) => item.active !== false && item.Active !== false)
          .map(normalizeSearchSymptom),
        relatedProducts: [],
        customerFeedbacks: [],
        matchReasonLabel: "分类详情"
      };
    }
    return null;
  }
  
  function navigateToSearch(query = "") {
    const trimmed = String(query || "").trim();
    searchForm.query = trimmed;
    navigate(trimmed ? `/search?query=${encodeURIComponent(trimmed)}` : "/search");
  }

  function normalizeCategoryHomeGroup(value) {
    const normalized = String(value || "").trim();
    if (normalized === "viscera" || normalized === "common_disease" || normalized === "nodule_polyp") return normalized;
    return "common_disease";
  }

  function normalizeHomeRouteType(value) {
    const normalized = String(value || "").trim();
    if (normalized === "viscera" || normalized === "nodule" || normalized === "search") return normalized;
    return "search";
  }
  
  async function performDiseaseSearch(page = 1, replaceUrl = false) {
    const keyword = searchForm.query.trim();
    const pageSize = searchResults.value?.pagination?.pageSize || 20;
    if (replaceUrl && currentPath.value === "/search") {
      window.history.replaceState({}, "", keyword ? `/search?query=${encodeURIComponent(keyword)}` : "/search");
    }
  
    if (!keyword) {
      searchError.value = "";
      searchResults.value = {
        items: [],
        pagination: {
          page: 1,
          pageSize,
          totalCount: 0,
          totalPages: 0
        }
      };
      return;
    }
  
    searchLoading.value = true;
    searchError.value = "";
    try {
      const result = await api(`/api/member/search?query=${encodeURIComponent(keyword)}&page=${page}&pageSize=${pageSize}`);
      const pagination = result.pagination || result.Pagination || {};
      searchResults.value = {
        items: (result.items || result.Items || []).map((item) => {
          const normalized = normalizeSearchItem(item);
          return {
            ...normalized,
            matchedCommonSymptoms: normalized.matchedCommonSymptoms.map(normalizeSearchSymptom),
            matchedExtraSymptoms: normalized.matchedExtraSymptoms.map(normalizeSearchSymptom),
            relatedProducts: normalized.relatedProducts.map(normalizeSearchProduct),
            customerFeedbacks: normalized.customerFeedbacks.map(normalizeCustomerFeedback)
          };
        }),
        pagination: {
          page: pagination.page || pagination.Page || page,
          pageSize: pagination.pageSize || pagination.PageSize || pageSize,
          totalCount: pagination.totalCount || pagination.TotalCount || 0,
          totalPages: pagination.totalPages || pagination.TotalPages || 0
        }
      };
    } catch (error) {
      searchError.value = error.message || "搜索失败，请稍后重试";
    } finally {
      searchLoading.value = false;
    }
  }
  
  function openSearchResult(item) {
    const normalized = normalizeSearchItem(item);
    normalized.matchedCommonSymptoms = normalized.matchedCommonSymptoms.map(normalizeSearchSymptom);
    normalized.matchedExtraSymptoms = normalized.matchedExtraSymptoms.map(normalizeSearchSymptom);
    normalized.relatedProducts = normalized.relatedProducts.map(normalizeSearchProduct);
    normalized.customerFeedbacks = normalized.customerFeedbacks.map(normalizeCustomerFeedback);
    selectedSearchResult.value = normalized;
    sessionStorage.setItem(searchSelectionKey, JSON.stringify(normalized));
    navigate(`/search-result/${normalized.secondaryCategoryId}`);
  }
  
  function startConsultationFromSearch(item = selectedSearchDetail.value) {
    if (item) {
      sessionStorage.setItem(searchSelectionKey, JSON.stringify({
        primaryCategoryId: item.primaryCategoryId,
        primaryCategoryName: item.primaryCategoryName,
        secondaryCategoryId: item.secondaryCategoryId,
        secondaryCategoryName: item.secondaryCategoryName,
        selectedAt: Date.now()
      }));
    }
    navigate("/consultation");
  }

  function buildOnlineChatSearchIntent(item = selectedSearchDetail.value) {
    if (!item) return null;
    const primaryName = item.primaryCategoryName || "调理大类";
    const secondaryName = item.secondaryCategoryName || "二级分类";
    const description = String(item.secondaryDescription || item.primaryDescription || "").trim();
    const text = [
      `我想咨询一人一方茶饮定制。调理方向：${primaryName} / ${secondaryName}。`,
      description
    ].filter(Boolean).join("");

    return {
      primaryCategoryId: item.primaryCategoryId || "",
      primaryCategoryName: primaryName,
      secondaryCategoryId: item.secondaryCategoryId || "",
      secondaryCategoryName: secondaryName,
      text,
      createdAt: Date.now()
    };
  }

  async function startOnlineChatFromSearch(item = selectedSearchDetail.value) {
    const intent = buildOnlineChatSearchIntent(item);
    if (!intent) {
      setFeedback("暂时无法识别调理方向，请返回搜索后重试。");
      return;
    }

    let existingIntent = null;
    try {
      existingIntent = JSON.parse(sessionStorage.getItem(onlineChatSearchIntentKey) || "null");
    } catch {
      sessionStorage.removeItem(onlineChatSearchIntentKey);
    }
    if (
      existingIntent?.status === "sending" &&
      existingIntent.secondaryCategoryId === intent.secondaryCategoryId &&
      Date.now() - Number(existingIntent.createdAt || 0) < 8000
    ) {
      navigate("/online-chat");
      return;
    }

    sessionStorage.setItem(onlineChatSearchIntentKey, JSON.stringify({ ...intent, status: "sending" }));
    try {
      busy.value = true;
      await ensureOnlineChatSession();
      navigate("/online-chat");
      await loadOnlineChatMessages();
      await sendOnlineChatTextContent(intent.text);
      sessionStorage.removeItem(onlineChatSearchIntentKey);
      setFeedback("已把调理方向发送给顾问。");
    } catch (error) {
      onlineChatText.value = intent.text;
      setFeedback(error.message || "已进入在线咨询，请手动发送调理方向。");
    } finally {
      busy.value = false;
    }
  }

  async function startTeaProductPurchaseFromSearch(item = selectedSearchDetail.value) {
    const products = item?.relatedProducts || [];
    if (!products.length || !member.value) {
      setFeedback("暂无可购买的茶饮方案，请先在线咨询。");
      return;
    }

    busy.value = true;
    try {
      const order = await api("/api/member/product-orders", {
        method: "POST",
        body: JSON.stringify({
          memberId: activeMemberId(),
          useWalletBalance: false,
          items: products.map((product) => ({
            productId: product.id || product.Id,
            quantity: 1,
            days: selectedSearchCycleDays.value
          }))
        })
      });

      const session = order.session || order.Session || {};
      const sessionId = session.id || session.Id || "";
      if (!sessionId) {
        throw new Error("订单已创建，但未找到确认支付入口，请稍后重试。");
      }

      navigate(`/plan-payment/${sessionId}`);
    } catch (error) {
      setFeedback(error.message || "创建购买订单失败，请稍后重试。");
    } finally {
      busy.value = false;
    }
  }

  function openCustomerFeedbackDetail(feedbackId) {
    if (!feedbackId) return;
    navigate(`/customer-feedbacks/${encodeURIComponent(feedbackId)}`);
  }

  async function loadCustomerFeedbackDetail(feedbackId) {
    if (!feedbackId) return;
    customerFeedbackLoading.value = true;
    try {
      const result = await api(`/api/member/customer-feedbacks/${encodeURIComponent(feedbackId)}`);
      selectedCustomerFeedback.value = normalizeCustomerFeedback(result.feedback || result.Feedback || result);
    } catch {
      selectedCustomerFeedback.value = null;
      feedback.value = "客户反馈暂时无法查看";
    } finally {
      customerFeedbackLoading.value = false;
    }
  }

  function isSearchExtraSymptomSelected(symptomId) {
    return selectedSearchExtraSymptomIds.value.includes(symptomId);
  }

  function selectSearchCycleDays(days) {
    const normalizedDays = Number(days || 0);
    if (normalizedDays > 0) {
      selectedSearchCycleDays.value = normalizedDays;
    }
  }

  async function toggleSearchExtraSymptom(symptom) {
    const symptomId = symptom?.id || symptom?.Id || "";
    if (!symptomId) return;

    selectedSearchExtraSymptomIds.value = selectedSearchExtraSymptomIds.value.includes(symptomId)
      ? selectedSearchExtraSymptomIds.value.filter((item) => item !== symptomId)
      : [...selectedSearchExtraSymptomIds.value, symptomId];
    await refreshSearchDetailProducts();
  }

  async function refreshSearchDetailProducts() {
    const detail = selectedSearchDetail.value;
    if (!detail?.primaryCategoryId || !detail?.secondaryCategoryId) {
      return;
    }

    searchDetailProductsLoading.value = true;
    try {
      const params = new URLSearchParams({
        secondaryCategoryId: detail.secondaryCategoryId
      });
      const solutionResult = await api(`/api/member/tea-solutions?${params.toString()}`);
      const solutions = (solutionResult.solutions || solutionResult.Solutions || []).map(normalizeTeaSolution);
      selectedSearchResult.value = {
        ...detail,
        relatedProducts: solutions
      };
    } catch (error) {
      selectedSearchResult.value = {
        ...detail,
        relatedProducts: []
      };
      setFeedback(error.message || "茶饮解决方案暂时无法加载");
    } finally {
      searchDetailProductsLoading.value = false;
    }
  }

  async function refreshFeaturedDiary() {
    featuredDiaryLoading.value = true;
    try {
      const result = await api("/api/member/customer-feedbacks?limit=12");
      featuredDiaryData.value = {
        items: (result.items || result.Items || []).map(normalizeCustomerFeedback),
        totalCount: Number(result.totalCount || result.TotalCount || 0)
      };
    } catch (error) {
      featuredDiaryData.value = { items: [], totalCount: 0 };
      setFeedback(error.message || "精选日记暂时无法加载");
    } finally {
      featuredDiaryLoading.value = false;
    }
  }
  
  async function hydrateSearchResultDetail() {
    const secondaryId = searchResultSecondaryId.value;
    if (!secondaryId) return;
  
    let cachedDetail = null;
    try {
      const cached = JSON.parse(sessionStorage.getItem(searchSelectionKey) || "null");
      if (cached?.secondaryCategoryId === secondaryId) {
        cachedDetail = {
          ...normalizeSearchItem(cached),
          matchedCommonSymptoms: (cached.matchedCommonSymptoms || []).map(normalizeSearchSymptom),
          matchedExtraSymptoms: (cached.matchedExtraSymptoms || []).map(normalizeSearchSymptom),
          relatedProducts: (cached.relatedProducts || []).map(normalizeSearchProduct),
          customerFeedbacks: (cached.customerFeedbacks || []).map(normalizeCustomerFeedback)
        };
      }
    } catch {
      selectedSearchResult.value = null;
    }
  
    const fallback = buildSearchDetailFromCategories(secondaryId);
    const detail = {
      ...(fallback || {}),
      ...(cachedDetail || {}),
      matchedCommonSymptoms: fallback?.matchedCommonSymptoms?.length
        ? fallback.matchedCommonSymptoms
        : cachedDetail?.matchedCommonSymptoms || [],
      matchedExtraSymptoms: fallback?.matchedExtraSymptoms?.length
        ? fallback.matchedExtraSymptoms
        : cachedDetail?.matchedExtraSymptoms || [],
      relatedProducts: cachedDetail?.relatedProducts || fallback?.relatedProducts || [],
      matchReasonLabel: cachedDetail?.matchReasonLabel || fallback?.matchReasonLabel || "分类详情"
    };

    selectedSearchResult.value = detail.secondaryCategoryId ? detail : null;
    if (!detail?.primaryCategoryId || !detail?.secondaryCategoryId) {
      return;
    }

    selectedSearchExtraSymptomIds.value = [];
    selectedSearchCycleDays.value = treatmentCycleSettings.value.defaultDays || 20;
    await refreshSearchDetailProducts();

    try {
      const feedbackResult = await api(`/api/member/customer-feedbacks?primaryCategoryId=${encodeURIComponent(detail.primaryCategoryId)}&secondaryCategoryId=${encodeURIComponent(detail.secondaryCategoryId)}&limit=6`);
      detail.customerFeedbacks = (feedbackResult.items || feedbackResult.Items || []).map(normalizeCustomerFeedback);
    } catch {
      detail.customerFeedbacks = detail.customerFeedbacks || [];
    }

    selectedSearchResult.value = {
        ...selectedSearchResult.value,
        customerFeedbacks: detail.customerFeedbacks
    };
  }
  
  async function api(path, options = {}) {
    const requestUrl = path.startsWith("/api/") ? apiUrl(path) : path;
    let response;
    try {
      response = await fetch(requestUrl, {
        headers: { "Content-Type": "application/json" },
        ...options
      });
    } catch {
      throw new Error("网络连接不稳定，请稍后重试");
    }
  
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
      if (response.status === 401) {
        member.value = null;
        dashboard.value = null;
        memberDashboardLoaded.value = false;
        localStorage.removeItem(storageKey);
        clearMemberVideoRestoreState();
        if (!isPublicPath(currentPath.value)) {
          rememberRedirectPath(currentPath.value);
        }
        currentPath.value = "/login";
        window.history.replaceState({}, "", "/login");
        throw new Error("请先登录会员账号");
      }
      throw new Error(data.message || data.Message || "请求失败，请稍后重试");
    }
  
    return data;
  }

  function normalizeRegionItems(result) {
    return (result.items || result.Items || []).map((item) => ({
      code: item.code || item.Code || "",
      name: item.name || item.Name || "",
      parentCode: item.parentCode || item.ParentCode || "",
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? 0),
      active: item.active ?? item.Active ?? true
    }));
  }

  async function loadRegionProvinces() {
    if (regionOptions.provinces.length) return;
    const result = await api("/api/regions/provinces");
    regionOptions.provinces = normalizeRegionItems(result);
  }

  async function loadRegionCities(scope, provinceCode) {
    const key = `${scope}Cities`;
    if (!provinceCode) {
      regionOptions[key] = [];
      return;
    }
    const result = await api(`/api/regions/cities?provinceCode=${encodeURIComponent(provinceCode)}`);
    regionOptions[key] = normalizeRegionItems(result);
  }

  async function loadRegionDistricts(scope, cityCode) {
    const key = `${scope}Districts`;
    if (!cityCode) {
      regionOptions[key] = [];
      return;
    }
    const result = await api(`/api/regions/districts?cityCode=${encodeURIComponent(cityCode)}`);
    regionOptions[key] = normalizeRegionItems(result);
  }

  function findRegionName(items, code) {
    return items.find((item) => String(item.code) === String(code))?.name || "";
  }

  function buildSelectedRegionName(scope, form) {
    const cityName = findRegionName(regionOptions[`${scope}Cities`] || [], form.cityCode);
    if (cityName) return cityName;
    return form.cityName || "";
  }

  async function syncProfileRegionFormFromMember(source = member.value) {
    await loadRegionProvinces();
    profileRegionHydrating.value = true;
    try {
      profileRegionForm.provinceCode = source?.provinceCode || source?.ProvinceCode || "";
      profileRegionForm.cityCode = source?.cityCode || source?.CityCode || "";
      profileRegionForm.districtCode = source?.districtCode || source?.DistrictCode || "";
      profileRegionForm.addressDetail = source?.addressDetail || source?.AddressDetail || "";
      if (profileRegionForm.provinceCode) {
        await loadRegionCities("profile", profileRegionForm.provinceCode);
      }
      if (profileRegionForm.cityCode) {
        await loadRegionDistricts("profile", profileRegionForm.cityCode);
      }
      await nextTick();
    } finally {
      profileRegionHydrating.value = false;
    }
  }

  async function refreshQuietly(reason = "refresh") {
    try {
      await refresh(false);
    } catch (error) {
      console.warn(`member ${reason} failed`, error);
    }
  }
  
  function setFeedback(message) {
    feedback.value = message;
    window.setTimeout(() => {
      if (feedback.value === message) {
        feedback.value = "";
      }
    }, 2800);
  }
  
  function activeMemberId() {
    const current = member.value?.user || member.value?.User || member.value?.member || member.value?.Member || member.value;
    return current?.id || current?.Id || "";
  }
  
  function stopMemberHeartbeat() {
    if (memberHeartbeatHandle.value) {
      window.clearInterval(memberHeartbeatHandle.value);
      memberHeartbeatHandle.value = null;
    }
  }
  
  async function sendMemberWaitingHeartbeat() {
    const memberId = activeMemberId();
    const session = currentSession.value;
    if (
      !memberId ||
      !session?.id ||
      session.serviceMode !== "live_video" ||
      session.status !== "queued" ||
      !memberVideoIntent.value ||
      memberHeartbeatInFlight.value
    ) {
      return;
    }
  
    memberHeartbeatInFlight.value = true;
    try {
      await api(`/api/sessions/${session.id}/heartbeat`, {
        method: "POST",
        body: JSON.stringify({ memberId })
      });
    } catch (error) {
      console.warn("member waiting heartbeat failed", error);
    } finally {
      memberHeartbeatInFlight.value = false;
    }
  }
  
  function startMemberHeartbeat() {
    stopMemberHeartbeat();
    void sendMemberWaitingHeartbeat();
    memberHeartbeatHandle.value = window.setInterval(() => {
      void sendMemberWaitingHeartbeat();
    }, MEMBER_WAITING_HEARTBEAT_MS);
  }
  
  function normalizeSession(item) {
    return {
      id: item.session?.id || item.Session?.Id || "",
      sessionNo: item.session?.sessionNo || item.Session?.SessionNo || "--",
      status: item.session?.status || item.Session?.Status || "",
      queuedAt: item.session?.queuedAt || item.Session?.QueuedAt || "",
      acceptedAt: item.session?.acceptedAt || item.Session?.AcceptedAt || "",
      endedAt: item.session?.endedAt || item.Session?.EndedAt || "",
      waitDurationSeconds: Number(item.session?.waitDurationSeconds || item.Session?.WaitDurationSeconds || 0),
      callDurationSeconds: Number(item.session?.callDurationSeconds || item.Session?.CallDurationSeconds || 0),
      serviceMode: item.session?.serviceMode || item.Session?.ServiceMode || "live_video",
      intakeNotes: item.session?.intakeNotes || item.Session?.IntakeNotes || "",
      diagnosis: item.diagnosis || item.Diagnosis || null,
      plan: item.plan || item.Plan || null,
      payment: item.payment || item.Payment || null
    };
  }

  function upsertDashboardSessionBundle(bundle) {
    if (!bundle) return;
    const nextId = bundle?.session?.id || bundle?.Session?.Id || bundle?.id || bundle?.Id || "";
    if (!nextId) return;
    const rawSessions = dashboard.value?.sessions || dashboard.value?.Sessions || [];
    const nextSessions = [
      bundle,
      ...rawSessions.filter((item) => {
        const currentId = item?.session?.id || item?.Session?.Id || item?.id || item?.Id || "";
        return currentId !== nextId;
      })
    ];
    dashboard.value = {
      ...(dashboard.value || {}),
      sessions: nextSessions
    };
  }
  
  const sessions = computed(() => {
    const raw = dashboard.value?.sessions || dashboard.value?.Sessions || [];
    return raw.map(normalizeSession).sort((left, right) => String(right.queuedAt).localeCompare(String(left.queuedAt)));
  });
  
  const currentSession = computed(() => {
    const ranked = sessions.value.filter((item) => item.serviceMode !== "online_chat").sort((left, right) => {
      const leftPaymentStatus = left.payment?.status || left.payment?.Status || "";
      const rightPaymentStatus = right.payment?.status || right.payment?.Status || "";
      const priority = (item, paymentStatus) => {
        if (item.status === "active") return 0;
        if (item.status === "queued") return 1;
        if (paymentStatus === "pending" || item.status === "plan_ready") return 2;
        if (item.status === "completed") return 3;
        if (paymentStatus === "paid" || item.status === "paid") return 4;
        return 5;
      };
      const score = priority(left, leftPaymentStatus) - priority(right, rightPaymentStatus);
      if (score !== 0) return score;
      return String(right.queuedAt).localeCompare(String(left.queuedAt));
    });
  
    return ranked[0] || null;
  });
  
  const activeOnlineChatSession = computed(() =>
    sessions.value.find((item) => item.serviceMode === "online_chat" && ["queued", "active"].includes(item.status)) || null
  );

  const latestOnlineChatSession = computed(() =>
    sessions.value.find((item) => item.serviceMode === "online_chat") || null
  );

  const onlineChatSession = computed(() => activeOnlineChatSession.value || latestOnlineChatSession.value || null);
  
  const isLiveVideoSession = computed(() => currentSession.value?.serviceMode === "live_video");
  
  const paidSessions = computed(() =>
    sessions.value.filter((item) => {
      const paymentStatus = item.payment?.status || item.payment?.Status || "";
      return paymentStatus === "paid" || item.status === "paid";
    })
  );
  
  const primaryCategoryMap = computed(() => {
    const map = new Map();
    categories.value.forEach((item) => map.set(item.id || item.Id, item.name || item.Name));
    return map;
  });
  
  const secondaryCategoryMap = computed(() => {
    const map = new Map();
    categories.value.forEach((item) => {
      (item.children || item.Children || []).forEach((child) => {
        map.set(child.id || child.Id, child.name || child.Name);
      });
    });
    return map;
  });
  
  function splitSymptomText(value) {
    return String(value || "")
      .split(/[、，,;；\n]+/)
      .map((item) => item.trim())
      .filter(Boolean);
  }
  
  function resolveSymptomGroups(sourceDiagnosis) {
    if (!sourceDiagnosis) return [];
  
    const submittedSymptoms = sourceDiagnosis.submittedSymptoms || sourceDiagnosis.SubmittedSymptoms || [];
    if (submittedSymptoms.length) {
      return submittedSymptoms.map((record, index) => ({
        id: record.id || record.Id || `symptom-${index}`,
        title: `${record.primaryName || record.PrimaryName || "调理大类"} / ${record.secondaryName || record.SecondaryName || "二级症候"}`,
        symptoms: record.symptoms || record.Symptoms || []
      }));
    }
  
    const primaryId = sourceDiagnosis.primaryCategoryId || sourceDiagnosis.PrimaryCategoryId;
    const secondaryId = sourceDiagnosis.secondaryCategoryId || sourceDiagnosis.SecondaryCategoryId;
    const primaryName = primaryCategoryMap.value.get(primaryId) || "调理大类";
    const secondaryName = secondaryCategoryMap.value.get(secondaryId) || "二级症候";
    const symptoms = splitSymptomText(sourceDiagnosis.extraSymptoms || sourceDiagnosis.ExtraSymptoms);
  
    if (!symptoms.length) return [];
  
    return [
      {
        id: `${primaryId || "primary"}-${secondaryId || "secondary"}`,
        title: `${primaryName} / ${secondaryName}`,
        symptoms
      }
    ];
  }
  
  function resolvePlanItems(sourcePlan) {
    return sourcePlan?.planItems || sourcePlan?.PlanItems || [];
  }
  
  function numberValue(source, camel, pascal = camel) {
    return Number(source?.[camel] || source?.[pascal] || 0);
  }
  
  function buildRecordFromSession(session) {
    if (!session) return null;
  
    const diagnosis = session.diagnosis || null;
    const plan = session.plan || null;
    const payment = session.payment || null;
    const payableAmount = numberValue(payment, "payableAmount", "PayableAmount") || numberValue(plan, "totalPrice", "TotalPrice");
    const actualPaymentAmount = numberValue(payment, "amount", "Amount") || payableAmount;
    const adjustmentAmount = numberValue(payment, "adjustmentAmount", "AdjustmentAmount");
    const originalAmount = numberValue(payment, "originalAmount", "OriginalAmount");
    const discountAmount = numberValue(payment, "discountAmount", "DiscountAmount");
  
    return {
      id: session.id,
      sessionNo: session.sessionNo,
      queuedAt: session.queuedAt,
      acceptedAt: session.acceptedAt,
      endedAt: session.endedAt,
      status: session.status,
      serviceMode: session.serviceMode,
      intakeNotes: session.intakeNotes || "",
      waitDurationSeconds: Number(session.waitDurationSeconds || 0),
      callDurationSeconds: Number(session.callDurationSeconds || 0),
      symptomGroups: resolveSymptomGroups(diagnosis),
      supplement: diagnosis?.otherIssues || diagnosis?.OtherIssues || "",
      planItems: resolvePlanItems(plan),
      days: numberValue(plan, "days", "Days"),
      dailyPrice: numberValue(plan, "dailyPrice", "DailyPrice"),
      totalPrice: actualPaymentAmount,
      payableAmount,
      actualPaymentAmount,
      adjustmentAmount,
      originalAmount,
      discountAmount,
      paymentStatus: payment?.status || payment?.Status || "",
      precautions: plan?.precautions || plan?.Precautions || ""
    };
  }
  
  function hiddenUnpaidRecordThresholdMs() {
    return Math.max(0, Number(memberHomeConfig.value?.hideUnpaidPlanAfterHours || 24)) * 60 * 60 * 1000;
  }
  
  function isExpiredUnpaidRecord(record) {
    if (!record || record.paymentStatus === "paid" || !record.planItems?.length) return false;
    const endTime = parseTimeValue(record.endedAt);
    if (!endTime) return false;
    return Date.now() - endTime >= hiddenUnpaidRecordThresholdMs();
  }
  
  function shouldShowRecordOnHome(record) {
    return !!record && !isExpiredUnpaidRecord(record);
  }

  function shouldShowRecordInHistory(record) {
    if (!record) return false;
    if (record.planItems?.length) return true;
    return record.paymentStatus === "paid" || isExpiredUnpaidRecord(record);
  }
  
  const currentRecord = computed(() => {
    const record = buildRecordFromSession(currentSession.value);
    return shouldShowRecordOnHome(record) ? record : null;
  });
  const historyRecords = computed(() =>
    sessions.value
      .map(buildRecordFromSession)
      .filter(shouldShowRecordInHistory)
  );
  const historyRecordCount = computed(() => historyRecords.value.length);
  const historyRecordTotalDays = computed(() =>
    historyRecords.value.reduce((total, item) => total + Number(item?.days || 0), 0)
  );
  const recordDetailId = computed(() => (currentPath.value.startsWith("/records/") ? currentPath.value.slice("/records/".length) : ""));
  const selectedHistoryRecord = computed(() => historyRecords.value.find((item) => item.id === recordDetailId.value) || null);
  const selectedHistorySession = computed(() => sessions.value.find((item) => item.id === recordDetailId.value) || null);
  const planPaymentSessionId = computed(() => (currentPath.value.startsWith("/plan-payment/") ? currentPath.value.slice("/plan-payment/".length) : ""));
  const selectedPlanPaymentSession = computed(() => sessions.value.find((item) => item.id === planPaymentSessionId.value) || null);
  const selectedPlanPaymentRecord = computed(() => buildRecordFromSession(selectedPlanPaymentSession.value));
  const activePaymentSession = computed(() => selectedPlanPaymentSession.value || selectedHistorySession.value || currentSession.value);
  const searchResultSecondaryId = computed(() =>
    currentPath.value.startsWith("/search-result/") ? currentPath.value.slice("/search-result/".length) : ""
  );
  const customerFeedbackId = computed(() =>
    currentPath.value.startsWith("/customer-feedbacks/") ? decodeURIComponent(currentPath.value.slice("/customer-feedbacks/".length)) : ""
  );
  const selectedSearchDetail = computed(() => {
    const secondaryId = searchResultSecondaryId.value;
    if (!secondaryId) return null;
    if (selectedSearchResult.value?.secondaryCategoryId === secondaryId) {
      return selectedSearchResult.value;
    }
    return buildSearchDetailFromCategories(secondaryId);
  });
  const searchTreatmentCycleOptions = computed(() => treatmentCycleSettings.value.options || []);
  const selectedSearchCycleOption = computed(() =>
    searchTreatmentCycleOptions.value.find((item) => item.days === selectedSearchCycleDays.value) ||
    searchTreatmentCycleOptions.value[0] ||
    { days: 20, label: "精准调理周期" }
  );
  const selectedSearchProducts = computed(() => selectedSearchDetail.value?.relatedProducts || []);
  const selectedSearchPlanTotal = computed(() =>
    selectedSearchProducts.value.reduce((total, product) => {
      const unitPrice = Number(product.dailyPrice ?? product.price ?? 0) || 0;
      return total + unitPrice * selectedSearchCycleDays.value;
    }, 0)
  );
  const bottomNavItems = Object.freeze([
    {
      key: "home",
      label: "茶饮定制",
      route: "/",
      slot: "slot-home",
      icon: "home",
      isPrimary: false,
      enabled: true
    },
    {
      key: "therapy-diary",
      label: "客户反馈",
      route: "/customer-feedbacks",
      slot: "slot-left-2",
      icon: "diary",
      isPrimary: false,
      enabled: true
    },
    {
      key: "consultation",
      label: "四季养生",
      route: "/products",
      slot: "slot-consultation",
      icon: "tea-cup",
      isPrimary: true,
      enabled: true
    },
    {
      key: "wellness-classroom",
      label: "养生课堂",
      route: "/classroom",
      slot: "slot-right-1",
      icon: "classroom",
      isPrimary: false,
      enabled: true
    },
    {
      key: "profile",
      label: "个人中心",
      route: "/profile",
      slot: "slot-profile",
      icon: "profile",
      isPrimary: false,
      enabled: true
    }
  ]);
  const currentBottomTab = computed(() => {
    if (
      ["/records", "/profile", "/address-settings", "/wechat-bind", "/invite-code", "/my-constitution"].includes(currentPath.value) ||
      currentPath.value === "/wallet" ||
      currentPath.value.startsWith("/my-constitution/")
    ) {
      return "profile";
    }
    if (currentPath.value === "/therapy-diary" || currentPath.value === "/customer-feedbacks" || currentPath.value.startsWith("/customer-feedbacks/")) return "therapy-diary";
    if (
      currentPath.value === "/consultation" ||
      currentPath.value === "/products" ||
      currentPath.value === "/seasonal-health" ||
      currentPath.value.startsWith("/products/") ||
      currentPath.value.startsWith("/tea-products/") ||
      currentPath.value.startsWith("/product-checkout/") ||
      currentPath.value.startsWith("/tea-product-checkout/")
    ) return "consultation";
    if (currentPath.value === "/classroom" || currentPath.value.startsWith("/classroom/") || currentPath.value === "/wellness-classroom" || currentPath.value.startsWith("/wellness-classroom/")) return "wellness-classroom";
    return "home";
  });
  const showBottomNav = computed(
    () =>
      !!member.value &&
      !["/login", "/register", "/wechat-bind"].includes(currentPath.value) &&
      currentPath.value !== "/constitution-test" &&
      currentPath.value !== "/online-chat" &&
      !currentPath.value.startsWith("/viscera-diagnosis/") &&
      !currentPath.value.startsWith("/nodule-polyp/") &&
      !currentPath.value.startsWith("/products/") &&
      !currentPath.value.startsWith("/tea-products/") &&
      !currentPath.value.startsWith("/product-checkout/") &&
      !currentPath.value.startsWith("/tea-product-checkout/") &&
      !currentPath.value.startsWith("/records/") &&
      !currentPath.value.startsWith("/classroom/contents/") &&
      !currentPath.value.startsWith("/classroom/topics/") &&
      !currentPath.value.startsWith("/wellness-classroom/")
  );
  const showFloatingOnlineChat = computed(
    () =>
      !!member.value &&
      showBottomNav.value &&
      currentPath.value !== "/online-chat" &&
      !currentPath.value.startsWith("/plan-payment/") &&
      !currentPath.value.startsWith("/product-checkout/") &&
      !currentPath.value.startsWith("/tea-product-checkout/") &&
      !currentPath.value.startsWith("/tea-products/") &&
      !currentPath.value.startsWith("/products/")
  );
  const inviteCode = computed(() => inviteCardData.value?.inviteCode || "");
  const inviteRegisterUrl = computed(() => inviteCardData.value?.inviteRegisterUrl || "");
  const walletAvailableBalance = computed(() => Number(walletData.value?.summary?.availableBalance || 0));
  const walletPaymentEnabled = computed(() => paymentSettings.value.walletPaymentEnabled !== false);
  const walletTotalInAmount = computed(() => Number(walletData.value?.summary?.totalInAmount || 0));
  const walletTotalOutAmount = computed(() => Number(walletData.value?.summary?.totalOutAmount || 0));
  const walletRecentTransactions = computed(() => walletData.value?.recentTransactions || []);
  const normalizedHomeProducts = computed(() => homeProducts.value || []);
  const normalizedMallProducts = computed(() => mallProducts.value || []);
  const mallLineOptions = Object.freeze([
    { value: "", label: "全部" },
    { value: "24节气茶饮", label: "24节气茶饮" },
    { value: "药膳滋补", label: "药膳滋补" },
    { value: "药膳美食", label: "药膳美食" }
  ]);
  const homeCategorySections = computed(() => {
    if (serverHomeCategorySections.value.length) {
      return serverHomeCategorySections.value;
    }

    const groups = [
      {
        key: "viscera",
        title: "五脏六腑",
        subtitle: "按脏腑方向查看可调理内容"
      },
      {
        key: "common_disease",
        title: "常见病症",
        subtitle: "按日常困扰快速找到调理方向"
      }
    ];

    const activeCategories = (categories.value || [])
      .filter((category) => (category.active ?? category.Active) !== false)
      .map((category) => {
        const children = (category.children || category.Children || [])
          .filter((child) => (child.active ?? child.Active) !== false)
          .sort((left, right) => Number(left.sortOrder || left.SortOrder || 0) - Number(right.sortOrder || right.SortOrder || 0))
          .map((child) => ({
            id: child.id || child.Id || "",
            name: child.name || child.Name || "",
            description: child.description || child.Description || "",
            logoImageUrl: resolveLogoImageUrl(child.logoImageUrl || child.LogoImageUrl || "")
          }));

        return {
          id: category.id || category.Id || "",
          name: category.name || category.Name || "",
          description: category.description || category.Description || "",
          logoImageUrl: resolveLogoImageUrl(category.logoImageUrl || category.LogoImageUrl || ""),
          summary: (category.description || category.Description || "").trim()
            || (children.length
              ? `针对${children.slice(0, 2).map((child) => child.name).join("、")}等常见表现`
              : "查看常见表现，找到调理方向"),
          iconType: resolveHomeCategoryIconType(category.name || category.Name || ""),
          homeGroup: normalizeCategoryHomeGroup(category.homeGroup || category.HomeGroup),
          sortOrder: Number(category.sortOrder || category.SortOrder || 0),
          children
        };
      })
      .filter((category) => category.id && category.name && category.children.length)
      .sort((left, right) => left.sortOrder - right.sortOrder);

    return groups
      .map((group) => ({
        ...group,
        items: activeCategories.filter((category) => category.homeGroup === group.key)
      }))
      .filter((group) => group.items.length);
  });
  const homeCommonDiseaseSection = computed(() =>
    homeCategorySections.value.find((section) => section.key === "common_disease") || {
      key: "common_disease",
      title: "常见病症",
      subtitle: "按日常困扰快速找到调理方向",
      items: []
    });
  const nodulePolypCategories = computed(() =>
    (categories.value || [])
      .filter((category) =>
        (category.active ?? category.Active) !== false &&
        normalizeCategoryHomeGroup(category.homeGroup || category.HomeGroup) === "nodule_polyp")
      .map((category) => {
        const children = (category.children || category.Children || [])
          .filter((child) => (child.active ?? child.Active) !== false)
          .sort((left, right) => Number(left.sortOrder || left.SortOrder || 0) - Number(right.sortOrder || right.SortOrder || 0))
          .map((child) => ({
            id: child.id || child.Id || "",
            name: child.name || child.Name || "",
            description: child.description || child.Description || "",
            logoImageUrl: resolveLogoImageUrl(child.logoImageUrl || child.LogoImageUrl || ""),
            sortOrder: Number(child.sortOrder || child.SortOrder || 0)
          }));

        return {
          id: category.id || category.Id || "",
          name: category.name || category.Name || "",
          description: category.description || category.Description || "",
          logoImageUrl: resolveLogoImageUrl(category.logoImageUrl || category.LogoImageUrl || ""),
          sortOrder: Number(category.sortOrder || category.SortOrder || 0),
          children
        };
      })
      .filter((category) => category.id && category.children.length)
      .sort((left, right) => left.sortOrder - right.sortOrder));
  const homeVisceraSection = computed(() =>
    homeCategorySections.value.find((section) => section.key === "viscera") || {
      key: "viscera",
      title: "五脏六腑",
      subtitle: "按脏腑方向查看可调理内容",
      items: []
    });
  const productDetail = computed(() => selectedProductDetail.value?.detail || selectedProductDetail.value?.Detail || null);
  const productDetailCard = computed(() => selectedProductDetail.value?.product || selectedProductDetail.value?.Product || productDetail.value || null);
  const productDetailIsTea = computed(() => Boolean(productDetail.value?.isTeaDrink ?? productDetail.value?.IsTeaDrink));
  const productDetailPrice = computed(() => Number(productDetailCard.value?.price || productDetailCard.value?.Price || productDetail.value?.price || productDetail.value?.Price || 0));
  const productCategoryKey = computed(() => resolveProductCategoryKey(productDetailCard.value?.line || productDetailCard.value?.Line || ""));
  const productMemberDiscountRate = computed(() => resolveMemberDiscountRate(productCategoryKey.value));
  const productMemberUnitPrice = computed(() => Number((productDetailPrice.value * productMemberDiscountRate.value / 100).toFixed(2)));
  const mallBulkDiscountOptions = computed(() => mallBulkDiscountSettings.value.options || []);
  const selectedProductPackageOption = computed(() => {
    const options = mallBulkDiscountOptions.value;
    return options.find((item) => Number(item.packageSize) === Number(productPurchaseForm.packageSize)) || options[0] || {
      packageSize: 1,
      label: "1份装",
      discountRate: 100,
      recommended: false
    };
  });
  const productPackageSize = computed(() => Math.max(1, Number(selectedProductPackageOption.value.packageSize || 1)));
  const productPackageCount = computed(() => Math.max(1, Number(productPurchaseForm.quantity || 1)));
  const productActualQuantity = computed(() => productPackageSize.value * productPackageCount.value);
  const productBulkDiscountRate = computed(() => Math.min(100, Math.max(1, Number(selectedProductPackageOption.value.discountRate || 100))));
  const productBulkUnitPrice = computed(() => Number((productMemberUnitPrice.value * productBulkDiscountRate.value / 100).toFixed(2)));
  const productPackageCards = computed(() => mallBulkDiscountOptions.value.map((option) => {
    const packageSize = Math.max(1, Number(option.packageSize || 1));
    const unitPrice = Number((productMemberUnitPrice.value * Number(option.discountRate || 100) / 100).toFixed(2));
    return {
      ...option,
      packageSize,
      unitPrice,
      totalPrice: Number((unitPrice * packageSize).toFixed(2)),
      selected: packageSize === productPackageSize.value
    };
  }));
  const productDetailMediaItems = computed(() => (productDetail.value?.media || productDetail.value?.Media || [])
    .map((media, index) => ({
      id: media.id || media.Id || `product-media-${index}`,
      mediaType: productMediaType(media) || "image",
      storageUrl: productMediaUrl(media),
      sortOrder: Number(media.sortOrder ?? media.SortOrder ?? index + 1) || index + 1
    }))
    .filter((media) => media.storageUrl)
    .sort((left, right) => left.sortOrder - right.sortOrder));
  const productHeroMedia = computed(() => {
    const coverUrl = productDetailCard.value?.coverImageUrl || productDetailCard.value?.CoverImageUrl || "";
    const firstMedia = productDetailMediaItems.value[0] || null;
    return {
      mediaType: firstMedia?.mediaType || "image",
      storageUrl: coverUrl || firstMedia?.storageUrl || "",
      hasVideo: productDetailMediaItems.value.some((item) => String(item.mediaType).toLowerCase() === "video") || Boolean(productDetailCard.value?.hasVideo)
    };
  });
  const productHeroCounter = computed(() => `1/${Math.max(1, productDetailMediaItems.value.length || (productHeroMedia.value.storageUrl ? 1 : 0))}`);
  const productDetailTags = computed(() => {
    const rawTags = productDetail.value?.tags || productDetail.value?.Tags || [];
    const tags = Array.isArray(rawTags) ? rawTags : String(rawTags || "").split(/[，,、\s]+/);
    return tags
      .map((item) => String(item || "").trim())
      .filter(Boolean)
      .slice(0, 4);
  });
  const productDetailIngredients = computed(() => (productDetail.value?.ingredients || productDetail.value?.Ingredients || [])
    .map((item, index) => ({
      materialId: item.materialId || item.MaterialId || `ingredient-${index}`,
      materialName: item.materialName || item.MaterialName || "",
      category: item.category || item.Category || "",
      imageUrl: item.imageUrl || item.ImageUrl ? resolveMemberHomeImageUrl(item.imageUrl || item.ImageUrl) : "",
      natureFlavor: item.natureFlavor || item.NatureFlavor || "",
      traditionalDirection: item.traditionalDirection || item.TraditionalDirection || "",
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1
    }))
    .filter((item) => item.materialName)
    .sort((left, right) => left.sortOrder - right.sortOrder));
  const productDetailRelatedWellnessClasses = computed(() =>
    (productDetail.value?.relatedWellnessClasses || productDetail.value?.RelatedWellnessClasses || [])
      .map(normalizeWellnessClassArticle)
      .filter((item) => item.id && item.title)
  );
  const productIntroHighlights = computed(() => [
    { icon: "盅", title: productDetailCard.value?.secondaryCategoryName || productDetailCard.value?.SecondaryCategoryName || "温和滋养" },
    { icon: "茶", title: "增强体力" },
    { icon: "参", title: productDetailCard.value?.primaryCategoryName || productDetailCard.value?.PrimaryCategoryName || "改善虚弱" },
    { icon: "盾", title: "温和滋补" }
  ]);
  const teaCurrentSolution = computed(() => {
    const raw = productDetail.value?.solution || productDetail.value?.Solution || null;
    return raw ? normalizeTeaSolution(raw) : null;
  });
  const teaSolutionDays = computed(() => Math.max(0, Number(teaCurrentSolution.value?.days || 0) || 0));
  const teaSolutionPrice = computed(() => Number(teaCurrentSolution.value?.price || 0) || 0);
  const teaHasSolution = computed(() => Boolean(teaCurrentSolution.value?.id));
  const teaSolutionHeroImage = computed(() => {
    const solutionImage = teaCurrentSolution.value?.imageUrl || "";
    if (solutionImage) return resolveMemberHomeImageUrl(solutionImage);
    return productHeroMedia.value.storageUrl || "";
  });
  const teaSolutionTitle = computed(() => {
    const secondaryName = productDetailCard.value?.secondaryCategoryName || productDetailCard.value?.SecondaryCategoryName || "";
    const solutionName = teaCurrentSolution.value?.name || "";
    if (secondaryName && solutionName) return `${secondaryName} · ${solutionName}`;
    return solutionName || secondaryName || productDetailCard.value?.name || "方案详情";
  });
  const teaSolutionDescription = computed(() =>
    teaCurrentSolution.value?.description
    || productDetailCard.value?.suitableFor
    || productDetailCard.value?.homeRecommendText
    || "根据当前调理方向定制茶饮组合，按周期温和调养。"
  );
  const teaSolutionTags = computed(() => {
    const rawTags = teaCurrentSolution.value?.tags || [];
    const tags = Array.isArray(rawTags) ? rawTags : String(rawTags || "").split(/[，,、\s]+/);
    return tags
      .map((item) => String(item || "").trim())
      .filter(Boolean)
      .slice(0, 4);
  });
  const teaProductExtraSymptoms = computed(() => (productDetail.value?.extraSymptoms || productDetail.value?.ExtraSymptoms || [])
    .map((item, index) => ({
      id: item.id || item.Id || `tea-extra-${index}`,
      name: item.name || item.Name || "",
      remark: item.remark || item.Remark || "",
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1
    }))
    .filter((item) => item.id && item.name)
    .sort((left, right) => left.sortOrder - right.sortOrder));
  const teaProductAddonProducts = computed(() => (productDetail.value?.addonProducts || productDetail.value?.AddonProducts || [])
    .map(normalizeMemberProduct)
    .filter((item) => item.id));
  const selectedTeaAddonProducts = computed(() => {
    const selectedIds = new Set(selectedTeaAddonSymptomIds.value.map((id) => String(id)));
    if (!selectedIds.size) return [];
    const seen = new Set();
    return teaProductAddonProducts.value.filter((product) => {
      const ids = product.extraSymptomIds || [];
      const matched = ids.some((id) => selectedIds.has(String(id)));
      if (!matched || seen.has(product.id)) return false;
      seen.add(product.id);
      return true;
    });
  });
  const teaAddonGiftGlobalEnabled = computed(() => Boolean(
    productDetail.value?.teaAddonGiftSettings?.globalFreeEnabled
    ?? productDetail.value?.TeaAddonGiftSettings?.GlobalFreeEnabled
    ?? teaAddonGiftSettings.value.globalFreeEnabled
  ));
  const teaAddonSymptomOptions = computed(() => teaProductExtraSymptoms.value.map((symptom) => {
    const product = teaProductAddonProducts.value.find((item) =>
      (item.extraSymptomIds || []).some((id) => String(id) === String(symptom.id))
    );
    const gifted = product
      ? teaAddonGiftGlobalEnabled.value || Boolean(product.teaAddonGiftEnabled || product.TeaAddonGiftEnabled)
      : false;
    const memberUnitPrice = product ? productMemberUnitPriceFor(product) : 0;
    const quantity = Math.max(1, teaSolutionDays.value || 1);
    return {
      ...symptom,
      product,
      productName: product?.name || product?.Name || "",
      productCoverImageUrl: product?.coverImageUrl || product?.CoverImageUrl || "",
      memberUnitPrice,
      quantity,
      subtotal: Number((memberUnitPrice * quantity).toFixed(2)),
      gifted,
      selected: selectedTeaAddonSymptomIds.value.some((id) => String(id) === String(symptom.id))
    };
  }));
  const teaMainLineItem = computed(() => {
    const product = productDetailCard.value;
    if (!product) return null;
    const quantity = productDetailIsTea.value && teaHasSolution.value ? teaSolutionDays.value : 1;
    const solutionPrice = productDetailIsTea.value && teaHasSolution.value ? teaSolutionPrice.value : productMemberUnitPriceFor(product);
    return {
      ...product,
      lineType: "main",
      originalUnitPrice: Number(product.price || product.Price || 0),
      memberUnitPrice: productMemberUnitPriceFor(product),
      finalUnitPrice: quantity > 0 ? Number((solutionPrice / quantity).toFixed(2)) : solutionPrice,
      quantity,
      subtotal: solutionPrice,
      gifted: false
    };
  });
  const teaAddonLineItems = computed(() => selectedTeaAddonProducts.value.map((product) => {
    const originalUnitPrice = Number(product.price || product.Price || 0);
    const memberUnitPrice = productMemberUnitPriceFor(product);
    const gifted = teaAddonGiftGlobalEnabled.value || Boolean(product.teaAddonGiftEnabled || product.TeaAddonGiftEnabled);
    const quantity = Math.max(1, teaSolutionDays.value || 1);
    const finalUnitPrice = gifted ? 0 : memberUnitPrice;
    return {
      ...product,
      lineType: "addon",
      originalUnitPrice,
      memberUnitPrice,
      finalUnitPrice,
      quantity,
      subtotal: Number((finalUnitPrice * quantity).toFixed(2)),
      gifted
    };
  }));
  const teaOrderLineItems = computed(() => [
    ...(teaMainLineItem.value ? [teaMainLineItem.value] : []),
    ...teaAddonLineItems.value
  ]);
  const teaAddonMemberAmount = computed(() => Number(teaAddonLineItems.value.reduce((sum, item) => sum + Number(item.memberUnitPrice || 0) * Math.max(1, Number(item.quantity || 1)), 0).toFixed(2)));
  const teaAddonDailyAmount = computed(() => Number(teaAddonLineItems.value.reduce((sum, item) => sum + Number(item.memberUnitPrice || 0), 0).toFixed(2)));
  const teaAddonGiftDiscountAmount = computed(() => Number(teaAddonLineItems.value
    .filter((item) => item.gifted)
    .reduce((sum, item) => sum + Number(item.memberUnitPrice || 0) * Math.max(1, Number(item.quantity || 1)), 0)
    .toFixed(2)));
  const teaOrderAmount = computed(() => Number(teaOrderLineItems.value.reduce((sum, item) => sum + Number(item.subtotal ?? item.finalUnitPrice ?? 0), 0).toFixed(2)));
  const teaOriginalAmount = computed(() => Number(teaOrderLineItems.value.reduce((sum, item) => sum + Number(item.originalUnitPrice || 0) * Math.max(1, Number(item.quantity || 1)), 0).toFixed(2)));
  const teaMainOriginalAmount = computed(() => Number(((Number(productDetailCard.value?.price || productDetailCard.value?.Price || 0) || 0) * Math.max(1, teaSolutionDays.value || 1)).toFixed(2)));
  const teaPlanOriginalAmount = computed(() => teaOriginalAmount.value);
  const teaPlanDiscountAmount = computed(() => Number(Math.max(0, teaPlanOriginalAmount.value - teaOrderAmount.value).toFixed(2)));
  const teaPlanDiscountPercent = computed(() => {
    if (teaPlanOriginalAmount.value <= 0) return 0;
    return Number((teaPlanDiscountAmount.value / teaPlanOriginalAmount.value * 100).toFixed(1));
  });
  const teaSelectedAddonCount = computed(() => teaAddonLineItems.value.length);
  const productPurchaseQuantity = computed(() => Math.max(1, Number(productPurchaseForm.quantity || 1)));
  const productPurchaseDays = computed(() => productDetailIsTea.value ? 0 : 0);
  const productOrderAmount = computed(() => {
    if (productDetailIsTea.value) {
      return teaOrderAmount.value;
    }
    const multiplier = productDetailIsTea.value ? productPurchaseDays.value : 1;
    const quantity = productDetailIsTea.value ? productPurchaseQuantity.value : productActualQuantity.value;
    const unitPrice = productDetailIsTea.value ? productMemberUnitPrice.value : productBulkUnitPrice.value;
    return Number((unitPrice * quantity * multiplier).toFixed(2));
  });
  const productCheckoutOriginalAmount = computed(() => {
    if (productDetailIsTea.value) {
      return teaOriginalAmount.value;
    }
    const multiplier = productDetailIsTea.value ? productPurchaseDays.value : 1;
    const quantity = productDetailIsTea.value ? productPurchaseQuantity.value : productActualQuantity.value;
    return Number((productDetailPrice.value * quantity * multiplier).toFixed(2));
  });
  const productCheckoutDiscountAmount = computed(() =>
    Number(Math.max(0, productCheckoutOriginalAmount.value - productOrderAmount.value).toFixed(2))
  );
  const productCheckoutSpecText = computed(() => {
    if (productDetailIsTea.value) {
      return teaHasSolution.value
        ? `${teaCurrentSolution.value.name} · ${teaSolutionDays.value}天`
        : "请先选择调理方案";
    }
    return `${selectedProductPackageOption.value.label || `${productPackageSize.value}份装`}（${productPackageSize.value}包）`;
  });
  const productCheckoutUnitText = computed(() => {
    if (productDetailIsTea.value) {
      return teaHasSolution.value
        ? `方案价 ${formatCurrency(teaSolutionPrice.value)} · ${teaSolutionDays.value}包`
        : "未选择调理方案";
    }
    return `${selectedProductPackageOption.value.label || `${productPackageSize.value}份装`} ${formatCurrency(productBulkUnitPrice.value)}/份`;
  });
  const productPriceBreakdownText = computed(() => {
    if (!productDetailIsTea.value) {
      return `会员价 ${formatCurrency(productMemberUnitPrice.value)} · 多购 ${formatCurrency(productBulkUnitPrice.value)}/份`;
    }
    if (!teaHasSolution.value) {
      return "请先选择调理方案";
    }
    const parts = [`方案价 ${formatCurrency(teaSolutionPrice.value)}`];
    if (teaAddonLineItems.value.length) {
      parts.push(`附品 ${formatCurrency(teaAddonDailyAmount.value)} × ${teaSolutionDays.value}天`);
    }
    if (teaAddonGiftDiscountAmount.value > 0) {
      return `${parts.join(" + ")} - 赠送 ${formatCurrency(teaAddonGiftDiscountAmount.value)}`;
    }
    return parts.join(" + ");
  });

  function resolveProductCategoryKey(line) {
    const value = String(line || "");
    if (value.includes("滋补")) return "tonic";
    if (value.includes("美食")) return "food";
    if (value.includes("茶")) return "tea";
    return "food";
  }

  function resolveMemberDiscountRate(categoryKey) {
    const activeMember = member.value || {};
    const memberLevelKey = activeMember.levelKey || activeMember.LevelKey || "standard";
    const levels = membershipLevels.value || [];
    const level = levels.find((item) => String(item.key || item.Key) === String(memberLevelKey))
      || levels.find((item) => String(item.key || item.Key) === "standard");
    const discounts = level?.discounts || level?.Discounts || [];
    const discount = discounts.find((item) => String(item.categoryKey || item.CategoryKey) === String(categoryKey));
    return Math.min(100, Math.max(1, Number(discount?.discountRate ?? discount?.DiscountRate ?? 100) || 100));
  }

  function productMemberUnitPriceFor(product) {
    const price = Number(product?.price || product?.Price || 0);
    const categoryKey = resolveProductCategoryKey(product?.line || product?.Line || "");
    const discountRate = resolveMemberDiscountRate(categoryKey);
    return Number((price * discountRate / 100).toFixed(2));
  }

  function setProductPackageSize(packageSize) {
    productPurchaseForm.packageSize = Math.max(1, Number(packageSize || 1));
  }

  function adjustProductPackageCount(delta) {
    productPurchaseForm.quantity = Math.max(1, productPackageCount.value + delta);
  }

  function isTeaAddonSymptomSelected(symptomId) {
    return selectedTeaAddonSymptomIds.value.some((id) => String(id) === String(symptomId));
  }

  function toggleTeaAddonSymptom(symptomId) {
    if (!symptomId) return;
    if (isTeaAddonSymptomSelected(symptomId)) {
      selectedTeaAddonSymptomIds.value = selectedTeaAddonSymptomIds.value.filter((id) => String(id) !== String(symptomId));
      return;
    }
    selectedTeaAddonSymptomIds.value = [...selectedTeaAddonSymptomIds.value, symptomId];
  }

  function maskPhone(value) {
    const text = String(value || "");
    if (text.length < 7) return text || "--";
    return `${text.slice(0, 3)}****${text.slice(-4)}`;
  }

  function resolveHomeCategoryIconType(name) {
    const source = String(name || "");
    if (source.includes("睡")) return "moon";
    if (source.includes("气") || source.includes("血")) return "drop";
    if (source.includes("女") || source.includes("经") || source.includes("宫")) return "flower";
    if (source.includes("代谢") || source.includes("湿") || source.includes("浮肿") || source.includes("体态")) return "leaf";
    if (source.includes("肝")) return "liver";
    if (source.includes("脾")) return "grain";
    if (source.includes("胃")) return "bowl";
    if (source.includes("肺")) return "cloud";
    if (source.includes("心")) return "heart";
    return "leaf";
  }
  const productWalletUsedAmount = computed(() => {
    return calculateWalletUsedAmount({
      enabled: walletPaymentEnabled.value && productPurchaseForm.useWalletBalance,
      amount: productOrderAmount.value,
      balance: walletAvailableBalance.value
    });
  });
  const productExternalPayAmount = computed(() => calculateExternalPayAmount({
    amount: productOrderAmount.value,
    walletUsedAmount: productWalletUsedAmount.value
  }));
  const memberWechatNickname = computed(() => member.value?.wechatNickname || member.value?.WechatNickname || "");
  const memberWechatAvatarUrl = computed(() => member.value?.wechatAvatarUrl || member.value?.WechatAvatarUrl || "");
  const memberWechatOpenId = computed(() => member.value?.wechatOpenId || member.value?.WechatOpenId || "");
  const hasWechatBinding = computed(() => Boolean(memberWechatOpenId.value));
  const latestPromotionApplication = computed(() => {
    const applications = dashboard.value?.applications || dashboard.value?.Applications || [];
    return [...applications].sort((left, right) => {
      const leftTime = Date.parse(left?.createdAt || left?.CreatedAt || "") || 0;
      const rightTime = Date.parse(right?.createdAt || right?.CreatedAt || "") || 0;
      return rightTime - leftTime;
    })[0] || null;
  });
  const hasPromotionIdentity = computed(() => {
    const source = dashboard.value?.member || dashboard.value?.Member || member.value || {};
    const role = String(source.promotionRole || source.PromotionRole || "").toLowerCase();
    const status = String(source.promotionStatus || source.PromotionStatus || "").toLowerCase();
    return ["promoter", "city_agent"].includes(role) && status === "active";
  });
  const isWechatBrowser = computed(() => /MicroMessenger/i.test(window.navigator.userAgent || ""));
  const profileDisplayName = computed(() => memberWechatNickname.value || member.value?.name || member.value?.Name || "会员用户");
  const profilePhone = computed(() => member.value?.phone || member.value?.Phone || "--");
  const profileCityName = computed(() => {
    const memberRegion = member.value || {};
    const parts = [
      memberRegion.provinceName || memberRegion.ProvinceName,
      memberRegion.cityName || memberRegion.CityName,
      memberRegion.districtName || memberRegion.DistrictName
    ].filter(Boolean);
    return parts.length ? parts.join(" / ") : "未设置";
  });
  const profileAddressSummary = computed(() => (profileCityName.value === "未设置" ? "地址设置" : profileCityName.value));
  const profileAvatarInitial = computed(() => profileDisplayName.value.slice(0, 1) || "我");
  const memberShippingAddress = computed(() => {
    const source = member.value || {};
    const provinceName = source.provinceName || source.ProvinceName || "";
    const cityName = source.cityName || source.CityName || "";
    const districtName = source.districtName || source.DistrictName || "";
    const addressDetail = source.addressDetail || source.AddressDetail || "";
    const phone = source.phone || source.Phone || "";
    const name = source.name || source.Name || profileDisplayName.value;
    return {
      name,
      phone,
      maskedPhone: maskPhone(phone),
      provinceName,
      cityName,
      districtName,
      addressDetail,
      fullAddress: [provinceName, cityName, districtName, addressDetail].filter(Boolean).join(""),
      hasAddress: Boolean(provinceName && cityName && addressDetail)
    };
  });
  const wechatBindTitle = computed(() => (hasWechatBinding.value ? "微信已绑定" : "绑定微信，后续可免密码登录"));
  const wechatBindHint = computed(() => {
    if (hasWechatBinding.value) return "已保存微信头像、昵称和 openid，后续可用于微信快捷登录与微信支付。";
    if (!isWechatBrowser.value) return "微信授权需要在微信内打开。你可以先跳过，后续在个人中心继续绑定。";
    return "建议现在完成绑定，后续微信支付和快捷登录会更顺畅。";
  });
  const profileAssetCards = computed(() => [
    {
      key: "wallet",
      title: "零钱",
      value: formatCurrency(walletAvailableBalance.value),
      hint: "可用于余额支付",
      route: "/wallet",
      tone: "asset-wallet",
    }
  ]);
  const pendingPaymentAmount = computed(() => Number(activePaymentSession.value?.payment?.amount || activePaymentSession.value?.payment?.Amount || 0));
  const pendingPaymentWalletUsedAmount = computed(() => {
    const payment = activePaymentSession.value?.payment || activePaymentSession.value?.Payment || {};
    const savedWalletUsed = Number(payment.walletUsedAmount || payment.WalletUsedAmount || 0);
    if (savedWalletUsed > 0 || String(payment.status || payment.Status || "").toLowerCase() === "paid") {
      return savedWalletUsed;
    }
    return calculateWalletUsedAmount({
      enabled: walletPaymentEnabled.value && walletPaymentSelected.value,
      amount: pendingPaymentAmount.value,
      balance: walletAvailableBalance.value
    });
  });
  const pendingPaymentExternalAmount = computed(() => {
    const payment = activePaymentSession.value?.payment || activePaymentSession.value?.Payment || {};
    const savedExternal = Number(payment.externalPayAmount || payment.ExternalPayAmount || 0);
    if (String(payment.status || payment.Status || "").toLowerCase() === "paid") {
      return savedExternal;
    }
    return calculateExternalPayAmount({
      amount: pendingPaymentAmount.value,
      walletUsedAmount: pendingPaymentWalletUsedAmount.value
    });
  });
  
  const orderStatusLabel = computed(() => {
    if (!currentRecord.value?.planItems?.length) return "";
    return currentRecord.value.paymentStatus === "paid" ? "已支付" : "待确认支付";
  });
  
  const sessionNo = computed(() => currentRecord.value?.sessionNo || "暂无会话");
  
  function sessionStatusLabel(status) {
    return (
      {
        queued: "等待接线中",
        active: "视频连线中",
        completed: "接诊已结束",
        plan_ready: "方案已送达",
        paid: "已支付"
      }[status] || "暂无状态"
    );
  }
  
  function therapyStatusLabel(record) {
    if (!record) return "暂无数据";
    if (record.paymentStatus === "paid") return "已完成支付";
    return sessionStatusLabel(record.status);
  }
  
  function recordPaymentStatusLabel(record) {
    if (!record?.planItems?.length) return "";
    return record.paymentStatus === "paid" ? "已支付" : "待支付";
  }
  
  function formatCurrency(value) {
    return `¥${Number(value || 0).toFixed(2)}`;
  }
  
  function planItemOriginalUnitPrice(item) {
    return Number(item?.originalUnitPrice || item?.OriginalUnitPrice || item?.unitPrice || item?.UnitPrice || 0);
  }
  
  function planItemDiscountRate(item) {
    return Number(item?.discountRate || item?.DiscountRate || 100);
  }
  
  function planItemUnitPrice(item) {
    return Number(item?.unitPrice || item?.UnitPrice || 0);
  }
  
  function planItemQuantity(item) {
    return Number(item?.quantity || item?.Quantity || 0);
  }
  
  function planItemDays(item) {
    return Number(item?.days || item?.Days || 0);
  }
  
  function planItemSubtotal(item) {
    return Number(item?.subtotal || item?.Subtotal || 0);
  }
  
  function planItemDiscountAmount(item) {
    return Number(item?.discountAmount || item?.DiscountAmount || 0);
  }
  
  function planItemOriginalAmount(item) {
    const subtotal = planItemSubtotal(item);
    const discountAmount = planItemDiscountAmount(item);
    if (subtotal > 0 || discountAmount > 0) {
      return Number((subtotal + discountAmount).toFixed(2));
    }

    const originalUnitPrice = planItemOriginalUnitPrice(item);
    const quantity = Math.max(1, planItemQuantity(item));
    const days = planItemDays(item);
    return days > 0
      ? Number((originalUnitPrice * quantity * days).toFixed(2))
      : Number((originalUnitPrice * quantity).toFixed(2));
  }
  
  function planItemPriceSummary(item) {
    const unitPrice = planItemUnitPrice(item);
    const quantity = Math.max(1, planItemQuantity(item));
    const days = planItemDays(item);
    const subtotal = planItemSubtotal(item);
  
    if (days > 0) {
      return `${formatCurrency(unitPrice)}/天 × ${days}天 = ${formatCurrency(subtotal)}`;
    }
  
    return `${formatCurrency(unitPrice)} × ${quantity}份 = ${formatCurrency(subtotal)}`;
  }
  
  function planItemDiscountSummary(item) {
    const discountAmount = planItemDiscountAmount(item);
    const discountRate = planItemDiscountRate(item);
    const originalAmount = planItemOriginalAmount(item);
  
    if (discountAmount <= 0) {
      return originalAmount > 0 ? `原价 ${formatCurrency(originalAmount)}` : "无优惠";
    }
  
    const parts = [`原价 ${formatCurrency(originalAmount)}`];
    if (discountRate > 0 && Math.round(discountRate) < 100) {
      parts.push(`折扣 ${discountRate.toFixed(0)}%`);
    }
    parts.push(`优惠 ${formatCurrency(discountAmount)}`);
    return parts.join("，");
  }
  
  function recordOriginalTotal(record) {
    if (record?.planItems?.length) {
      return Number(record.planItems.reduce((sum, item) => sum + planItemOriginalAmount(item), 0).toFixed(2));
    }
    const paymentOriginalAmount = Number(record?.originalAmount || record?.OriginalAmount || record?.payment?.originalAmount || record?.Payment?.OriginalAmount || 0);
    if (paymentOriginalAmount > 0) return Number(paymentOriginalAmount.toFixed(2));
    return 0;
  }
  
  function recordDiscountTotal(record) {
    if (record?.planItems?.length) {
      return Number(record.planItems.reduce((sum, item) => sum + planItemDiscountAmount(item), 0).toFixed(2));
    }
    const paymentDiscountAmount = Number(record?.discountAmount || record?.DiscountAmount || record?.payment?.discountAmount || record?.Payment?.DiscountAmount || 0);
    if (paymentDiscountAmount > 0) return Number(paymentDiscountAmount.toFixed(2));
    return 0;
  }
  
  function formatRecordDate(value) {
    if (!value) return "--";
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return "--";
    const year = date.getFullYear();
    const month = `${date.getMonth() + 1}`.padStart(2, "0");
    const day = `${date.getDate()}`.padStart(2, "0");
    return `${year}-${month}-${day}`;
  }

  function formatChatTimelineTime(value) {
    if (!value) return "";
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return "";
    return `${date.getFullYear()}年${`${date.getMonth() + 1}`.padStart(2, "0")}月${`${date.getDate()}`.padStart(2, "0")}日 ${`${date.getHours()}`.padStart(2, "0")}:${`${date.getMinutes()}`.padStart(2, "0")}`;
  }

  function buildChatTimelineItems(messages = []) {
    const items = [];
    let previousTime = 0;

    for (const message of messages) {
      const time = new Date(message.createdAt).getTime();
      const hasValidTime = !Number.isNaN(time);
      const shouldShowTimeline = hasValidTime && (!previousTime || time - previousTime > 5 * 60 * 1000);
      if (shouldShowTimeline) {
        items.push({
          type: "time",
          key: `time-${message.id || message.seq || time}`,
          label: formatChatTimelineTime(message.createdAt)
        });
      }

      items.push({
        type: "message",
        key: `message-${message.id || message.seq}`,
        message
      });

      if (hasValidTime) {
        previousTime = time;
      }
    }

    return items;
  }
  
  function formatDiarySessionLabel(session) {
    const sessionNo = session?.sessionNo || session?.SessionNo || session?.id || session?.Id || "--";
    const date = formatRecordDate(session?.endedAt || session?.EndedAt || session?.acceptedAt || session?.AcceptedAt || session?.queuedAt || session?.QueuedAt);
    return `${sessionNo} · ${date}`;
  }
  
  function diaryAttachmentTypeLabel(type) {
    if (type === "video") return "视频";
    if (type === "audio") return "语音";
    return "图片";
  }
  
  function mediaUrl(value) {
    const url = String(value || "");
    if (!url) return "";
    return url.startsWith("http://") || url.startsWith("https://") ? url : `${apiOrigin()}${url}`;
  }
  
  function walletTransactionTypeLabel(value) {
    switch (String(value || "").trim().toLowerCase()) {
      case "settlement_transfer_in":
        return "结算单转入";
      case "admin_recharge":
        return "后台充值";
      case "order_payment_out":
        return "订单支付扣款";
      case "order_refund_in":
        return "订单退款退回";
      default:
        return "钱包流水";
    }
  }
  
  function walletTransactionDirectionLabel(value) {
    return String(value || "").trim().toLowerCase() === "out" ? "支出" : "收入";
  }
  
  function formatElapsedDuration(totalSeconds) {
    const safe = Math.max(0, Math.floor(totalSeconds || 0));
    const hours = Math.floor(safe / 3600);
    const minutes = Math.floor((safe % 3600) / 60);
    const seconds = safe % 60;
    if (hours > 0) {
      return `${hours.toString().padStart(2, "0")}:${minutes.toString().padStart(2, "0")}:${seconds.toString().padStart(2, "0")}`;
    }
    return `${minutes.toString().padStart(2, "0")}:${seconds.toString().padStart(2, "0")}`;
  }
  
  function parseTimeValue(value) {
    if (!value) return 0;
    const time = new Date(value).getTime();
    return Number.isNaN(time) ? 0 : time;
  }
  
  const memberCallDurationLabel = computed(() => {
    if (!memberVideoIntent.value) return "";
  
    const session = currentSession.value;
    const waitingBase = memberWaitStartedAt.value;
    const connectingBase = memberConnectingStartedAt.value;
    const connectedBase = memberConnectedStartedAt.value;

    if (memberCallState.value === "connected" && connectedBase) {
      return `通话时间 ${formatElapsedDuration((memberNow.value - connectedBase) / 1000)}`;
    }

    if (["connecting", "reconnecting"].includes(memberCallState.value) && connectingBase) {
      return `正在接通中 ${formatElapsedDuration((memberNow.value - connectingBase) / 1000)}`;
    }

    if ((session?.status === "queued" || memberCallState.value === "waiting_accept") && waitingBase) {
      return `等待接线中 ${formatElapsedDuration((memberNow.value - waitingBase) / 1000)}`;
    }
  
    if (session?.callDurationSeconds) {
      return `通话时间 ${formatElapsedDuration(session.callDurationSeconds)}`;
    }
  
    return "";
  });
  
  function callStatusLabel() {
    return (
      {
        idle: "待发起视频",
        waiting_accept: "等待接线中",
        connecting: "正在建立连接",
        connected: "通话中",
        reconnecting: "重连中",
        ended: "接诊已结束",
        failed: "连接失败"
      }[memberCallState.value] || "暂无状态"
    );
  }
  
  function shouldShowVideoLaunch() {
    return memberHomeConfig.value.liveVideoEnabled && !memberVideoIntent.value;
  }
  
  function shouldShowVideoHangup() {
    if (!memberVideoIntent.value || !isLiveVideoSession.value) return false;
    if (!currentSession.value?.id) return false;
    return ["waiting_accept", "connecting", "connected", "reconnecting"].includes(memberCallState.value)
      || ["queued", "active"].includes(currentSession.value?.status || "");
  }
  
  function switchBottomTab(tab) {
    const target = bottomNavItems.find((item) => item.key === tab && item.enabled);
    if (!target?.route) {
      return;
    }
    navigate(target.route);
  }

  async function selectMallLine(line) {
    mallFilters.line = line || "";
    mallPagination.value = { ...mallPagination.value, page: 1 };
    await loadMallProducts(1);
  }

  async function selectMallSort(sort) {
    mallFilters.sort = sort || "";
    mallPagination.value = { ...mallPagination.value, page: 1 };
    await loadMallProducts(1);
  }

  async function submitMallSearch() {
    mallPagination.value = { ...mallPagination.value, page: 1 };
    await loadMallProducts(1);
  }

  function resetMallFilters() {
    mallFilters.line = "";
    mallFilters.query = "";
    mallFilters.sort = "";
    mallPagination.value = { ...mallPagination.value, page: 1 };
  }
  
  function canEnterCurrentVideoSession() {
    return currentSession.value?.serviceMode === "live_video" && ["queued", "active"].includes(currentSession.value?.status || "");
  }
  
  function fileExtensionFromMime(mimeType, fallback = "webm") {
    const mime = String(mimeType || "").toLowerCase();
    if (mime.includes("mp4")) return "mp4";
    if (mime.includes("ogg")) return "ogg";
    if (mime.includes("webm")) return "webm";
    if (mime.includes("mpeg")) return "mp3";
    return fallback;
  }
  
  function createMemberRecorder(stream) {
    const preferredTypes = ["video/webm;codecs=vp8,opus", "video/webm", ""];
    for (const mimeType of preferredTypes) {
      if (!mimeType || typeof MediaRecorder.isTypeSupported !== "function" || MediaRecorder.isTypeSupported(mimeType)) {
        return mimeType ? new MediaRecorder(stream, { mimeType }) : new MediaRecorder(stream);
      }
    }
    return new MediaRecorder(stream);
  }
  
  async function getRtcConfig() {
    if (rtcConfig.value) return rtcConfig.value;
    const result = await api("/api/realtime/rtc-config");
    rtcConfig.value = result;
    return result;
  }

  function buildMemberRtcPeerConfig(config = {}) {
    const iceCandidatePoolSize = Number(config.iceCandidatePoolSize ?? config.IceCandidatePoolSize ?? 4);
    return {
      iceServers: config.iceServers || config.IceServers || [],
      iceCandidatePoolSize: Number.isFinite(iceCandidatePoolSize) ? Math.max(0, Math.min(10, iceCandidatePoolSize)) : 4,
      iceTransportPolicy: "all"
    };
  }

  function markMemberRtcStage(stage) {
    const now = typeof performance !== "undefined" ? performance.now() : Date.now();
    if (!memberRtcStageStartedAt.value || stage === "active") {
      memberRtcStageStartedAt.value = now;
    }
    const elapsed = Math.round(now - memberRtcStageStartedAt.value);
    console.info(`[member rtc] ${stage} +${elapsed}ms`);
  }
  
  async function prewarmMemberRtcResources() {
    await Promise.allSettled([getRtcConfig(), ensureMemberMedia()]);
  }
  
  function parseSignalEnvelope(payload) {
    const message = payload?.message || payload?.Message || null;
    if (!message) return null;
    return {
      sessionId: payload?.sessionId || payload?.SessionId || message.sessionId || message.SessionId || "",
      type: message.type || message.Type || "",
      fromRole: message.fromRole || message.FromRole || "",
      payload: message.payload || message.Payload || {}
    };
  }
  
  function attachMemberLocalPreview() {
    if (memberLocalVideoRef.value) {
      memberLocalVideoRef.value.srcObject = memberLocalStream.value;
    }
  }
  
  function attachMemberRemoteAudio() {
    if (memberRemoteAudioRef.value) {
      memberRemoteAudioRef.value.srcObject = memberRemoteAudioStream.value;
    }
  }
  
  async function uploadRecordingAsset(sessionId, blob) {
    if (!sessionId || !blob || !blob.size) return;
    const extension = fileExtensionFromMime(blob.type, "webm");
  
    try {
      const uploadToken = await api("/api/storage/qiniu/upload-token", {
        method: "POST",
        body: JSON.stringify({ sessionId, type: "recording", extension })
      });
  
      const form = new FormData();
      form.append("key", uploadToken.key || uploadToken.Key);
      form.append("token", uploadToken.token || uploadToken.Token);
      form.append("file", blob, `recording-${Date.now()}.${extension}`);
  
      const uploadResponse = await fetch(uploadToken.uploadHost || uploadToken.UploadHost, {
        method: "POST",
        body: form
      });
  
      if (!uploadResponse.ok) {
        throw new Error("浏览器不支持当前录音能力，请更换设备或浏览器后再试。");
      }
  
      await api(`/api/sessions/${sessionId}/assets/external`, {
        method: "POST",
        body: JSON.stringify({
          type: "recording",
          storageUrl: uploadToken.publicUrl || uploadToken.PublicUrl,
          operatorId: activeMemberId()
        })
      });
    } catch {
      const dataUrl = await blobToDataUrl(blob);
      await api(`/api/sessions/${sessionId}/assets`, {
        method: "POST",
        body: JSON.stringify({
          type: "recording",
          dataUrl,
          operatorId: activeMemberId()
        })
      });
    }
  }
  
  function stopMemberRecording(sessionId) {
    const recorder = memberRecorder.value;
    if (!recorder || recorder.state === "inactive") return Promise.resolve();
  
    return new Promise((resolve) => {
      recorder.onstop = async () => {
        const blob = new Blob(memberRecordedChunks.value, { type: recorder.mimeType || "video/webm" });
        memberRecorder.value = null;
        memberRecordedChunks.value = [];
        if (blob.size > 0 && sessionId) {
          try {
            await uploadRecordingAsset(sessionId, blob);
          } catch (error) {
            setFeedback(error.message || "录音初始化失败，请稍后重试");
          }
        }
        resolve();
      };
      recorder.stop();
    });
  }
  
  function startMemberRecording(sessionId) {
    if (!sessionId || memberRecorder.value || !memberLocalStream.value) return;
  
    const composedStream = new MediaStream();
    memberLocalStream.value.getVideoTracks().forEach((track) => composedStream.addTrack(track));
    memberRemoteAudioStream.value?.getAudioTracks().forEach((track) => composedStream.addTrack(track));
    memberLocalStream.value.getAudioTracks().forEach((track) => {
      if (!composedStream.getAudioTracks().length) composedStream.addTrack(track);
    });
  
    if (!composedStream.getTracks().length) return;
  
    const recorder = createMemberRecorder(composedStream);
    memberRecordedChunks.value = [];
    recorder.ondataavailable = (event) => {
      if (event.data && event.data.size > 0) {
        memberRecordedChunks.value.push(event.data);
      }
    };
    recorder.start(1000);
    memberRecorder.value = recorder;
  }
  
  async function ensureMemberMedia() {
    if (memberLocalStream.value) {
      attachMemberLocalPreview();
      return memberLocalStream.value;
    }
  
    try {
      const stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: "user" },
        audio: true
      });
      memberMicPermissionDenied.value = false;
      memberCameraPermissionDenied.value = false;
      memberLocalStream.value = stream;
      attachMemberLocalPreview();
      return stream;
    } catch (error) {
      const message = String(error?.message || "");
      if (message.includes("Permission")) {
        memberMicPermissionDenied.value = true;
        memberCameraPermissionDenied.value = true;
      }
      memberCallState.value = "failed";
      setFeedback("请先允许浏览器使用摄像头和麦克风");
      throw error;
    }
  }
  
  function resetMemberRemoteAudio() {
    if (memberRemoteAudioRef.value) {
      memberRemoteAudioRef.value.srcObject = null;
    }
    memberRemoteAudioStream.value = null;
  }
  
  async function sendMemberSignal(type, payload = {}, toRole = "consultant") {
    const sessionId = currentSession.value?.id;
    if (!sessionId) return;
  
    const request = { fromRole: "member", toRole, type, payload };
  
    if (isRealtimeConnected(realtimeConnection.value)) {
      await realtimeConnection.value.invoke("SendSignal", sessionId, request);
      return;
    }
  
    await api(`/api/sessions/${sessionId}/signaling`, {
      method: "POST",
      body: JSON.stringify(request)
    });
  }
  
  async function cleanupMemberPeer({ sessionId = currentSession.value?.id || "", stopLocal = false } = {}) {
    clearMemberNegotiationTimeout();
    clearMemberReadyFallback();
    memberPendingIceCandidates.value = [];
    memberFirstIceCandidateLogged.value = false;
    const peer = memberPeerConnection.value;
    memberPeerConnection.value = null;
    if (peer) {
      peer.onicecandidate = null;
      peer.ontrack = null;
      peer.onconnectionstatechange = null;
      peer.oniceconnectionstatechange = null;
      peer.close();
    }
  
    await stopMemberRecording(sessionId);
    resetMemberRemoteAudio();
  
    if (stopLocal && memberLocalStream.value) {
      memberLocalStream.value.getTracks().forEach((track) => track.stop());
      memberLocalStream.value = null;
      if (memberLocalVideoRef.value) {
        memberLocalVideoRef.value.srcObject = null;
      }
    }
  }
  
  async function ensureMemberPeerConnection(sessionId) {
    if (memberPeerConnection.value) return memberPeerConnection.value;
  
    const config = await getRtcConfig();
    const peer = new RTCPeerConnection(buildMemberRtcPeerConfig(config));
    const localStream = await ensureMemberMedia();
  
    localStream.getTracks().forEach((track) => peer.addTrack(track, localStream));
  
    peer.onicecandidate = async (event) => {
      if (!event.candidate) return;
      if (!memberFirstIceCandidateLogged.value) {
        memberFirstIceCandidateLogged.value = true;
        markMemberRtcStage("first-candidate");
      }
      await sendMemberSignal("webrtc-ice-candidate", { candidate: event.candidate });
    };
  
    peer.ontrack = (event) => {
      if (!memberRemoteAudioStream.value) {
        memberRemoteAudioStream.value = new MediaStream();
      }
      event.streams.forEach((stream) => {
        stream.getAudioTracks().forEach((track) => {
          if (!memberRemoteAudioStream.value.getAudioTracks().some((item) => item.id === track.id)) {
            memberRemoteAudioStream.value.addTrack(track);
          }
        });
      });
      attachMemberRemoteAudio();
      startMemberRecording(sessionId);
    };
  
    peer.onconnectionstatechange = () => {
      if (peer.connectionState === "connected") {
        clearMemberNegotiationTimeout();
        clearMemberReadyFallback();
        markMemberRtcStage("connected");
        if (!memberConnectedStartedAt.value) {
          memberConnectedStartedAt.value = Date.now();
        }
        memberWaitStartedAt.value = 0;
        memberConnectingStartedAt.value = 0;
        memberCallState.value = "connected";
        startMemberRecording(sessionId);
        void sendMemberSignal("webrtc-state", { state: "connected" }).catch(() => {});
      } else if (peer.connectionState === "failed") {
        clearMemberNegotiationTimeout();
        memberCallState.value = "failed";
        void sendMemberSignal("webrtc-state", { state: "failed" }).catch(() => {});
      } else if (peer.connectionState === "disconnected") {
        memberCallState.value = "reconnecting";
        void sendMemberSignal("webrtc-state", { state: "reconnecting" }).catch(() => {});
      } else if (peer.connectionState === "closed") {
        clearMemberNegotiationTimeout();
        memberCallState.value = "ended";
      }
    };
  
    memberPeerConnection.value = peer;
    return peer;
  }

  async function flushMemberPendingIceCandidates() {
    const peer = memberPeerConnection.value;
    if (!peer || !peer.remoteDescription) return;
    const candidates = memberPendingIceCandidates.value.splice(0);
    for (const candidate of candidates) {
      try {
        await peer.addIceCandidate(candidate);
      } catch {
        // Candidate may belong to an old negotiation; ignore stale entries.
      }
    }
  }

  async function addMemberIceCandidate(candidate) {
    const peer = memberPeerConnection.value;
    if (!peer || !peer.remoteDescription) {
      memberPendingIceCandidates.value.push(candidate);
      return;
    }
    try {
      await peer.addIceCandidate(candidate);
    } catch {
      memberPendingIceCandidates.value.push(candidate);
    }
  }
  
  async function beginMemberNegotiation({ forceRestart = true } = {}) {
    const sessionId = currentSession.value?.id;
    if (!sessionId || !isLiveVideoSession.value || currentSession.value?.status !== "active") return;
    if (memberNegotiationInFlight.value) return;
    if (!forceRestart && memberPeerConnection.value?.localDescription?.type === "offer") return;

    memberNegotiationInFlight.value = true;
    try {
      memberCallState.value = "connecting";
      if (forceRestart) {
        await cleanupMemberPeer({ sessionId, stopLocal: false });
      }
      const peer = await ensureMemberPeerConnection(sessionId);
      const offer = await peer.createOffer({ offerToReceiveAudio: true, offerToReceiveVideo: false });
      await peer.setLocalDescription(offer);
      markMemberRtcStage("offer");
      scheduleMemberNegotiationTimeout(sessionId);
      await sendMemberSignal("webrtc-offer", { sdp: offer.sdp });
    } finally {
      memberNegotiationInFlight.value = false;
    }
  }

  async function prepareMemberActiveConnection(reason = "active") {
    const session = currentSession.value;
    if (!session || session.serviceMode !== "live_video" || session.status !== "active" || !memberVideoIntent.value) return;
    markMemberRtcStage(reason);
    memberCallState.value = "connecting";
    if (!memberConnectingStartedAt.value) {
      memberConnectingStartedAt.value = Date.now();
    }

    try {
      await syncRealtimeSessionGroup();
    } catch (error) {
      console.warn(`member ${reason} session join failed`, error);
    }

    try {
      await prewarmMemberRtcResources();
      scheduleMemberReadyFallback(reason);
    } catch (error) {
      console.warn(`member ${reason} prepare failed`, error);
      memberCallState.value = "failed";
      memberConnectingStartedAt.value = 0;
      setFeedback(error?.message || "视频连接失败，请检查摄像头和麦克风权限");
    }
  }

  async function startMemberNegotiationSafely({ forceRestart = true, reason = "active" } = {}) {
    const session = currentSession.value;
    if (!session || session.serviceMode !== "live_video" || session.status !== "active" || !memberVideoIntent.value) return;

    try {
      await syncRealtimeSessionGroup();
    } catch (error) {
      console.warn(`member ${reason} session join failed`, error);
    }

    try {
      await prewarmMemberRtcResources();
      await beginMemberNegotiation({ forceRestart });
    } catch (error) {
      console.warn(`member ${reason} negotiation failed`, error);
      memberCallState.value = "failed";
      memberConnectingStartedAt.value = 0;
      setFeedback(error?.message || "视频连接失败，请检查摄像头和麦克风权限");
    }
  }
  
  async function handleMemberSignal(payload) {
    const signal = parseSignalEnvelope(payload);
    if (!signal || signal.sessionId !== joinedSessionId.value || !isLiveVideoSession.value) return;
    if (signal.type !== "webrtc-hangup" && !memberVideoIntent.value) return;
  
    if (signal.type === "webrtc-ready") {
      clearMemberReadyFallback();
      markMemberRtcStage("ready");
      const hasLocalOffer = memberPeerConnection.value?.localDescription?.type === "offer";
      await startMemberNegotiationSafely({ forceRestart: !hasLocalOffer, reason: "webrtc-ready" });
      return;
    }
  
    if (signal.type === "webrtc-answer") {
      const peer = memberPeerConnection.value;
      if (!peer || !signal.payload?.sdp) return;
      await peer.setRemoteDescription({ type: "answer", sdp: signal.payload.sdp });
      markMemberRtcStage("answer");
      await flushMemberPendingIceCandidates();
      return;
    }

    if (signal.type === "webrtc-ice-candidate") {
      if (!signal.payload?.candidate) return;
      await addMemberIceCandidate(signal.payload.candidate);
      return;
    }
  
    if (signal.type === "webrtc-hangup") {
      resetMemberNegotiationState();
      memberWaitStartedAt.value = 0;
      memberConnectingStartedAt.value = 0;
      memberConnectedStartedAt.value = 0;
      memberCallState.value = "ended";
      await cleanupMemberPeer({ sessionId: signal.sessionId, stopLocal: true });
    }
  }
  
  async function enterVideoCall() {
    if (!member.value) {
      setFeedback("请先登录会员账号");
      navigate("/login");
      return;
    }
  
    memberVideoIntent.value = true;
    const session = currentSession.value;
    if (!session || session.serviceMode !== "live_video") {
      memberCallState.value = "idle";
      return;
    }
  
    if (session.status === "queued") {
      persistMemberVideoRestoreState(session);
      if (!memberWaitStartedAt.value) {
        memberWaitStartedAt.value = Date.now();
      }
      memberConnectedStartedAt.value = 0;
      memberConnectingStartedAt.value = 0;
      memberCallState.value = "waiting_accept";
      try {
        await prewarmMemberRtcResources();
      } catch {}
      return;
    }
  
    if (session.status === "active") {
      persistMemberVideoRestoreState(session);
      memberWaitStartedAt.value = 0;
      if (!memberConnectingStartedAt.value) {
        memberConnectingStartedAt.value = Date.now();
      }
      memberConnectedStartedAt.value = 0;
      memberCallState.value = "connecting";
      await prepareMemberActiveConnection("enter video");
    }
  }
  
  async function launchVideoFlow() {
    if (!memberHomeConfig.value.liveVideoEnabled) {
      setFeedback("视频接诊暂未开启，请选择在线咨询。");
      navigate("/online-chat");
      return;
    }

    if (canEnterCurrentVideoSession()) {
      await enterVideoCall();
      return;
    }
  
    await requestVideoSession();
  }
  
  async function hangupCurrentVideoSession() {
    const sessionId = currentSession.value?.id;
    const memberId = activeMemberId();
    if (!sessionId || !memberId) {
      return;
    }
  
    busy.value = true;
    try {
      await sendMemberSignal("webrtc-hangup", { reason: "member_ended" }).catch(() => {});
      await api(`/api/sessions/${sessionId}/member-end`, {
        method: "POST",
        body: JSON.stringify({ memberId })
      });
      clearMemberNegotiationTimeout();
      resetMemberNegotiationState();
      stopMemberHeartbeat();
      memberVideoIntent.value = false;
      memberWaitStartedAt.value = 0;
      memberConnectingStartedAt.value = 0;
      memberConnectedStartedAt.value = 0;
      memberCallState.value = "ended";
      clearMemberVideoRestoreState();
      await cleanupMemberPeer({ sessionId, stopLocal: true });
      await refresh(false);
      setFeedback("已挂断当前视频会话。");
    } catch (error) {
      setFeedback(error.message || "挂断失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }

  async function loadBootstrap() {
    try {
      const result = await api("/api/bootstrap");
      categories.value = result.categories || result.Categories || [];
      serverHomeCategorySections.value = (result.homeCategorySections || result.HomeCategorySections || [])
        .map((section) => ({
          id: section.id || section.Id || "",
          key: section.code || section.Code || section.id || section.Id || "",
          code: section.code || section.Code || "",
          title: section.title || section.Title || "",
          subtitle: section.subtitle || section.Subtitle || "",
          moreLabel: section.moreLabel || section.MoreLabel || "查看更多",
          routeType: normalizeHomeRouteType(section.routeType || section.RouteType),
          sortOrder: Number(section.sortOrder || section.SortOrder || 0),
          items: (section.items || section.Items || []).map((category) => ({
            id: category.id || category.Id || "",
            name: category.name || category.Name || "",
            description: category.description || category.Description || "",
            logoImageUrl: resolveLogoImageUrl(category.logoImageUrl || category.LogoImageUrl || ""),
            summary: (category.description || category.Description || "").trim(),
            homeGroup: normalizeCategoryHomeGroup(category.homeGroup || category.HomeGroup),
            homeSectionId: category.homeSectionId || category.HomeSectionId || "",
            sortOrder: Number(category.sortOrder || category.SortOrder || 0),
            children: (category.children || category.Children || [])
              .filter((child) => (child.active ?? child.Active) !== false)
              .sort((left, right) => Number(left.sortOrder || left.SortOrder || 0) - Number(right.sortOrder || right.SortOrder || 0))
              .map((child) => ({
                id: child.id || child.Id || "",
                name: child.name || child.Name || "",
                description: child.description || child.Description || "",
                logoImageUrl: resolveLogoImageUrl(child.logoImageUrl || child.LogoImageUrl || ""),
                sortOrder: Number(child.sortOrder || child.SortOrder || 0)
              }))
          })).filter((category) => category.id && category.name && category.children.length)
        }))
        .filter((section) => section.id && section.title && section.items.length)
        .sort((left, right) => left.sortOrder - right.sortOrder);
      membershipLevels.value = result.membershipLevels || result.MembershipLevels || [];
      searchHotKeywords.value = normalizeSearchHotKeywords(result.searchHotKeywords || result.SearchHotKeywords || []);
      const memberHome = result.memberHome || result.MemberHome || {};
      const consultationSettings = result.consultationSettings || result.ConsultationSettings || {};
      const paySettings = result.paymentSettings || result.PaymentSettings || {};
      const cycleSettings = result.treatmentCycleSettings || result.TreatmentCycleSettings || {};
      const bulkSettings = result.mallBulkDiscountSettings || result.MallBulkDiscountSettings || {};
      const addonGiftSettings = result.teaAddonGiftSettings || result.TeaAddonGiftSettings || {};
      memberHomeConfig.value = {
        hideUnpaidPlanAfterHours: Number(memberHome.hideUnpaidPlanAfterHours || memberHome.HideUnpaidPlanAfterHours || 24),
        backgroundImageUrl: resolveMemberHomeImageUrl(memberHome.backgroundImageUrl || memberHome.BackgroundImageUrl || "/assets/member-home-bg.svg"),
        brandLogoImageUrl: resolveLogoImageUrl(memberHome.brandLogoImageUrl || memberHome.BrandLogoImageUrl || ""),
        brandName: memberHome.brandName || memberHome.BrandName || "一方食养馆",
        brandDescription: memberHome.brandDescription || memberHome.BrandDescription || "一人一方 · 药膳食养会员制",
        liveVideoEnabled: consultationSettings.liveVideoEnabled ?? consultationSettings.LiveVideoEnabled ?? true
      };
      paymentSettings.value = {
        walletPaymentEnabled: paySettings.walletPaymentEnabled ?? paySettings.WalletPaymentEnabled ?? true
      };
      treatmentCycleSettings.value = normalizeTreatmentCycleSettings(cycleSettings);
      mallBulkDiscountSettings.value = normalizeMallBulkDiscountSettings(bulkSettings);
      teaAddonGiftSettings.value = normalizeTeaAddonGiftSettings(addonGiftSettings);
      if (!mallBulkDiscountSettings.value.options.some((item) => Number(item.packageSize) === Number(productPurchaseForm.packageSize))) {
        productPurchaseForm.packageSize = mallBulkDiscountSettings.value.options[0]?.packageSize || 1;
      }
      if (!treatmentCycleSettings.value.options.some((item) => item.days === selectedSearchCycleDays.value)) {
        selectedSearchCycleDays.value = treatmentCycleSettings.value.defaultDays;
      }
      if (!paymentSettings.value.walletPaymentEnabled) {
        walletPaymentSelected.value = false;
        productPurchaseForm.useWalletBalance = false;
      }
    } catch (error) {
      setFeedback(error.message || "刷新“四季养生”页失败，请稍后重试");
    }
  }

  async function loadHomeProducts() {
    homeProductsLoading.value = true;
    try {
      const result = await api("/api/member/home-products?limit=6");
      homeProducts.value = (result.products || result.Products || []).map(normalizeMemberProduct);
    } catch (error) {
      homeProducts.value = [];
    } finally {
      homeProductsLoading.value = false;
    }
  }

  async function loadMallProducts(page = mallPagination.value.page || 1) {
    mallProductsLoading.value = true;
    try {
      const params = new URLSearchParams({
        page: String(page || 1),
        pageSize: String(mallPagination.value.pageSize || 20),
        line: mallFilters.line,
        query: mallFilters.query.trim(),
        sort: mallFilters.sort
      });
      const result = await api(`/api/member/mall/products?${params.toString()}`);
      mallProducts.value = (result.products || result.Products || []).map(normalizeMemberProduct);
      const pagination = result.pagination || result.Pagination || {};
      mallPagination.value = {
        page: Number(pagination.page || pagination.Page || page || 1),
        pageSize: Number(pagination.pageSize || pagination.PageSize || mallPagination.value.pageSize || 20),
        totalCount: Number(pagination.totalCount || pagination.TotalCount || 0),
        totalPages: Number(pagination.totalPages || pagination.TotalPages || 0)
      };
    } catch (error) {
      mallProducts.value = [];
      setFeedback(error.message || "四季养生商品暂时无法加载");
    } finally {
      mallProductsLoading.value = false;
    }
  }

  async function loadWellnessClasses(primaryCategoryId = selectedWellnessPrimaryCategoryId.value, page = 1) {
    wellnessClassroomLoading.value = true;
    try {
      selectedWellnessPrimaryCategoryId.value = primaryCategoryId || "";
      const params = new URLSearchParams({
        page: String(page || 1),
        pageSize: "20"
      });
      if (selectedWellnessPrimaryCategoryId.value) {
        params.set("primaryCategoryId", selectedWellnessPrimaryCategoryId.value);
      }
      const result = await api(`/api/member/wellness-classes?${params.toString()}`);
      const pagination = result.pagination || result.Pagination || {};
      wellnessClassroomData.value = {
        categories: (result.categories || result.Categories || []).map(normalizeWellnessCategory),
        banners: (result.banners || result.Banners || []).map(normalizeWellnessClassArticle),
        featured: (result.featured || result.Featured || []).map(normalizeWellnessClassArticle),
        items: (result.items || result.Items || []).map(normalizeWellnessClassArticle),
        pagination: {
          page: Number(pagination.page || pagination.Page || page || 1),
          pageSize: Number(pagination.pageSize || pagination.PageSize || 20),
          totalCount: Number(pagination.totalCount || pagination.TotalCount || 0),
          totalPages: Number(pagination.totalPages || pagination.TotalPages || 0)
        }
      };
    } catch (error) {
      wellnessClassroomData.value = {
        categories: [],
        banners: [],
        featured: [],
        items: [],
        pagination: { page: 1, pageSize: 20, totalCount: 0, totalPages: 0 }
      };
      setFeedback(error.message || "养生课堂暂时无法加载");
    } finally {
      wellnessClassroomLoading.value = false;
    }
  }

  async function selectWellnessCategory(primaryCategoryId) {
    await loadWellnessClasses(primaryCategoryId || "", 1);
  }

  async function loadWellnessClassDetail(articleId) {
    if (!articleId) {
      wellnessClassDetail.value = null;
      return;
    }
    wellnessClassDetailLoading.value = true;
    try {
      const result = await api(`/api/member/wellness-classes/${encodeURIComponent(articleId)}`);
      wellnessClassDetail.value = {
        article: normalizeWellnessClassArticle(result.article || result.Article || {}),
        relatedSolutions: (result.relatedSolutions || result.RelatedSolutions || []).map(normalizeTeaSolution),
        recommendations: (result.recommendations || result.Recommendations || []).map(normalizeWellnessClassArticle)
      };
      api(`/api/member/wellness-classes/${encodeURIComponent(articleId)}/view`, { method: "POST" }).catch(() => {});
    } catch (error) {
      wellnessClassDetail.value = null;
      setFeedback(error.message || "课堂详情暂时无法加载");
    } finally {
      wellnessClassDetailLoading.value = false;
    }
  }
  
  async function loadProductDetail(productId, options = {}) {
    if (!productId) {
      selectedProductDetail.value = null;
      return;
    }
  
    selectedProductLoading.value = true;
    productOrderPayment.value = null;
    try {
      const previousProductId =
        selectedProductDetail.value?.product?.id ||
        selectedProductDetail.value?.Product?.Id ||
        selectedProductDetail.value?.detail?.id ||
        selectedProductDetail.value?.Detail?.Id ||
        "";
      const shouldResetPurchaseForm = String(previousProductId || "") !== String(productId || "");
      const solutionQuery = options.teaProduct && options.solutionId
        ? `?solutionId=${encodeURIComponent(options.solutionId)}`
        : "";
      const detailPath = options.teaProduct
        ? `/api/member/tea-products/${productId}${solutionQuery}`
        : `/api/member/products/${productId}`;
      const result = await api(detailPath);
      const detail = result.detail || result.Detail || {};
      const product = normalizeMemberProduct(result.product || result.Product || detail);
      const solution = result.solution || result.Solution || detail.solution || detail.Solution || null;
      selectedProductDetail.value = {
        product,
        detail: {
          ...detail,
          media: detail.media || detail.Media || [],
          extraSymptomNames: detail.extraSymptomNames || detail.ExtraSymptomNames || [],
          ingredients: detail.ingredients || detail.Ingredients || [],
          solution,
          extraSymptoms: detail.extraSymptoms || detail.ExtraSymptoms || result.extraSymptoms || result.ExtraSymptoms || [],
          addonProducts: detail.addonProducts || detail.AddonProducts || result.addonProducts || result.AddonProducts || [],
          relatedWellnessClasses: detail.relatedWellnessClasses || detail.RelatedWellnessClasses || result.relatedWellnessClasses || result.RelatedWellnessClasses || [],
          teaAddonGiftSettings: detail.teaAddonGiftSettings || detail.TeaAddonGiftSettings || result.teaAddonGiftSettings || result.TeaAddonGiftSettings || teaAddonGiftSettings.value
        }
      };
      if (shouldResetPurchaseForm) {
        productPurchaseForm.quantity = 1;
        productPurchaseForm.days = 0;
        productPurchaseForm.packageSize = mallBulkDiscountSettings.value.options[0]?.packageSize || 1;
        productPurchaseForm.useWalletBalance = false;
        selectedTeaAddonSymptomIds.value = [];
      } else if (!mallBulkDiscountSettings.value.options.some((item) => Number(item.packageSize) === Number(productPurchaseForm.packageSize))) {
        productPurchaseForm.packageSize = mallBulkDiscountSettings.value.options[0]?.packageSize || 1;
      }
    } catch (error) {
      selectedProductDetail.value = null;
      setFeedback(error.message || "产品详情加载失败，请稍后重试");
    } finally {
      selectedProductLoading.value = false;
    }
  }
  
  async function refresh(showPlanNotice = true) {
    if (!member.value) return;
  
    const result = await api(`/api/member/${activeMemberId()}/dashboard`);
    dashboard.value = result;
    memberDashboardLoaded.value = true;
    const latestMember = result.member || result.Member;
    if (latestMember) {
      member.value = latestMember;
      localStorage.setItem(storageKey, JSON.stringify(member.value));
    }
  
    if (!showPlanNotice) return;
  
    const pendingPlanSession = sessions.value.find((item) => (item.payment?.status || item.payment?.Status) === "pending");
    const currentPlan = pendingPlanSession?.plan || pendingPlanSession?.Plan;
    const planId = currentPlan?.id || currentPlan?.Id;
    if (!planId) return;
  
    const cacheKey = `${notifiedPlanKey}-${activeMemberId()}`;
    if (localStorage.getItem(cacheKey) !== planId) {
      localStorage.setItem(cacheKey, planId);
      setFeedback("当前订单状态已变化，请刷新页面后再试");
    }
  }
  
  async function restoreMemberVideoSession() {
    const restoreState = readMemberVideoRestoreState();
    if (!member.value || !restoreState) {
      clearMemberVideoRestoreState();
      return false;
    }
  
    if (String(restoreState.memberId || "") !== String(activeMemberId() || "")) {
      clearMemberVideoRestoreState();
      return false;
    }
  
    const targetSession = sessions.value.find((item) => {
      return item?.id === restoreState.sessionId && item?.serviceMode === "live_video";
    });
  
    if (!targetSession || !["queued", "active"].includes(targetSession.status)) {
      clearMemberVideoRestoreState();
      return false;
    }
  
    memberVideoIntent.value = true;
  
    if (targetSession.status === "queued") {
      if (!memberWaitStartedAt.value) {
        memberWaitStartedAt.value = Date.now();
      }
      memberConnectingStartedAt.value = 0;
      memberConnectedStartedAt.value = 0;
      memberCallState.value = "waiting_accept";
      try {
        await prewarmMemberRtcResources();
      } catch (error) {
        memberCallState.value = "failed";
        setFeedback(error?.message || "检测到当前会话仍在进行，请重新授权摄像头和麦克风以恢复连线。");
      }
      persistMemberVideoRestoreState(targetSession);
      return true;
    }
  
    memberCallState.value = "reconnecting";
    memberWaitStartedAt.value = 0;
    memberConnectedStartedAt.value = 0;
    if (!memberConnectingStartedAt.value) {
      memberConnectingStartedAt.value = Date.now();
    }
  
    await prepareMemberActiveConnection("restore video");
    if (memberCallState.value !== "failed") {
      persistMemberVideoRestoreState(targetSession);
    }
  
    return true;
  }
  
  async function refreshInviteCard() {
    if (!member.value) return;
    const result = await api(`/api/member/invite-card/${activeMemberId()}`);
    inviteCardData.value = {
      inviteCode: result.inviteCode || result.InviteCode || "",
      inviteRegisterUrl: result.inviteRegisterUrl || result.InviteRegisterUrl || ""
    };
  }
  
  async function refreshWallet() {
    if (!member.value) return;
    const result = await api(`/api/member/wallet/${activeMemberId()}`);
    walletData.value = {
      member: result.member || result.Member || null,
      summary: result.summary || result.Summary || {
        availableBalance: 0,
        totalInAmount: 0,
        totalOutAmount: 0
      },
      transferableSettlements: result.transferableSettlements || result.TransferableSettlements || [],
      recentTransactions: result.recentTransactions || result.RecentTransactions || []
    };
  }

  async function loadPlanPaymentDetails(sessionId = planPaymentSessionId.value) {
    if (!member.value || !sessionId) return null;
    const result = await api(`/api/member/plan-payment/${encodeURIComponent(sessionId)}?memberId=${encodeURIComponent(activeMemberId())}`);
    const bundle = result.bundle || result.Bundle || null;
    upsertDashboardSessionBundle(bundle);
    const walletSummary = result.walletSummary || result.WalletSummary || null;
    if (walletSummary) {
      walletData.value = {
        ...walletData.value,
        summary: {
          availableBalance: Number(walletSummary.availableBalance || walletSummary.AvailableBalance || 0),
          totalInAmount: Number(walletSummary.totalInAmount || walletSummary.TotalInAmount || 0),
          totalOutAmount: Number(walletSummary.totalOutAmount || walletSummary.TotalOutAmount || 0)
        }
      };
    }
    return normalizeSession(bundle);
  }
  
  async function refreshTherapyDiary(page = 1) {
    if (!member.value) return;
    therapyDiaryLoading.value = true;
    try {
      const params = new URLSearchParams({
        page: String(page),
        pageSize: String(therapyDiaryData.value.pagination.pageSize || 20)
      });
      if (therapyDiaryForm.sessionId) {
        params.set("sessionId", therapyDiaryForm.sessionId);
      }
  
      const result = await api(`/api/member/therapy-diary/${activeMemberId()}?${params.toString()}`);
      const sessions = result.sessions || result.Sessions || [];
      therapyDiaryData.value = {
        sessions,
        items: result.items || result.Items || [],
        pagination: result.pagination || result.Pagination || {
          page,
          pageSize: 20,
          totalCount: 0,
          totalPages: 0
        }
      };
  
      if (!therapyDiaryForm.sessionId && sessions.length) {
        therapyDiaryForm.sessionId = sessions[0].id || sessions[0].Id || "";
      }
    } catch (error) {
      setFeedback(error.message || "调理日记加载失败，请稍后重试");
    } finally {
      therapyDiaryLoading.value = false;
    }
  }
  
  function clearMemberNegotiationTimeout() {
    if (memberNegotiationTimeoutHandle.value) {
      window.clearTimeout(memberNegotiationTimeoutHandle.value);
      memberNegotiationTimeoutHandle.value = null;
    }
  }

  function clearMemberReadyFallback() {
    if (memberReadyFallbackHandle.value) {
      window.clearTimeout(memberReadyFallbackHandle.value);
      memberReadyFallbackHandle.value = null;
    }
  }
  
  function resetMemberNegotiationState() {
    clearMemberNegotiationTimeout();
    clearMemberReadyFallback();
    memberNegotiationRetryCount.value = 0;
    memberNegotiationInFlight.value = false;
    memberPendingIceCandidates.value = [];
    memberFirstIceCandidateLogged.value = false;
  }

  function scheduleMemberReadyFallback(reason = "active") {
    clearMemberReadyFallback();
    memberReadyFallbackHandle.value = window.setTimeout(async () => {
      memberReadyFallbackHandle.value = null;
      const session = currentSession.value;
      if (!memberVideoIntent.value || !session || session.status !== "active" || session.serviceMode !== "live_video") return;
      if (memberPeerConnection.value?.connectionState === "connected") return;
      if (memberPeerConnection.value?.localDescription?.type === "offer") return;
      await startMemberNegotiationSafely({ forceRestart: true, reason: `${reason} ready fallback` });
    }, MEMBER_READY_FALLBACK_MS);
  }
  
  function scheduleMemberNegotiationTimeout(sessionId) {
    clearMemberNegotiationTimeout();
    memberNegotiationTimeoutHandle.value = window.setTimeout(async () => {
      memberNegotiationTimeoutHandle.value = null;
      const session = currentSession.value;
      if (!memberVideoIntent.value || !session || session.id !== sessionId) return;
      if (memberPeerConnection.value?.connectionState === "connected") return;
  
      if (memberNegotiationRetryCount.value < 1 && session.status === "active") {
        memberNegotiationRetryCount.value += 1;
        memberCallState.value = "reconnecting";
        try {
          await beginMemberNegotiation({ forceRestart: true });
          return;
        } catch {
          memberCallState.value = "failed";
        }
      } else {
        memberCallState.value = "failed";
      }
  
      setFeedback("视频连接较慢，请检查当前网络后重试。");
    }, MEMBER_NEGOTIATION_TIMEOUT_MS);
  }
  
  async function refreshInvitePreview() {
    if (!registerInviteCode.value) {
      invitePreview.value = {
        valid: false,
        inviteCode: "",
        inviterName: "",
        inviteRegisterUrl: ""
      };
      return;
    }
  
    try {
      const result = await api(`/api/auth/invite-preview/${encodeURIComponent(registerInviteCode.value)}`);
      invitePreview.value = {
        valid: true,
        inviteCode: result.inviteCode || result.InviteCode || registerInviteCode.value,
        inviterName: result.inviterName || result.InviterName || "",
        inviteRegisterUrl: result.inviteRegisterUrl || result.InviteRegisterUrl || ""
      };
    } catch {
      invitePreview.value = {
        valid: false,
        inviteCode: registerInviteCode.value,
        inviterName: "",
        inviteRegisterUrl: ""
      };
    }
  }
  
  async function refreshInviteQrCode() {
    if (!inviteRegisterUrl.value) {
      inviteQrCodeDataUrl.value = "";
      return;
    }
  
    try {
      inviteQrCodeDataUrl.value = await QRCode.toDataURL(inviteRegisterUrl.value, {
        margin: 1,
        width: 280,
        color: {
          dark: "#4d2810",
          light: "#fffaf5"
        }
      });
    } catch {
      inviteQrCodeDataUrl.value = "";
    }
  }
  
  async function copyInviteLink() {
    if (!inviteRegisterUrl.value) {
      setFeedback("当前暂无健康邀请码链接");
      return;
    }
  
    try {
      await navigator.clipboard.writeText(inviteRegisterUrl.value);
      setFeedback("健康邀请码链接已复制");
    } catch {
      setFeedback("复制失败，请稍后重试");
    }
  }
  
  async function stopRealtime() {
    clearMemberNegotiationTimeout();
    if (realtimeConnection.value) {
      await realtimeConnection.value.stop();
      realtimeConnection.value = null;
    }
    joinedSessionId.value = "";
  }
  
  async function syncRealtimeSessionGroup() {
    const connection = realtimeConnection.value;
    if (!isRealtimeConnected(connection)) return;
  
    const nextSessionId = currentPath.value === "/online-chat"
      ? (onlineChatSession.value?.id || "")
      : (currentSession.value?.id || "");
    if (joinedSessionId.value && joinedSessionId.value !== nextSessionId) {
      await connection.invoke("LeaveSession", joinedSessionId.value);
      joinedSessionId.value = "";
    }
  
    if (nextSessionId && joinedSessionId.value !== nextSessionId) {
      await connection.invoke("JoinSession", nextSessionId);
      joinedSessionId.value = nextSessionId;
    }
  }
  
  async function startRealtime() {
    await stopRealtime();
    const memberId = activeMemberId();
    if (!memberId) return;
  
    const connection = createMemberRealtimeConnection({
      apiOrigin: apiOrigin(),
      memberId,
      onDashboardChanged: async () => {
        await refreshQuietly("dashboard refresh");
      },
      onSignalReceived: async (payload) => {
        const sessionId = payload?.sessionId || payload?.SessionId || payload?.message?.sessionId || payload?.Message?.SessionId || "";
        if (!payload || !sessionId || sessionId === joinedSessionId.value) {
          const signal = parseSignalEnvelope(payload);
          await handleMemberSignal(payload);
          if (signal?.type === "webrtc-hangup") {
            await refreshQuietly("signal hangup refresh");
          }
        }
      },
      onChatMessageReceived: async (payload) => {
        const sessionId = payload?.sessionId || payload?.SessionId || payload?.message?.sessionId || payload?.Message?.SessionId || "";
        if (sessionId && sessionId === onlineChatSession.value?.id) {
          upsertOnlineChatMessage(payload?.message || payload?.Message || payload);
          if (currentPath.value === "/online-chat") {
            await markOnlineChatRead();
          }
        }
      },
      onChatMessageRead: async (payload) => {
        const sessionId = payload?.sessionId || payload?.SessionId || "";
        if (sessionId && sessionId === onlineChatSession.value?.id) {
          onlineChatMessages.value = onlineChatMessages.value.map((item) => ({ ...item, status: "read" }));
        }
      },
      onReconnected: async () => {
        await refreshQuietly("reconnect refresh");
        await syncRealtimeSessionGroup();
        if (currentPath.value === "/online-chat") {
          await startOnlineChatPresence();
        }
        await restoreMemberVideoSession();
      }
    });
  
    await connection.start();
    await connection.invoke("JoinMember", memberId);
    realtimeConnection.value = connection;
    await syncRealtimeSessionGroup();
  }
  
  async function login() {
    if (!loginForm.phone || !loginForm.password) {
      setFeedback("请输入手机号和密码");
      return;
    }
  
    busy.value = true;
    try {
      const result = await api("/api/auth/login", {
        method: "POST",
        body: JSON.stringify({ role: "member", phone: loginForm.phone, password: loginForm.password })
      });
      member.value = result.user || result.User;
      localStorage.setItem(storageKey, JSON.stringify(member.value));
      setFeedback("登录成功");
      navigate(consumeRedirectPath());
      await refresh(false);
      if (currentPath.value === "/invite-code") {
        await refreshInviteCard();
      }
    } catch (error) {
      setFeedback(error.message || "登录失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function register() {
    if (!registerForm.name || !registerForm.phone || !registerForm.password) {
      setFeedback("请输入姓名、手机号和密码");
      return;
    }
  
    busy.value = true;
    try {
      const result = await api("/api/auth/register", {
        method: "POST",
        body: JSON.stringify({
          ...registerForm,
          birthday: "",
          inviteCode: registerInviteCode.value || ""
        })
      });
      member.value = result.member || result.Member;
      localStorage.setItem(storageKey, JSON.stringify(member.value));
      sessionStorage.removeItem(redirectPathKey);
      wechatBindStatus.value = "";
      wechatBindMessage.value = "";
      setFeedback("注册成功，请先绑定微信");
      navigate(`${wechatBindReturnPath}?from=register`);
      await refresh(false);
    } catch (error) {
      setFeedback(error.message || "注册失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function logout() {
    stopOnlineChatPresence();
    await stopRealtime();
    try {
      await fetch(apiUrl("/api/auth/logout"), { method: "POST" });
    } catch {
      // Local logout should still complete if the network is unavailable.
    }

    stopMemberHeartbeat();
    member.value = null;
    dashboard.value = null;
    memberDashboardLoaded.value = false;
    inviteCardData.value = { inviteCode: "", inviteRegisterUrl: "" };
    inviteQrCodeDataUrl.value = "";
    localStorage.removeItem(storageKey);
    sessionStorage.removeItem(redirectPathKey);
    clearMemberVideoRestoreState();
    setFeedback("已退出登录");
    navigate("/login");
  }
  
  async function applySession() {
    if (!memberHomeConfig.value.liveVideoEnabled) {
      setFeedback("视频接诊暂未开启，请选择在线咨询。");
      navigate("/online-chat");
      return;
    }

    if (!member.value) {
      setFeedback("请先登录会员账号");
      navigate("/login");
      return;
    }
  
    busy.value = true;
    try {
      await api("/api/sessions/apply", {
        method: "POST",
        body: JSON.stringify({ memberId: activeMemberId() })
      });
      memberCallState.value = "waiting_accept";
      setFeedback("已发起视频接诊申请，等待顾问接入。");
      await refresh(false);
    } catch (error) {
      setFeedback(error.message || "发起视频失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function requestVideoSession() {
    if (!memberHomeConfig.value.liveVideoEnabled) {
      setFeedback("视频接诊暂未开启，请选择在线咨询。");
      navigate("/online-chat");
      return;
    }

    if (!member.value) {
      setFeedback("请先登录会员账号");
      navigate("/login");
      return;
    }
  
    busy.value = true;
    try {
      memberVideoIntent.value = true;
      memberCallState.value = "waiting_accept";
      memberWaitStartedAt.value = Date.now();
      memberConnectingStartedAt.value = 0;
      memberConnectedStartedAt.value = 0;
      resetMemberNegotiationState();
      const applyPromise = api("/api/sessions/apply", {
        method: "POST",
        body: JSON.stringify({ memberId: activeMemberId() })
      });
      const prewarmPromise = prewarmMemberRtcResources().catch(() => {});
      const applyResult = await applyPromise;
      await prewarmPromise;
      const restoredSession =
        normalizeSession(applyResult?.session || applyResult?.Session || applyResult);
      persistMemberVideoRestoreState(restoredSession);
      if (dashboard.value?.sessions || dashboard.value?.Sessions) {
        const existing = dashboard.value.sessions || dashboard.value.Sessions;
        const nextSessions = [applyResult, ...existing.filter((item) => {
          const currentId = item?.session?.id || item?.Session?.Id || item?.id || item?.Id || "";
          const nextId = applyResult?.session?.id || applyResult?.Session?.Id || applyResult?.id || applyResult?.Id || "";
          return currentId !== nextId;
        })];
        if (dashboard.value.sessions) {
          dashboard.value = { ...dashboard.value, sessions: nextSessions };
        } else {
          dashboard.value = { ...dashboard.value, Sessions: nextSessions };
        }
      }
      await refresh(false);
      memberCallState.value = "waiting_accept";
      await syncRealtimeSessionGroup();
      setFeedback("已发起视频接诊申请，等待顾问接入。");
    } catch (error) {
    resetMemberNegotiationState();
    memberWaitStartedAt.value = 0;
    memberConnectingStartedAt.value = 0;
    memberConnectedStartedAt.value = 0;
      memberVideoIntent.value = false;
      setFeedback(error.message || "提交图视资料失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function pay() {
    const paymentSession = activePaymentSession.value;
    const paymentId = paymentSession?.payment?.id || paymentSession?.payment?.Id;
    if (!paymentId || !member.value) return;

    const returnPath = currentPath.value.startsWith("/plan-payment/") || currentPath.value.startsWith("/records/")
      ? currentPath.value
      : "/consultation";
  
    if (pendingPaymentExternalAmount.value > 0 && !hasWechatBinding.value) {
      startWechatBinding(returnPath);
      return;
    }
  
    busy.value = true;
    try {
      const result = await api(`/api/payments/${paymentId}/wechat-jsapi`, {
        method: "POST",
        body: JSON.stringify({
          memberId: activeMemberId(),
          useWalletBalance: walletPaymentEnabled.value && walletPaymentSelected.value,
          returnUrl: `${window.location.origin}${returnPath}`
        })
      });
  
      if (result.needWechatPay || result.NeedWechatPay) {
        await invokeWechatJsapiPay(result.jsapiPayParams || result.JsapiPayParams);
        setFeedback("微信支付已提交，正在同步订单状态");
        window.setTimeout(() => refresh(false), 1200);
      } else {
        setFeedback(walletPaymentEnabled.value && walletPaymentSelected.value ? "订单已完成支付，钱包已优先抵扣" : "订单已完成支付");
      }
  
      await Promise.all([refresh(false), refreshWallet()]);
      walletPaymentSelected.value = false;
      if (currentPath.value.startsWith("/records/")) {
        navigate(currentPath.value);
      } else {
        navigate(paymentSession?.serviceMode === "online_chat" ? "/online-chat" : "/records");
      }
    } catch (error) {
      setFeedback(error.message || "支付失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }

  async function persistMemberAddress(successMessage = "地址已保存") {
    if (!member.value) {
      setFeedback("请先登录会员账号");
      navigate("/login");
      return false;
    }
    if (!profileRegionForm.provinceCode || !profileRegionForm.cityCode) {
      setFeedback("请选择省份和城市");
      return false;
    }
    if (!profileRegionForm.addressDetail.trim()) {
      setFeedback("请填写详细地址");
      return false;
    }

    busy.value = true;
    try {
      const result = await api(`/api/member/${activeMemberId()}/region`, {
        method: "POST",
        body: JSON.stringify({
          provinceCode: profileRegionForm.provinceCode,
          cityCode: profileRegionForm.cityCode,
          districtCode: profileRegionForm.districtCode,
          addressDetail: profileRegionForm.addressDetail.trim()
        })
      });
      member.value = result.member || result.Member || member.value;
      localStorage.setItem(storageKey, JSON.stringify(member.value));
      setFeedback(successMessage);
      await refresh(false);
      return true;
    } catch (error) {
      setFeedback(error.message || "地址保存失败，请稍后重试");
      return false;
    } finally {
      busy.value = false;
    }
  }

  async function saveMemberAddress() {
    const saved = await persistMemberAddress();
    if (!saved) return;
    const returnPath = addressSettingsBackPath.value || sessionStorage.getItem(addressReturnPathKey) || "";
    sessionStorage.removeItem(addressReturnPathKey);
    addressSettingsBackPath.value = "/profile";
    navigate(returnPath && returnPath !== "/address-settings" ? returnPath : "/profile");
  }

  const saveProfileRegion = saveMemberAddress;

  function openCheckoutAddressEditor() {
    const checkoutPrefix = productDetailIsTea.value ? "/tea-product-checkout/" : "/product-checkout/";
    const solutionSuffix = productDetailIsTea.value && teaCurrentSolution.value?.id
      ? `?solutionId=${encodeURIComponent(teaCurrentSolution.value.id)}`
      : "";
    const returnPath = currentPath.value.startsWith("/product-checkout/") || currentPath.value.startsWith("/tea-product-checkout/")
      ? `${currentPath.value}${window.location.search || ""}`
      : `${checkoutPrefix}${productDetailCard.value?.id || productDetailCard.value?.Id || ""}${solutionSuffix}`;
    sessionStorage.setItem(addressReturnPathKey, returnPath);
    addressSettingsBackPath.value = returnPath;
    void syncProfileRegionFormFromMember(member.value);
    navigate("/address-settings");
  }

  function openProductCheckout() {
    const productId = productDetailCard.value?.id || productDetailCard.value?.Id || "";
    if (productDetailIsTea.value && !teaHasSolution.value) {
      setFeedback("请先选择调理方案");
      return;
    }
    const solutionSuffix = productDetailIsTea.value && teaCurrentSolution.value?.id
      ? `?solutionId=${encodeURIComponent(teaCurrentSolution.value.id)}`
      : "";
    const checkoutPath = productDetailIsTea.value ? `/tea-product-checkout/${productId}${solutionSuffix}` : `/product-checkout/${productId}`;
    if (!member.value) {
      rememberRedirectPath(productId ? checkoutPath : currentPath.value);
      navigate("/login");
      return;
    }
    if (!productId) {
      setFeedback("产品详情尚未加载完成");
      return;
    }
    navigate(checkoutPath);
  }

  async function openTeaAddressSheet() {
    await syncProfileRegionFormFromMember(member.value);
    teaAddressSheetVisible.value = true;
  }

  function closeTeaAddressSheet() {
    teaAddressSheetVisible.value = false;
  }

  async function payTeaSolutionFromDetail() {
    const productId = productDetailCard.value?.id || productDetailCard.value?.Id || "";
    if (!member.value) {
      rememberRedirectPath(`${currentPath.value}${window.location.search || ""}`);
      navigate("/login");
      return;
    }
    if (!productId) {
      setFeedback("产品详情尚未加载完成");
      return;
    }
    if (!teaHasSolution.value) {
      setFeedback("请先选择调理方案");
      return;
    }
    if (!memberShippingAddress.value.hasAddress) {
      await openTeaAddressSheet();
      return;
    }
    await submitProductOrder();
  }

  async function saveTeaAddressAndPay() {
    const saved = await persistMemberAddress("地址已保存，正在为您拉起支付");
    if (!saved) return;
    teaAddressSheetVisible.value = false;
    await submitProductOrder();
  }
  
  async function submitProductOrder() {
    const product = productDetailCard.value;
    const productId = product?.id || product?.Id;
    if (!productId || !member.value) return;
    if (productDetailIsTea.value && !teaHasSolution.value) {
      setFeedback("请先选择调理方案");
      return;
    }

    if (!memberShippingAddress.value.hasAddress) {
      setFeedback("请先添加收货人信息");
      openCheckoutAddressEditor();
      return;
    }
  
    if (productExternalPayAmount.value > 0 && !hasWechatBinding.value) {
      startWechatBinding(`${currentPath.value}${window.location.search || ""}`);
      return;
    }
  
    busy.value = true;
    try {
      const order = await api("/api/member/product-orders", {
        method: "POST",
        body: JSON.stringify({
          memberId: activeMemberId(),
          useWalletBalance: walletPaymentEnabled.value && productPurchaseForm.useWalletBalance,
          remark: productCheckoutForm.note,
          teaSolutionId: productDetailIsTea.value ? teaCurrentSolution.value?.id : null,
          items: productDetailIsTea.value
            ? teaOrderLineItems.value.map((item) => ({
                productId: item.id || item.Id,
                quantity: Math.max(1, Number(item.quantity || teaSolutionDays.value || 1)),
                days: null,
                packageSize: null
              }))
            : [
                {
                  productId,
                  quantity: productPurchaseQuantity.value,
                  days: null,
                  packageSize: productPackageSize.value
                }
              ]
        })
      });
  
      const payment = order.payment || order.Payment || {};
      productOrderPayment.value = payment;
      const paymentId = payment.id || payment.Id;
      if (!paymentId) {
        throw new Error("未生成支付单，请稍后重试");
      }
  
      const payResult = await api(`/api/payments/${paymentId}/wechat-jsapi`, {
        method: "POST",
        body: JSON.stringify({
          memberId: activeMemberId(),
          useWalletBalance: walletPaymentEnabled.value && productPurchaseForm.useWalletBalance,
          returnUrl: `${window.location.origin}${currentPath.value}${window.location.search || ""}`
        })
      });
  
      if (payResult.needWechatPay || payResult.NeedWechatPay) {
        await invokeWechatJsapiPay(payResult.jsapiPayParams || payResult.JsapiPayParams);
        setFeedback("微信支付已提交，正在同步订单状态");
        window.setTimeout(() => refresh(false), 1200);
      } else {
        setFeedback(walletPaymentEnabled.value && productPurchaseForm.useWalletBalance ? "订单已完成支付，零钱已优先抵扣" : "订单已完成支付");
      }
  
      await Promise.all([refresh(false), refreshWallet()]);
      productPurchaseForm.useWalletBalance = false;
      navigate("/records");
    } catch (error) {
      setFeedback(error.message || "购买失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  function startWechatBinding(returnPath = currentPath.value) {
    if (!member.value) {
      navigate("/login");
      return;
    }
  
    if (!isWechatBrowser.value) {
      wechatBindStatus.value = "not_wechat";
      wechatBindMessage.value = "请在微信内打开会员端后完成绑定。你也可以先跳过，后续在个人中心继续绑定。";
      setFeedback("请在微信内打开后绑定微信");
      return;
    }
  
    const targetPath = returnPath || currentPath.value || "/profile";
    const returnUrl = `${window.location.origin}${targetPath.startsWith("/") ? targetPath : `/${targetPath}`}`;
    window.location.href = apiUrl(`/api/wechat/oauth/authorize?memberId=${encodeURIComponent(activeMemberId())}&returnUrl=${encodeURIComponent(returnUrl)}`);
  }
  
  function skipWechatBinding() {
    wechatBindStatus.value = "";
    wechatBindMessage.value = "";
    navigate("/");
  }
  
  function revokePreviewUrl(url) {
    if (url && url.startsWith("blob:")) {
      URL.revokeObjectURL(url);
    }
  }

  function fileKind(file) {
    if (file.type.startsWith("image/")) return "image";
    if (file.type.startsWith("video/")) return "video";
    if (file.type.startsWith("audio/")) return "audio";
    return "";
  }

  function openDiaryFilePicker() {
    diaryFileInput.value?.click();
  }
  
  function onDiaryFilesSelected(event) {
    const files = Array.from(event.target.files || []);
    event.target.value = "";
    if (!files.length) return;
  
    const nextItems = files
      .map((file) => {
        const kind = fileKind(file);
        if (!kind) return null;
        return {
          id: `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
          kind,
          file,
          previewUrl: URL.createObjectURL(file),
          name: file.name
        };
      })
      .filter(Boolean);
  
    therapyDiaryForm.assets = [...therapyDiaryForm.assets, ...nextItems];
  }
  
  function removeDiaryAsset(assetId) {
    const target = therapyDiaryForm.assets.find((item) => item.id === assetId);
    if (target) {
      revokePreviewUrl(target.previewUrl);
    }
    therapyDiaryForm.assets = therapyDiaryForm.assets.filter((item) => item.id !== assetId);
  }
  
  function resetTherapyDiaryComposer({ keepSession = true } = {}) {
    therapyDiaryForm.assets.forEach((item) => revokePreviewUrl(item.previewUrl));
    therapyDiaryForm.assets = [];
    therapyDiaryForm.contentText = "";
    if (!keepSession) {
      therapyDiaryForm.sessionId = "";
    }
    if (diaryFileInput.value) {
      diaryFileInput.value.value = "";
    }
  }
  
  async function submitTherapyDiary() {
    if (!member.value) {
      navigate("/login");
      return;
    }
  
    if (!therapyDiaryForm.sessionId) {
      setFeedback("请先选择一次调理记录");
      return;
    }
  
    if (!therapyDiaryForm.contentText.trim() && !therapyDiaryForm.assets.length) {
      setFeedback("请填写文字，或上传图片、视频、语音");
      return;
    }
  
    busy.value = true;
    try {
      const attachments = [];
      for (const item of therapyDiaryForm.assets) {
        attachments.push({
          type: item.kind,
          dataUrl: await blobToDataUrl(item.file)
        });
      }
  
      await api("/api/member/therapy-diary", {
        method: "POST",
        body: JSON.stringify({
          memberId: activeMemberId(),
          sessionId: therapyDiaryForm.sessionId,
          contentText: therapyDiaryForm.contentText.trim(),
          attachments
        })
      });
  
      resetTherapyDiaryComposer();
      await refreshTherapyDiary(1);
      setFeedback("调理日记已发布");
    } catch (error) {
      setFeedback(error.message || "调理日记发布失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function submitTherapyDiaryComment(postId) {
    const contentText = String(therapyDiaryCommentDrafts.value[postId] || "").trim();
    if (!contentText) {
      setFeedback("请先填写回复内容");
      return;
    }
  
    busy.value = true;
    try {
      await api(`/api/member/therapy-diary/${postId}/comments`, {
        method: "POST",
        body: JSON.stringify({
          authorRole: "member",
          authorId: activeMemberId(),
          contentText
        })
      });
      therapyDiaryCommentDrafts.value = {
        ...therapyDiaryCommentDrafts.value,
        [postId]: ""
      };
      await refreshTherapyDiary(therapyDiaryData.value.pagination.page || 1);
    } catch (error) {
      setFeedback(error.message || "回复失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function deleteTherapyDiaryPost(postId) {
    if (!postId || busy.value) return;
    busy.value = true;
    try {
      await api(`/api/member/therapy-diary/${postId}?memberId=${encodeURIComponent(activeMemberId())}`, {
        method: "DELETE"
      });
      await refreshTherapyDiary(therapyDiaryData.value.pagination.page || 1);
      setFeedback("调理日记已删除");
    } catch (error) {
      setFeedback(error.message || "删除失败，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  function formatVoiceDuration(totalSeconds) {
    const minutes = Math.floor(totalSeconds / 60).toString().padStart(2, "0");
    const seconds = Math.floor(totalSeconds % 60).toString().padStart(2, "0");
    return `${minutes}:${seconds}`;
  }

  async function blobToDataUrl(blob) {
    return await new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(String(reader.result || ""));
        reader.onerror = () => reject(reader.error || new Error("语音文件读取失败，请稍后重试"));
      reader.readAsDataURL(blob);
    });
  }

  function normalizeChatAttachment(item = {}) {
    const storageUrl = item.storageUrl || item.StorageUrl || "";
    return {
      id: item.id || item.Id || "",
      type: item.type || item.Type || "",
      storageUrl,
      url: mediaUrl(storageUrl),
      thumbnailUrl: mediaUrl(item.thumbnailUrl || item.ThumbnailUrl || storageUrl),
      durationSeconds: Number(item.durationSeconds || item.DurationSeconds || 0),
      fileSizeBytes: Number(item.fileSizeBytes || item.FileSizeBytes || 0),
      sortOrder: Number(item.sortOrder || item.SortOrder || 0)
    };
  }
  
  function normalizeChatMessage(item = {}) {
    const message = item.message || item.Message || item;
    return {
      id: message.id || message.Id || "",
      seq: Number(message.seq || message.Seq || 0),
      sessionId: message.sessionId || message.SessionId || "",
      senderRole: message.senderRole || message.SenderRole || "",
      senderId: message.senderId || message.SenderId || "",
      messageType: message.messageType || message.MessageType || "text",
      textContent: message.textContent || message.TextContent || "",
      planId: message.planId || message.PlanId || "",
      paymentId: message.paymentId || message.PaymentId || "",
      status: message.status || message.Status || "sent",
      createdAt: message.createdAt || message.CreatedAt || "",
      readAt: message.readAt || message.ReadAt || "",
      attachments: (message.attachments || message.Attachments || []).map(normalizeChatAttachment)
    };
  }
  
  function upsertOnlineChatMessage(rawMessage) {
    const message = normalizeChatMessage(rawMessage);
    if (!message.id) return;
    const index = onlineChatMessages.value.findIndex((item) => item.id === message.id);
    if (index >= 0) {
      onlineChatMessages.value.splice(index, 1, message);
    } else {
      onlineChatMessages.value.push(message);
      onlineChatMessages.value.sort((left, right) => left.seq - right.seq);
    }
  }

  function planCardSession(message) {
    if (!message) return null;
    return sessions.value.find((item) =>
      item.id === message.sessionId ||
      (message.planId && (item.plan?.id || item.plan?.Id) === message.planId) ||
      (message.paymentId && (item.payment?.id || item.payment?.Id) === message.paymentId)
    ) || null;
  }

  function planCardRecord(message) {
    return buildRecordFromSession(planCardSession(message));
  }

  function planCardStatusLabel(message) {
    const record = planCardRecord(message);
    if (!record?.planItems?.length) return "方案已发送";
    return record.paymentStatus === "paid" ? "已支付" : "待支付";
  }

  function planCardActionLabel(message) {
    return planCardStatusLabel(message) === "已支付" ? "查看方案" : "去支付";
  }

  function openPlanPaymentFromChat(message) {
    const sessionId = message?.sessionId || planCardSession(message)?.id || "";
    if (!sessionId) {
      setFeedback("暂时无法打开方案，请刷新后重试");
      return;
    }
    navigate(`/plan-payment/${sessionId}`);
  }
  
  async function ensureOnlineChatSession({ requireOpen = false } = {}) {
    if (!member.value || !activeMemberId()) {
      setFeedback("请先登录会员账号");
      navigate("/login");
      return null;
    }
  
    if (!memberDashboardLoaded.value) {
      await refresh(false);
    }

    if (activeOnlineChatSession.value?.id) {
      return activeOnlineChatSession.value;
    }

    if (!requireOpen && onlineChatSession.value?.id) {
      return onlineChatSession.value;
    }
  
    const result = await api("/api/sessions/chat/apply", {
      method: "POST",
      body: JSON.stringify({ memberId: activeMemberId() })
    });
    const bundle = result.session || result.Session || result;
    if (dashboard.value?.sessions || dashboard.value?.Sessions) {
      const existing = dashboard.value.sessions || dashboard.value.Sessions;
      const normalized = normalizeSession(bundle);
      const nextSessions = [bundle, ...existing.filter((item) => normalizeSession(item).id !== normalized.id)];
      dashboard.value = dashboard.value.sessions
        ? { ...dashboard.value, sessions: nextSessions }
        : { ...dashboard.value, Sessions: nextSessions };
    }
    await refresh(false);
    await syncRealtimeSessionGroup();
    return activeOnlineChatSession.value || onlineChatSession.value || normalizeSession(bundle);
  }
  
  async function enterOnlineChat() {
    try {
      busy.value = true;
      await ensureOnlineChatSession();
      navigate("/online-chat");
      await loadOnlineChatMessages();
      setFeedback("已进入在线客服，可以先留言。");
    } catch (error) {
      setFeedback(error.message || "在线客服暂时无法进入，请稍后重试");
    } finally {
      busy.value = false;
    }
  }
  
  async function loadOnlineChatMessages(page = 1) {
    const session = await ensureOnlineChatSession();
    if (!session?.id) return;
    onlineChatLoading.value = true;
    try {
      const result = await api(`/api/member/${activeMemberId()}/online-chat/messages?page=${page}&pageSize=50`);
      onlineChatMessages.value = (result.items || result.Items || []).map(normalizeChatMessage);
      await markOnlineChatRead();
    } catch (error) {
      setFeedback(error.message || "聊天记录加载失败，请稍后重试");
    } finally {
      onlineChatLoading.value = false;
    }
  }
  
  async function markOnlineChatRead() {
    const session = onlineChatSession.value;
    const memberId = activeMemberId();
    if (!session?.id || !memberId) return;
    await api(`/api/sessions/${session.id}/chat/read`, {
      method: "POST",
      body: JSON.stringify({ readerRole: "member", readerId: memberId })
    }).catch(() => {});
  }

  async function touchOnlineChatPresence(session = onlineChatSession.value) {
    const sessionId = session?.id || session?.Id || "";
    const memberId = activeMemberId();
    if (!sessionId || !memberId) return;
    await api(`/api/sessions/${sessionId}/heartbeat`, {
      method: "POST",
      body: JSON.stringify({ memberId })
    }).catch(() => {});
  }

  async function markOnlineChatOffline(sessionId = onlineChatPresenceSessionId.value) {
    const memberId = activeMemberId();
    if (!sessionId || !memberId) return;
    await api(`/api/sessions/${sessionId}/chat/offline`, {
      method: "POST",
      body: JSON.stringify({ memberId })
    }).catch(() => {});
  }

  function markOnlineChatOfflineOnUnload() {
    const sessionId = onlineChatPresenceSessionId.value;
    const memberId = activeMemberId();
    if (!sessionId || !memberId) return;

    const payload = JSON.stringify({ memberId });
    const url = apiUrl(`/api/sessions/${sessionId}/chat/offline`);
    if (navigator.sendBeacon) {
      const body = new Blob([payload], { type: "application/json" });
      navigator.sendBeacon(url, body);
      return;
    }

    fetch(url, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: payload,
      keepalive: true
    }).catch(() => {});
  }

  function stopOnlineChatPresence({ notify = true } = {}) {
    if (onlineChatPresenceTimer.value) {
      window.clearInterval(onlineChatPresenceTimer.value);
      onlineChatPresenceTimer.value = null;
    }

    const sessionId = onlineChatPresenceSessionId.value;
    onlineChatPresenceSessionId.value = "";
    if (notify && sessionId) {
      void markOnlineChatOffline(sessionId);
    }
  }

  async function startOnlineChatPresence(session = onlineChatSession.value) {
    const sessionId = session?.id || session?.Id || "";
    if (!sessionId || !activeMemberId() || currentPath.value !== "/online-chat") {
      stopOnlineChatPresence();
      return;
    }

    if (onlineChatPresenceSessionId.value && onlineChatPresenceSessionId.value !== sessionId) {
      stopOnlineChatPresence();
    }

    onlineChatPresenceSessionId.value = sessionId;
    await touchOnlineChatPresence(session);
    if (!onlineChatPresenceTimer.value) {
      onlineChatPresenceTimer.value = window.setInterval(() => {
        void touchOnlineChatPresence({ id: onlineChatPresenceSessionId.value });
      }, ONLINE_CHAT_PRESENCE_HEARTBEAT_MS);
    }
  }
  
  async function sendOnlineChatTextContent(content, { clearComposer = false } = {}) {
    const normalizedContent = String(content || "").trim();
    if (!normalizedContent) return null;
    const session = await ensureOnlineChatSession({ requireOpen: true });
    if (!session?.id) return null;
    const result = await api(`/api/sessions/${session.id}/chat/messages`, {
      method: "POST",
      body: JSON.stringify({
        senderRole: "member",
        senderId: activeMemberId(),
        messageType: "text",
        textContent: normalizedContent,
        attachments: []
      })
    });
    if (clearComposer) {
      onlineChatText.value = "";
    }
    upsertOnlineChatMessage(result.message || result.Message);
    return result;
  }

  async function sendOnlineChatText() {
    const content = onlineChatText.value.trim();
    if (!content) return;
    onlineChatBusy.value = true;
    try {
      await sendOnlineChatTextContent(content, { clearComposer: true });
    } catch (error) {
      setFeedback(error.message || "消息发送失败，请稍后重试");
    } finally {
      onlineChatBusy.value = false;
    }
  }
  
  function chatMessageTypeFromFile(file) {
    const type = String(file?.type || "").toLowerCase();
    if (type.startsWith("image/")) return "image";
    if (type.startsWith("video/")) return "video";
    if (type.startsWith("audio/")) return "voice";
    return "";
  }
  
  function fileExtensionFromName(file, fallback) {
    const name = String(file?.name || "");
    const suffix = name.includes(".") ? name.split(".").pop() : "";
    return suffix || fileExtensionFromMime(file?.type, fallback);
  }
  
  async function uploadOnlineChatFile(sessionId, file, messageType) {
    const dataUrl = await blobToDataUrl(file);
    const assetResult = await api(`/api/sessions/${sessionId}/assets`, {
      method: "POST",
      body: JSON.stringify({
        type: `chat-${messageType}`,
        dataUrl,
        operatorId: activeMemberId()
      })
    });
    const asset = assetResult.mediaAsset || assetResult.MediaAsset || {};
    return {
      type: messageType,
      storageUrl: asset.storageUrl || asset.StorageUrl || "",
      thumbnailUrl: "",
      durationSeconds: messageType === "voice" ? onlineChatVoiceSeconds.value : null,
      fileSizeBytes: file.size || 0,
      sortOrder: 1
    };
  }
  
  async function sendOnlineChatFile(file, forcedType = "") {
    const session = await ensureOnlineChatSession({ requireOpen: true });
    const messageType = forcedType || chatMessageTypeFromFile(file);
    if (!session?.id || !file || !messageType) {
      setFeedback("请选择图片、小视频或语音文件");
      return;
    }
  
    onlineChatBusy.value = true;
    try {
      const attachment = await uploadOnlineChatFile(session.id, file, messageType);
      const result = await api(`/api/sessions/${session.id}/chat/messages`, {
        method: "POST",
        body: JSON.stringify({
          senderRole: "member",
          senderId: activeMemberId(),
          messageType,
          textContent: "",
          attachments: [attachment]
        })
      });
      upsertOnlineChatMessage(result.message || result.Message);
    } catch (error) {
      setFeedback(error.message || "媒体消息发送失败，请稍后重试");
    } finally {
      onlineChatBusy.value = false;
    }
  }
  
  async function onOnlineChatFilesSelected(event) {
    const files = Array.from(event.target.files || []);
    event.target.value = "";
    for (const file of files.slice(0, 3)) {
      await sendOnlineChatFile(file);
    }
  }
  
  function toggleOnlineChatInputMode() {
    onlineChatMode.value = onlineChatMode.value === "voice" ? "text" : "voice";
  }
  
  function stopOnlineChatVoiceTimer() {
    if (onlineChatVoiceTimer.value) {
      clearInterval(onlineChatVoiceTimer.value);
      onlineChatVoiceTimer.value = null;
    }
  }
  
  async function startOnlineChatVoice(event) {
    if (onlineChatVoiceState.value === "recording") return;
    onlineChatVoiceStartY.value = event?.touches?.[0]?.clientY || event?.clientY || 0;
    onlineChatVoiceCancelReady.value = false;
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      onlineChatVoiceStream.value = stream;
      onlineChatVoiceChunks.value = [];
      const recorder = new MediaRecorder(stream);
      onlineChatVoiceRecorder.value = recorder;
      onlineChatVoiceStartedAt.value = Date.now();
      onlineChatVoiceSeconds.value = 0;
      onlineChatVoiceState.value = "recording";
      onlineChatVoiceTimer.value = setInterval(() => {
        onlineChatVoiceSeconds.value = Math.max(1, Math.round((Date.now() - onlineChatVoiceStartedAt.value) / 1000));
      }, 300);
      recorder.ondataavailable = (recordEvent) => {
        if (recordEvent.data?.size) onlineChatVoiceChunks.value.push(recordEvent.data);
      };
      recorder.start();
    } catch {
      setFeedback("无法使用麦克风，请检查浏览器权限。");
      onlineChatVoiceState.value = "idle";
    }
  }
  
  function moveOnlineChatVoice(event) {
    if (onlineChatVoiceState.value !== "recording") return;
    const currentY = event?.touches?.[0]?.clientY || event?.clientY || onlineChatVoiceStartY.value;
    onlineChatVoiceCancelReady.value = onlineChatVoiceStartY.value - currentY > 60;
  }
  
  async function finishOnlineChatVoice() {
    const recorder = onlineChatVoiceRecorder.value;
    if (!recorder || recorder.state === "inactive") return;
    const shouldCancel = onlineChatVoiceCancelReady.value;
    onlineChatVoiceState.value = "idle";
    stopOnlineChatVoiceTimer();
  
    await new Promise((resolve) => {
      recorder.onstop = async () => {
        const blob = new Blob(onlineChatVoiceChunks.value, { type: recorder.mimeType || "audio/webm" });
        onlineChatVoiceRecorder.value = null;
        onlineChatVoiceChunks.value = [];
        onlineChatVoiceStream.value?.getTracks().forEach((track) => track.stop());
        onlineChatVoiceStream.value = null;
        if (!shouldCancel && blob.size > 0) {
          await sendOnlineChatFile(blob, "voice");
        }
        onlineChatVoiceCancelReady.value = false;
        resolve();
      };
      recorder.stop();
    });
  }
  
  watch(
    () => registerForm.provinceCode,
    async (provinceCode) => {
      registerForm.cityCode = "";
      registerForm.districtCode = "";
      regionOptions.registerDistricts = [];
      await loadRegionCities("register", provinceCode);
    }
  );

  watch(
    () => registerForm.cityCode,
    async (cityCode) => {
      registerForm.districtCode = "";
      await loadRegionDistricts("register", cityCode);
    }
  );

  watch(
    () => profileRegionForm.provinceCode,
    async (provinceCode) => {
      if (profileRegionHydrating.value) return;
      profileRegionForm.cityCode = "";
      profileRegionForm.districtCode = "";
      regionOptions.profileDistricts = [];
      await loadRegionCities("profile", provinceCode);
    }
  );

  watch(
    () => profileRegionForm.cityCode,
    async (cityCode) => {
      if (profileRegionHydrating.value) return;
      profileRegionForm.districtCode = "";
      await loadRegionDistricts("profile", cityCode);
    }
  );

  watch(
    () => member.value?.id || member.value?.Id,
    async () => {
      syncAccessiblePath(currentPath.value, true);
      if (member.value) {
        await refresh(false);
        if (currentPath.value === "/invite-code") {
          await refreshInviteCard();
          await refreshInviteQrCode();
        }
        await refreshWallet();
        await startRealtime();
        await restoreMemberVideoSession();
        if (currentPath.value === "/products" || currentPath.value === "/seasonal-health") {
          resetMallFilters();
          await loadMallProducts(1);
        }
      } else {
        stopOnlineChatPresence();
        stopMemberHeartbeat();
        memberDashboardLoaded.value = false;
        inviteCardData.value = { inviteCode: "", inviteRegisterUrl: "" };
        walletData.value = {
          member: null,
          summary: {
            availableBalance: 0,
            totalInAmount: 0,
            totalOutAmount: 0
          },
          transferableSettlements: [],
          recentTransactions: []
        };
        await stopRealtime();
        clearMemberVideoRestoreState();
      }
    }
  );
  
  watch(
    () => currentSession.value?.id || "",
    async () => {
      await syncRealtimeSessionGroup();
    }
  );

  watch(
    () => [currentPath.value, onlineChatSession.value?.id || ""].join("|"),
    async () => {
      await syncRealtimeSessionGroup();
      if (currentPath.value !== "/online-chat") {
        stopOnlineChatPresence();
        return;
      }

      if (!member.value || !activeMemberId()) {
        stopOnlineChatPresence();
        syncAccessiblePath("/online-chat", true);
        return;
      }

      if (!onlineChatSession.value?.id) {
        const session = await ensureOnlineChatSession();
        await startOnlineChatPresence(session);
        return;
      }

      if (onlineChatSession.value?.id) {
        await startOnlineChatPresence(onlineChatSession.value);
        await loadOnlineChatMessages();
      }
    }
  );
  
  watch(
    () => [currentSession.value?.id || "", currentSession.value?.status || "", currentSession.value?.serviceMode || ""].join("|"),
    async () => {
      const session = currentSession.value;
  
        if (member.value && !memberDashboardLoaded.value) {
          return;
        }
  
        if (!session || session.serviceMode !== "live_video") {
          memberVideoIntent.value = false;
          stopMemberHeartbeat();
          resetMemberNegotiationState();
          memberWaitStartedAt.value = 0;
          memberConnectingStartedAt.value = 0;
          memberConnectedStartedAt.value = 0;
          memberCallState.value = "idle";
        await cleanupMemberPeer({ stopLocal: true });
        return;
      }
  
        if (session.status === "queued") {
          memberCallState.value = memberVideoIntent.value ? "waiting_accept" : "idle";
          if (memberVideoIntent.value) {
            startMemberHeartbeat();
            if (!memberWaitStartedAt.value) {
              memberWaitStartedAt.value = Date.now();
            }
            memberConnectingStartedAt.value = 0;
            memberConnectedStartedAt.value = 0;
            try {
              await prewarmMemberRtcResources();
            } catch {}
          } else {
            stopMemberHeartbeat();
          }
          return;
      }
  
      if (session.status === "active") {
        stopMemberHeartbeat();
        if (!memberVideoIntent.value) {
          memberCallState.value = "idle";
          await cleanupMemberPeer({ sessionId: session.id, stopLocal: true });
          return;
        }
  
        memberWaitStartedAt.value = 0;
        memberConnectedStartedAt.value = 0;
        if (!memberConnectingStartedAt.value) {
          memberConnectingStartedAt.value = Date.now();
        }
          if (["idle", "waiting_accept", "ended"].includes(memberCallState.value)) {
            memberCallState.value = "connecting";
          }
          await prepareMemberActiveConnection("active session");
          return;
        }
  
        if (["completed", "plan_ready", "paid"].includes(session.status)) {
          memberVideoIntent.value = false;
          stopMemberHeartbeat();
          resetMemberNegotiationState();
          memberWaitStartedAt.value = 0;
          memberConnectingStartedAt.value = 0;
          memberConnectedStartedAt.value = 0;
          memberCallState.value = "ended";
        await cleanupMemberPeer({ sessionId: session.id, stopLocal: true });
      }
    },
    { immediate: true }
  );
  
  watch(
    inviteRegisterUrl,
    async () => {
      await refreshInviteQrCode();
    },
    { immediate: true }
  );
  
  watch(
    () => [activeMemberId(), currentSession.value?.id || "", currentSession.value?.status || "", currentSession.value?.serviceMode || "", memberVideoIntent.value ? "1" : "0"].join("|"),
    () => {
      if (member.value && !memberDashboardLoaded.value) {
        return;
      }
      const session = currentSession.value;
      if (!member.value || !session || session.serviceMode !== "live_video" || !memberVideoIntent.value || !["queued", "active"].includes(session.status)) {
        clearMemberVideoRestoreState();
        return;
      }
  
      persistMemberVideoRestoreState(session);
    },
    { immediate: true }
  );
  
  watch(
    () => activePaymentSession.value?.payment?.id || activePaymentSession.value?.payment?.Id || "",
    () => {
      walletPaymentSelected.value = false;
    }
  );
  
  watch(
    () => currentPath.value,
    async (path) => {
      if (path === "/invite-code" && member.value) {
        await refreshInviteCard();
        await refreshInviteQrCode();
      }
  
      if (["/profile", "/address-settings", "/wechat-bind"].includes(path) && member.value) {
        await refresh(false);
      }
      if (["/register", "/profile", "/address-settings"].includes(path)) {
        await loadRegionProvinces();
      }
      if (["/profile", "/address-settings"].includes(path) && member.value) {
        await syncProfileRegionFormFromMember(member.value);
      }
  
      if (path === "/profile" && member.value) {
        await refreshWallet();
      }
  
      if (path === "/wallet" && member.value) {
        await refreshWallet();
      }
  
      if (path === "/therapy-diary" || path === "/customer-feedbacks") {
        await refreshFeaturedDiary();
      }
  
      if (path === "/search" && member.value) {
        searchForm.query = readDiseaseSearchQuery();
        await performDiseaseSearch(1);
      }
  
      if (path === "/") {
        await loadHomeProducts();
      }

      if ((path === "/products" || path === "/seasonal-health") && member.value) {
        resetMallFilters();
        await loadMallProducts(1);
      }

      if (path.startsWith("/products/") && member.value) {
        await Promise.all([loadProductDetail(path.slice("/products/".length)), refreshWallet()]);
      }

      if (path.startsWith("/tea-products/") && member.value) {
        await Promise.all([loadProductDetail(path.slice("/tea-products/".length), { teaProduct: true, solutionId: readTeaSolutionIdFromSearch() }), refreshWallet()]);
      }

      if (path.startsWith("/product-checkout/") && member.value) {
        await Promise.all([
          loadProductDetail(path.slice("/product-checkout/".length)),
          refreshWallet(),
          syncProfileRegionFormFromMember(member.value)
        ]);
      }

      if (path.startsWith("/tea-product-checkout/") && member.value) {
        await Promise.all([
          loadProductDetail(path.slice("/tea-product-checkout/".length), { teaProduct: true, solutionId: readTeaSolutionIdFromSearch() }),
          refreshWallet(),
          syncProfileRegionFormFromMember(member.value)
        ]);
      }

      if (path.startsWith("/plan-payment/") && member.value) {
        await loadPlanPaymentDetails(path.slice("/plan-payment/".length));
      }
  
      if (path.startsWith("/search-result/") && member.value) {
        await hydrateSearchResultDetail();
      }

      if (path.startsWith("/customer-feedbacks/")) {
        await loadCustomerFeedbackDetail(customerFeedbackId.value);
      }
  
      if (path === "/invite-code" && member.value) {
        await refreshInviteCard();
        await refreshInviteQrCode();
      }
  
      if (path === "/register") {
        await refreshInvitePreview();
      }
    }
  );
  
  watch(
    () => searchForm.query,
    () => {
      if (currentPath.value !== "/search") return;
      if (searchDebounceHandle.value) {
        window.clearTimeout(searchDebounceHandle.value);
      }
      searchDebounceHandle.value = window.setTimeout(() => {
        void performDiseaseSearch(1, true);
      }, 260);
    }
  );
  const pageContext = {
    activeMemberId,
    addressSettingsBackPath,
    api,
    applySession,
    attachMemberLocalPreview,
    attachMemberRemoteAudio,
    beginMemberNegotiation,
    blobToDataUrl,
    bottomNavItems,
    buildRecordFromSession,
    buildSearchDetailFromCategories,
    busy,
    callStatusLabel,
    canEnterCurrentVideoSession,
    categories,
    cleanupMemberPeer,
    clearMemberNegotiationTimeout,
    clearMemberVideoRestoreState,
    consumeRedirectPath,
    copyInviteLink,
    createMemberRecorder,
    currentBottomTab,
    currentPath,
    customerFeedbackId,
    customerFeedbackLoading,
    featuredDiaryData,
    featuredDiaryLoading,
    currentRecord,
    currentSession,
    dashboard,
    deleteTherapyDiaryPost,
    diaryAttachmentTypeLabel,
    diaryFileInput,
    ensureMemberMedia,
    ensureMemberPeerConnection,
    enterVideoCall,
    feedback,
    fileExtensionFromMime,
    fileKind,
    formatCurrency,
    formatDiarySessionLabel,
    formatElapsedDuration,
    formatRecordDate,
    formatVoiceDuration,
    getRtcConfig,
    handleMemberSignal,
    handlePopState,
    hangupCurrentVideoSession,
    hasPromotionIdentity,
    hasWechatBinding,
    hiddenUnpaidRecordThresholdMs,
    historyRecordCount,
    historyRecords,
    historyRecordTotalDays,
    homeCategorySections,
    homeCommonDiseaseSection,
    homeProducts,
    homeProductsLoading,
    homeQuickEntries,
    homeVisceraSection,
    hydrateSearchResultDetail,
    enterOnlineChat,
    inviteCode,
    invitePreview,
    inviteQrCodeDataUrl,
    inviteRegisterUrl,
    invokeWechatJsapiPay,
    isExpiredUnpaidRecord,
    isLiveVideoSession,
    isWechatBrowser,
    joinedSessionId,
    latestPromotionApplication,
    launchVideoFlow,
    loadBootstrap,
    loadCustomerFeedbackDetail,
    loadHomeProducts,
    loadMallProducts,
    loadWellnessClasses,
    loadWellnessClassDetail,
    resetMallFilters,
    loadPlanPaymentDetails,
    loadProductDetail,
    login,
    loginForm,
    logout,
    mediaUrl,
    member,
    MEMBER_NEGOTIATION_TIMEOUT_MS,
    MEMBER_WAITING_HEARTBEAT_MS,
    memberCallDurationLabel,
    memberCallState,
    memberCameraPermissionDenied,
    memberConnectingStartedAt,
    memberConnectedStartedAt,
    memberDashboardLoaded,
    memberHeartbeatHandle,
    memberHeartbeatInFlight,
    memberHomeConfig,
    mallFilters,
    mallLineOptions,
    mallPagination,
    mallProducts,
    mallProductsLoading,
    mallBulkDiscountOptions,
    mallBulkDiscountSettings,
    teaAddonGiftSettings,
    teaAddressSheetVisible,
    memberShippingAddress,
    paymentSettings,
    memberLocalStream,
    memberLocalVideoRef,
    memberMicPermissionDenied,
    memberNegotiationRetryCount,
    memberNegotiationTimeoutHandle,
    memberNow,
    memberNowTimerHandle,
    memberPeerConnection,
    memberRecordedChunks,
    memberRecorder,
    memberRemoteAudioRef,
    memberRemoteAudioStream,
    memberVideoIntent,
    memberVideoRestoreKey,
    memberWaitStartedAt,
    memberWechatAvatarUrl,
    memberWechatNickname,
    memberWechatOpenId,
    navigate,
    navigateToSearch,
    nodulePolypCategories,
    normalizedHomeProducts,
    normalizedMallProducts,
    normalizeMemberProduct,
    normalizeWellnessClassArticle,
    normalizePath,
    normalizeSearchHotKeywords,
    normalizeSearchItem,
    normalizeSearchProduct,
    normalizeSearchSymptom,
    normalizeCustomerFeedback,
    normalizeSession,
    normalizeWechatPayParams,
    notifiedPlanKey,
    numberValue,
    closeTeaAddressSheet,
    onDiaryFilesSelected,
    onOnlineChatFilesSelected,
    openDiaryFilePicker,
    openCustomerFeedbackDetail,
    openCheckoutAddressEditor,
    openTeaAddressSheet,
    openPlanPaymentFromChat,
    openProductCheckout,
    openSearchResult,
    orderStatusLabel,
    onlineChatBusy,
    onlineChatFileInput,
    onlineChatLoading,
    onlineChatMessages,
    onlineChatTimelineItems,
    onlineChatMode,
    onlineChatSession,
    onlineChatText,
    onlineChatVoiceCancelReady,
    onlineChatVoiceSeconds,
    onlineChatVoiceState,
    paidSessions,
    parseSignalEnvelope,
    parseTimeValue,
    pay,
    payTeaSolutionFromDetail,
    pendingPaymentAmount,
    pendingPaymentExternalAmount,
    pendingPaymentWalletUsedAmount,
    performDiseaseSearch,
    planCardActionLabel,
    planCardRecord,
    planCardStatusLabel,
    planCardSession,
    persistMemberVideoRestoreState,
    planItemDays,
    planItemDiscountAmount,
    planItemDiscountRate,
    planItemDiscountSummary,
    planItemOriginalAmount,
    planItemOriginalUnitPrice,
    planItemPriceSummary,
    planItemQuantity,
    planItemSubtotal,
    planItemUnitPrice,
    prewarmMemberRtcResources,
    primaryCategoryMap,
    productDetail,
    productDetailCard,
    productDetailIngredients,
    productDetailRelatedWellnessClasses,
    productDetailIsTea,
    productDetailMediaItems,
    productDetailPrice,
    productDetailTags,
    productActualQuantity,
    productBulkDiscountRate,
    productBulkUnitPrice,
    productExternalPayAmount,
    productMemberDiscountRate,
    productMemberUnitPrice,
    productHeroCounter,
    productHeroMedia,
    productIntroHighlights,
    productPriceBreakdownText,
    productMediaType,
    productMediaUrl,
    productOrderAmount,
    productOrderPayment,
    productCheckoutDiscountAmount,
    productCheckoutForm,
    productCheckoutOriginalAmount,
    productCheckoutSpecText,
    productCheckoutUnitText,
    productPackageCards,
    productPackageCount,
    productPackageSize,
    productPriceLabel,
    productPurchaseDays,
    productPurchaseForm,
    productPurchaseQuantity,
    teaAddonGiftGlobalEnabled,
    teaAddonGiftDiscountAmount,
    teaAddonLineItems,
    teaAddonMemberAmount,
    teaAddonSymptomOptions,
    teaCurrentSolution,
    teaHasSolution,
    teaMainLineItem,
    teaMainOriginalAmount,
    teaOrderLineItems,
    teaPlanDiscountAmount,
    teaPlanDiscountPercent,
    teaPlanOriginalAmount,
    teaProductAddonProducts,
    teaProductExtraSymptoms,
    teaSelectedAddonCount,
    teaSolutionDescription,
    teaSolutionDays,
    teaSolutionHeroImage,
    teaSolutionPrice,
    teaSolutionTags,
    teaSolutionTitle,
    selectedTeaAddonProducts,
    selectedTeaAddonSymptomIds,
    isTeaAddonSymptomSelected,
    toggleTeaAddonSymptom,
    productWalletUsedAmount,
    profileAddressSummary,
    profileAssetCards,
    profileAvatarInitial,
    profileCityName,
    profileDisplayName,
    profilePhone,
    profileRegionForm,
    publicPaths,
    readDiseaseSearchQuery,
    readInviteCodeFromSearch,
    readMemberVideoRestoreState,
    realtimeConnection,
    recordDetailId,
    recordDiscountTotal,
    recordOriginalTotal,
    recordPaymentStatusLabel,
    redirectPathKey,
    refresh,
    refreshFeaturedDiary,
    refreshInviteCard,
    refreshInvitePreview,
    refreshInviteQrCode,
    refreshTherapyDiary,
    refreshWallet,
    register,
    registerForm,
    registerInviteCode,
    regionOptions,
    rememberRedirectPath,
    removeDiaryAsset,
    requestVideoSession,
    resetMemberNegotiationState,
    resetMemberRemoteAudio,
    resetTherapyDiaryComposer,
    resolveAccessiblePath,
    resolvePlanItems,
    resolveSymptomGroups,
    restoreMemberVideoSession,
    revokePreviewUrl,
    rtcConfig,
    scheduleMemberNegotiationTimeout,
    searchDebounceHandle,
    searchError,
    searchForm,
    searchHotKeywords,
    searchLoading,
    searchResults,
    searchResultSecondaryId,
    searchSelectionKey,
    searchDetailProductsLoading,
    searchTreatmentCycleOptions,
    secondaryCategoryMap,
    selectedCustomerFeedback,
    selectedHistoryRecord,
    selectedPlanPaymentRecord,
    selectedPlanPaymentSession,
    selectedProductDetail,
    selectedProductLoading,
    selectedSearchCycleDays,
    selectedSearchCycleOption,
    selectedSearchDetail,
    selectedSearchExtraSymptomIds,
    selectedSearchPlanTotal,
    selectedSearchProducts,
    selectedSearchResult,
    selectedWellnessPrimaryCategoryId,
    selectMallLine,
    selectMallSort,
    selectWellnessCategory,
    saveProfileRegion,
    saveMemberAddress,
    saveTeaAddressAndPay,
    sendMemberSignal,
    sendOnlineChatText,
    sendMemberWaitingHeartbeat,
    sessionNo,
    sessions,
    sessionStatusLabel,
    setFeedback,
    shouldShowRecordOnHome,
    shouldShowVideoHangup,
    shouldShowVideoLaunch,
    showBottomNav,
    showFloatingOnlineChat,
    skipWechatBinding,
    splitSymptomText,
    startConsultationFromSearch,
    startMemberHeartbeat,
    startMemberRecording,
    startOnlineChatFromSearch,
    startOnlineChatVoice,
    startRealtime,
    startTeaProductPurchaseFromSearch,
    startWechatBinding,
    stopMemberHeartbeat,
    stopMemberRecording,
    stopRealtime,
    storageKey,
    submitProductOrder,
    setProductPackageSize,
    adjustProductPackageCount,
    submitMallSearch,
    submitTherapyDiary,
    submitTherapyDiaryComment,
    switchBottomTab,
    syncAccessiblePath,
    syncRealtimeSessionGroup,
    finishOnlineChatVoice,
    loadOnlineChatMessages,
    markOnlineChatRead,
    moveOnlineChatVoice,
    toggleOnlineChatInputMode,
    therapyDiaryCommentDrafts,
    therapyDiaryData,
    therapyDiaryForm,
    therapyDiaryLoading,
    therapyStatusLabel,
    toggleSearchExtraSymptom,
    isSearchExtraSymptomSelected,
    selectSearchCycleDays,
    treatmentCycleSettings,
    uploadRecordingAsset,
    walletAvailableBalance,
    walletData,
    walletPaymentEnabled,
    walletPaymentSelected,
    walletRecentTransactions,
    walletTotalInAmount,
    walletTotalOutAmount,
    walletTransactionDirectionLabel,
    walletTransactionTypeLabel,
    wellnessClassroomData,
    wellnessClassroomLoading,
    wellnessClassDetail,
    wellnessClassDetailLoading,
    wechatBindHint,
    wechatBindMessage,
    wechatBindReturnPath,
    wechatBindStatus,
    wechatBindTitle
  };
  
  onMounted(async () => {
    window.addEventListener("popstate", handlePopState);
    window.addEventListener("pagehide", markOnlineChatOfflineOnUnload);
    window.addEventListener("beforeunload", markOnlineChatOfflineOnUnload);
    const startupSearch = new URLSearchParams(window.location.search);
    if (startupSearch.get("wechatBound") === "1") {
      wechatBindStatus.value = "success";
      wechatBindMessage.value = "微信绑定成功，后续可用于微信快捷登录和微信支付。";
      setFeedback("微信授权绑定成功");
      window.history.replaceState({}, "", window.location.pathname);
    } else if (startupSearch.get("wechatBound") === "0") {
      wechatBindStatus.value = "failed";
      wechatBindMessage.value = "微信授权绑定失败，请稍后重试。";
      setFeedback("微信授权绑定失败，请稍后重试");
      window.history.replaceState({}, "", window.location.pathname);
    }
    memberNowTimerHandle.value = window.setInterval(() => {
      memberNow.value = Date.now();
    }, 1000);
    const initialRestoreState = readMemberVideoRestoreState();
    if (
      member.value &&
      initialRestoreState &&
      String(initialRestoreState.memberId || "") === String(activeMemberId() || "") &&
      initialRestoreState.serviceMode === "live_video" &&
      ["queued", "active"].includes(initialRestoreState.sessionStatus || "") &&
      initialRestoreState.memberVideoIntent
    ) {
      memberVideoIntent.value = true;
      if (initialRestoreState.sessionStatus === "queued") {
        memberCallState.value = "waiting_accept";
        if (!memberWaitStartedAt.value) {
          memberWaitStartedAt.value = Date.now();
        }
      } else {
        memberCallState.value = "reconnecting";
      }
    }
    syncAccessiblePath(window.location.pathname, true);
    await loadBootstrap();
    if (currentPath.value === "/therapy-diary" || currentPath.value === "/customer-feedbacks") {
      await refreshFeaturedDiary();
    }
    if (currentPath.value.startsWith("/customer-feedbacks/")) {
      await loadCustomerFeedbackDetail(customerFeedbackId.value);
    }
    await loadHomeProducts();
    await refreshInvitePreview();
    await loadRegionProvinces();
    if (member.value) {
      await refresh(false);
      if (currentPath.value === "/invite-code") {
        await refreshInviteCard();
        await refreshInviteQrCode();
      }
      await refreshWallet();
      await syncProfileRegionFormFromMember(member.value);
      if (currentPath.value === "/wallet") {
        await refreshWallet();
      }
      if (currentPath.value === "/search") {
        searchForm.query = readDiseaseSearchQuery();
        await performDiseaseSearch(1);
      }
      if (currentPath.value === "/products" || currentPath.value === "/seasonal-health") {
        resetMallFilters();
        await loadMallProducts(1);
      }
      if (currentPath.value.startsWith("/search-result/")) {
        await hydrateSearchResultDetail();
      }
      if (currentPath.value.startsWith("/products/")) {
        await Promise.all([loadProductDetail(currentPath.value.slice("/products/".length)), refreshWallet()]);
      }
      if (currentPath.value.startsWith("/tea-products/")) {
        await Promise.all([loadProductDetail(currentPath.value.slice("/tea-products/".length), { teaProduct: true, solutionId: readTeaSolutionIdFromSearch() }), refreshWallet()]);
      }
      if (currentPath.value.startsWith("/product-checkout/")) {
        await Promise.all([
          loadProductDetail(currentPath.value.slice("/product-checkout/".length)),
          refreshWallet(),
          syncProfileRegionFormFromMember(member.value)
        ]);
      }
      if (currentPath.value.startsWith("/tea-product-checkout/")) {
        await Promise.all([
          loadProductDetail(currentPath.value.slice("/tea-product-checkout/".length), { teaProduct: true, solutionId: readTeaSolutionIdFromSearch() }),
          refreshWallet(),
          syncProfileRegionFormFromMember(member.value)
        ]);
      }
      if (currentPath.value === "/online-chat") {
        const session = await ensureOnlineChatSession();
        await startOnlineChatPresence(session);
        await loadOnlineChatMessages();
      }
      await startRealtime();
      await restoreMemberVideoSession();
    }
  });
  
  onBeforeUnmount(() => {
    stopOnlineChatPresence();
    stopRealtime().catch(() => {});
    stopMemberHeartbeat();
    window.removeEventListener("popstate", handlePopState);
    window.removeEventListener("pagehide", markOnlineChatOfflineOnUnload);
    window.removeEventListener("beforeunload", markOnlineChatOfflineOnUnload);
    if (memberNowTimerHandle.value) {
      window.clearInterval(memberNowTimerHandle.value);
    }
    if (searchDebounceHandle.value) {
      window.clearTimeout(searchDebounceHandle.value);
    }
    cleanupMemberPeer({ stopLocal: true }).catch(() => {});
    clearMemberNegotiationTimeout();
  });

  return pageContext;
}
