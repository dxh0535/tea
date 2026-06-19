<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";

const loading = ref(false);
const saving = ref(false);
const savingSearchKeywords = ref(false);
const savingConsultationSettings = ref(false);
const savingPaymentSettings = ref(false);
const savingTreatmentCycleSettings = ref(false);
const savingMallBulkDiscountSettings = ref(false);
const savingTeaAddonGiftSettings = ref(false);
const savingMemberHomeSettings = ref(false);
const uploadingHomeBackground = ref(false);
const uploadingHomeLogo = ref(false);
const feedback = ref("");
const settingsData = ref({
  membershipLevels: [],
  searchHotKeywords: [],
  memberHomeSettings: {
    backgroundImageUrl: "/assets/member-home-bg.svg",
    brandLogoImageUrl: "",
    brandName: "一方食养馆",
    brandDescription: "一人一方 · 药膳食养会员制"
  },
  consultationSettings: {
    liveVideoEnabled: true,
    onlineChatWelcomeMessage: "您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。"
  },
  paymentSettings: {
    walletPaymentEnabled: true
  },
  treatmentCycleSettings: {
    defaultDays: 20,
    promptText: "客服将根据您的情况给您联系，调整调理周期。",
    options: [
      { id: "cycle-option-10", days: 10, label: "尝试体验装", sortOrder: 1, active: true },
      { id: "cycle-option-20", days: 20, label: "精准调理周期", sortOrder: 2, active: true },
      { id: "cycle-option-30", days: 30, label: "慢性调理大周期", sortOrder: 3, active: true }
    ]
  },
  mallBulkDiscountSettings: {
    options: [
      { id: "mall-bulk-1", packageSize: 1, label: "1份装", discountRate: 98, sortOrder: 1, active: true, recommended: false },
      { id: "mall-bulk-3", packageSize: 3, label: "3份装", discountRate: 92, sortOrder: 2, active: true, recommended: false },
      { id: "mall-bulk-5", packageSize: 5, label: "5份装", discountRate: 88, sortOrder: 3, active: true, recommended: true }
    ]
  },
  teaAddonGiftSettings: {
    globalFreeEnabled: false
  }
});

const categoryOptions = [
  { key: "tea", label: "药膳茶饮" },
  { key: "tonic", label: "药膳滋补" },
  { key: "food", label: "药膳美食" }
];

const levelCards = computed(() =>
  [...(settingsData.value.membershipLevels || [])].sort(
    (left, right) => Number(left.sortOrder || 0) - Number(right.sortOrder || 0)
  )
);
async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

function findDiscount(level, categoryKey) {
  const discounts = level?.discounts || level?.Discounts || [];
  return discounts.find((item) => (item.categoryKey || item.CategoryKey) === categoryKey);
}

function normalizeLevels(levels) {
  return [...levels]
    .map((level, index) => ({
      key: level.key || level.Key,
      label: level.label || level.Label,
      benefits: level.benefits || level.Benefits || "",
      sortOrder: Number(level.sortOrder || level.SortOrder || index + 1),
      discounts: categoryOptions.map((category) => {
        const discount = findDiscount(level, category.key);
        return {
          categoryKey: category.key,
          categoryLabel: category.label,
          discountRate: Number(discount?.discountRate || discount?.DiscountRate || 100)
        };
      })
    }))
    .sort((left, right) => left.sortOrder - right.sortOrder);
}

function normalizeSearchHotKeywords(keywords) {
  return [...(keywords || [])]
    .map((item, index) => ({
      id: item.id || item.Id || "",
      keyword: item.keyword || item.Keyword || "",
      sortOrder: Number(item.sortOrder || item.SortOrder || index + 1),
      active: item.active ?? item.Active ?? true,
      updatedAt: item.updatedAt || item.UpdatedAt || ""
    }))
    .sort((left, right) => left.sortOrder - right.sortOrder);
}

function normalizeConsultationSettings(settings) {
  return {
    liveVideoEnabled: settings?.liveVideoEnabled ?? settings?.LiveVideoEnabled ?? true,
    onlineChatWelcomeMessage: settings?.onlineChatWelcomeMessage ?? settings?.OnlineChatWelcomeMessage ?? ""
  };
}

function normalizePaymentSettings(settings) {
  return {
    walletPaymentEnabled: settings?.walletPaymentEnabled ?? settings?.WalletPaymentEnabled ?? true
  };
}

function normalizeTreatmentCycleSettings(settings) {
  const rawOptions = settings?.options || settings?.Options || settings?.activeOptions || settings?.ActiveOptions || [];
  const options = rawOptions
    .map((item, index) => ({
      id: item.id || item.Id || "",
      days: Number(item.days ?? item.Days ?? 0) || 0,
      label: item.label || item.Label || "",
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1,
      active: item.active ?? item.Active ?? true,
      updatedAt: item.updatedAt || item.UpdatedAt || ""
    }))
    .sort((left, right) => left.sortOrder - right.sortOrder || left.days - right.days);
  const fallbackOptions = [
    { id: "cycle-option-10", days: 10, label: "尝试体验装", sortOrder: 1, active: true },
    { id: "cycle-option-20", days: 20, label: "精准调理周期", sortOrder: 2, active: true },
    { id: "cycle-option-30", days: 30, label: "慢性调理大周期", sortOrder: 3, active: true }
  ];
  return {
    defaultDays: Number(settings?.defaultDays ?? settings?.DefaultDays ?? 20) || 20,
    promptText: settings?.promptText || settings?.PromptText || "客服将根据您的情况给您联系，调整调理周期。",
    options: options.length ? options : fallbackOptions
  };
}

function normalizeMallBulkDiscountSettings(settings) {
  const rawOptions = settings?.options || settings?.Options || settings?.activeOptions || settings?.ActiveOptions || [];
  const options = rawOptions
    .map((item, index) => ({
      id: item.id || item.Id || "",
      packageSize: Number(item.packageSize ?? item.PackageSize ?? 0) || 0,
      label: item.label || item.Label || "",
      discountRate: Number(item.discountRate ?? item.DiscountRate ?? 100) || 100,
      sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1) || index + 1,
      active: item.active ?? item.Active ?? true,
      recommended: item.recommended ?? item.Recommended ?? false,
      updatedAt: item.updatedAt || item.UpdatedAt || ""
    }))
    .filter((item) => item.packageSize > 0)
    .sort((left, right) => left.sortOrder - right.sortOrder || left.packageSize - right.packageSize);
  const fallbackOptions = [
    { id: "mall-bulk-1", packageSize: 1, label: "1份装", discountRate: 98, sortOrder: 1, active: true, recommended: false },
    { id: "mall-bulk-3", packageSize: 3, label: "3份装", discountRate: 92, sortOrder: 2, active: true, recommended: false },
    { id: "mall-bulk-5", packageSize: 5, label: "5份装", discountRate: 88, sortOrder: 3, active: true, recommended: true }
  ];
  return {
    options: options.length ? options : fallbackOptions,
    updatedAt: settings?.updatedAt || settings?.UpdatedAt || ""
  };
}

function normalizeTeaAddonGiftSettings(settings) {
  return {
    globalFreeEnabled: settings?.globalFreeEnabled ?? settings?.GlobalFreeEnabled ?? false,
    updatedAt: settings?.updatedAt || settings?.UpdatedAt || ""
  };
}

function normalizeMemberHomeSettings(settings) {
  return {
    backgroundImageUrl: settings?.backgroundImageUrl || settings?.BackgroundImageUrl || "/assets/member-home-bg.svg",
    brandLogoImageUrl: settings?.brandLogoImageUrl || settings?.BrandLogoImageUrl || "",
    brandName: settings?.brandName || settings?.BrandName || "一方食养馆",
    brandDescription: settings?.brandDescription || settings?.BrandDescription || "一人一方 · 药膳食养会员制",
    updatedAt: settings?.updatedAt || settings?.UpdatedAt || ""
  };
}

function discountText(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "无折扣";
  return `${(rate / 10).toFixed(rate % 10 === 0 ? 0 : 1)}折`;
}

function discountHint(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "按原价结算";
  return `按原价的 ${rate}% 结算`;
}

function updateDiscount(levelKey, categoryKey, value) {
  const numeric = Math.max(1, Math.min(100, Number(value || 0)));
  settingsData.value = {
    ...settingsData.value,
    membershipLevels: settingsData.value.membershipLevels.map((level) => {
      if (level.key !== levelKey) return level;
      return {
        ...level,
        discounts: level.discounts.map((discount) =>
          discount.categoryKey === categoryKey ? { ...discount, discountRate: numeric } : discount
        )
      };
    })
  };
}

async function refresh() {
  loading.value = true;
  try {
    const [levelsResult, searchResult, consultationResult, paymentResult, memberHomeResult, treatmentCycleResult, mallBulkResult, teaAddonGiftResult] = await Promise.all([
      api("/api/admin/membership-levels"),
      api("/api/admin/search-hot-keywords"),
      api("/api/admin/consultation-settings"),
      api("/api/admin/payment-settings"),
      api("/api/admin/member-home-settings"),
      api("/api/admin/treatment-cycle-settings"),
      api("/api/admin/mall-bulk-discount-settings"),
      api("/api/admin/tea-addon-gift-settings")
    ]);
    settingsData.value = {
      membershipLevels: normalizeLevels(levelsResult.membershipLevels || levelsResult.MembershipLevels || []),
      searchHotKeywords: normalizeSearchHotKeywords(searchResult.keywords || searchResult.Keywords || []),
      consultationSettings: normalizeConsultationSettings(consultationResult.settings || consultationResult.Settings),
      paymentSettings: normalizePaymentSettings(paymentResult.settings || paymentResult.Settings),
      treatmentCycleSettings: normalizeTreatmentCycleSettings(treatmentCycleResult.settings || treatmentCycleResult.Settings),
      mallBulkDiscountSettings: normalizeMallBulkDiscountSettings(mallBulkResult.settings || mallBulkResult.Settings),
      teaAddonGiftSettings: normalizeTeaAddonGiftSettings(teaAddonGiftResult.settings || teaAddonGiftResult.Settings),
      memberHomeSettings: normalizeMemberHomeSettings(memberHomeResult.settings || memberHomeResult.Settings)
    };
  } finally {
    loading.value = false;
  }
}

async function uploadAdminImageFile(file, type, label) {
  if (!file) return "";
  if (!file.type.startsWith("image/")) {
    throw new Error(`请选择图片格式的${label}。`);
  }
  if (file.size > 5 * 1024 * 1024) {
    throw new Error(`${label}图片不能超过 5MB。`);
  }

  const formData = new FormData();
  formData.append("file", file);
  formData.append("type", type);

  const response = await fetch(apiUrl("/api/storage/admin/image"), {
    method: "POST",
    body: formData
  });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) {
    throw new Error(data.message || data.Message || data.detail || data.title || `${label}上传失败`);
  }

  return data.url || data.Url || "";
}

async function saveMemberHomeSettings() {
  savingMemberHomeSettings.value = true;
  try {
    const result = await api("/api/admin/member-home-settings", {
      method: "POST",
      body: JSON.stringify({
        backgroundImageUrl: settingsData.value.memberHomeSettings.backgroundImageUrl,
        brandLogoImageUrl: settingsData.value.memberHomeSettings.brandLogoImageUrl,
        brandName: settingsData.value.memberHomeSettings.brandName,
        brandDescription: settingsData.value.memberHomeSettings.brandDescription
      })
    });
    settingsData.value = {
      ...settingsData.value,
      memberHomeSettings: normalizeMemberHomeSettings(result.settings || result.Settings)
    };
    setFeedback("会员端首页设置已保存");
  } finally {
    savingMemberHomeSettings.value = false;
  }
}

async function handleHomeBackgroundSelected(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  uploadingHomeBackground.value = true;
  try {
    const url = await uploadAdminImageFile(file, "member-home-bg", "首页背景");
    settingsData.value = {
      ...settingsData.value,
      memberHomeSettings: {
        ...settingsData.value.memberHomeSettings,
        backgroundImageUrl: url
      }
    };
    await saveMemberHomeSettings();
    setFeedback("首页背景图已上传并保存");
  } catch (error) {
    setFeedback(error.message || "首页背景图上传失败，请稍后再试。");
  } finally {
    uploadingHomeBackground.value = false;
    event.target.value = "";
  }
}

async function handleHomeLogoSelected(event) {
  const file = event.target.files?.[0];
  if (!file) return;

  uploadingHomeLogo.value = true;
  try {
    const url = await uploadAdminImageFile(file, "member-home-logo", "首页 Logo");
    settingsData.value = {
      ...settingsData.value,
      memberHomeSettings: {
        ...settingsData.value.memberHomeSettings,
        brandLogoImageUrl: url
      }
    };
    await saveMemberHomeSettings();
    setFeedback("首页 Logo 已上传并保存");
  } catch (error) {
    setFeedback(error.message || "首页 Logo 上传失败，请稍后再试。");
  } finally {
    uploadingHomeLogo.value = false;
    event.target.value = "";
  }
}

function updateMemberHomeSettings(patch) {
  settingsData.value = {
    ...settingsData.value,
    memberHomeSettings: {
      ...settingsData.value.memberHomeSettings,
      ...patch
    }
  };
}

async function saveDiscounts() {
  saving.value = true;
  try {
    const payload = {
      levels: settingsData.value.membershipLevels.map((level) => ({
        key: level.key,
        label: level.label,
        benefits: level.benefits,
        sortOrder: level.sortOrder,
        discounts: level.discounts.map((discount) => ({
          categoryKey: discount.categoryKey,
          categoryLabel: discount.categoryLabel,
          discountRate: discount.discountRate
        }))
      }))
    };

    const result = await api("/api/admin/membership-levels", {
      method: "POST",
      body: JSON.stringify(payload)
    });

    settingsData.value = {
      ...settingsData.value,
      membershipLevels: normalizeLevels(result.membershipLevels || result.MembershipLevels || [])
    };

    setFeedback("等级折扣配置已保存");
  } finally {
    saving.value = false;
  }
}

async function saveConsultationSettings() {
  savingConsultationSettings.value = true;
  try {
    const result = await api("/api/admin/consultation-settings", {
      method: "POST",
      body: JSON.stringify({
        liveVideoEnabled: Boolean(settingsData.value.consultationSettings.liveVideoEnabled),
        onlineChatWelcomeMessage: settingsData.value.consultationSettings.onlineChatWelcomeMessage ?? ""
      })
    });

    settingsData.value = {
      ...settingsData.value,
      consultationSettings: normalizeConsultationSettings(result.settings || result.Settings)
    };
    setFeedback("接诊设置已保存");
  } finally {
    savingConsultationSettings.value = false;
  }
}

async function savePaymentSettings() {
  savingPaymentSettings.value = true;
  try {
    const result = await api("/api/admin/payment-settings", {
      method: "POST",
      body: JSON.stringify(settingsData.value.paymentSettings)
    });
    settingsData.value = {
      ...settingsData.value,
      paymentSettings: normalizePaymentSettings(result.settings || result.Settings)
    };
    setFeedback("支付设置已保存");
  } finally {
    savingPaymentSettings.value = false;
  }
}

function updatePaymentSettings(patch) {
  settingsData.value = {
    ...settingsData.value,
    paymentSettings: {
      ...settingsData.value.paymentSettings,
      ...patch
    }
  };
}

function updateTreatmentCycleSettings(patch) {
  settingsData.value = {
    ...settingsData.value,
    treatmentCycleSettings: {
      ...settingsData.value.treatmentCycleSettings,
      ...patch
    }
  };
}

function updateTreatmentCycleOption(index, patch) {
  settingsData.value = {
    ...settingsData.value,
    treatmentCycleSettings: {
      ...settingsData.value.treatmentCycleSettings,
      options: settingsData.value.treatmentCycleSettings.options.map((item, itemIndex) =>
        itemIndex === index ? { ...item, ...patch } : item
      )
    }
  };
}

function addTreatmentCycleOption() {
  const nextSortOrder = Math.max(0, ...settingsData.value.treatmentCycleSettings.options.map((item) => Number(item.sortOrder || 0))) + 1;
  settingsData.value = {
    ...settingsData.value,
    treatmentCycleSettings: {
      ...settingsData.value.treatmentCycleSettings,
      options: [
        ...settingsData.value.treatmentCycleSettings.options,
        {
          id: "",
          days: 20,
          label: "新增调理周期",
          sortOrder: nextSortOrder,
          active: true
        }
      ]
    }
  };
}

function removeTreatmentCycleOption(index) {
  const options = settingsData.value.treatmentCycleSettings.options.filter((_, itemIndex) => itemIndex !== index);
  const activeOptions = options.filter((item) => item.active !== false);
  const defaultDays = activeOptions.some((item) => Number(item.days) === Number(settingsData.value.treatmentCycleSettings.defaultDays))
    ? settingsData.value.treatmentCycleSettings.defaultDays
    : Number(activeOptions[0]?.days || options[0]?.days || 20);
  settingsData.value = {
    ...settingsData.value,
    treatmentCycleSettings: {
      ...settingsData.value.treatmentCycleSettings,
      defaultDays,
      options
    }
  };
}

async function saveTreatmentCycleSettings() {
  savingTreatmentCycleSettings.value = true;
  try {
    const result = await api("/api/admin/treatment-cycle-settings", {
      method: "POST",
      body: JSON.stringify({
        defaultDays: Number(settingsData.value.treatmentCycleSettings.defaultDays || 20),
        promptText: settingsData.value.treatmentCycleSettings.promptText,
        options: settingsData.value.treatmentCycleSettings.options.map((item, index) => ({
          id: item.id || null,
          days: Number(item.days || 0),
          label: item.label,
          sortOrder: Number(item.sortOrder || index + 1),
          active: item.active !== false
        }))
      })
    });
    settingsData.value = {
      ...settingsData.value,
      treatmentCycleSettings: normalizeTreatmentCycleSettings(result.settings || result.Settings)
    };
    setFeedback("调理周期设置已保存");
  } finally {
    savingTreatmentCycleSettings.value = false;
  }
}

function updateMallBulkDiscountOption(index, patch) {
  settingsData.value = {
    ...settingsData.value,
    mallBulkDiscountSettings: {
      ...settingsData.value.mallBulkDiscountSettings,
      options: settingsData.value.mallBulkDiscountSettings.options.map((item, itemIndex) =>
        itemIndex === index ? { ...item, ...patch } : item
      )
    }
  };
}

function addMallBulkDiscountOption() {
  const options = settingsData.value.mallBulkDiscountSettings.options || [];
  const nextSortOrder = Math.max(0, ...options.map((item) => Number(item.sortOrder || 0))) + 1;
  settingsData.value = {
    ...settingsData.value,
    mallBulkDiscountSettings: {
      ...settingsData.value.mallBulkDiscountSettings,
      options: [
        ...options,
        {
          id: "",
          packageSize: nextSortOrder,
          label: `${nextSortOrder}份装`,
          discountRate: 100,
          sortOrder: nextSortOrder,
          active: true,
          recommended: false
        }
      ]
    }
  };
}

function removeMallBulkDiscountOption(index) {
  const options = settingsData.value.mallBulkDiscountSettings.options.filter((_, itemIndex) => itemIndex !== index);
  settingsData.value = {
    ...settingsData.value,
    mallBulkDiscountSettings: {
      ...settingsData.value.mallBulkDiscountSettings,
      options
    }
  };
}

function setRecommendedMallBulkDiscount(index) {
  settingsData.value = {
    ...settingsData.value,
    mallBulkDiscountSettings: {
      ...settingsData.value.mallBulkDiscountSettings,
      options: settingsData.value.mallBulkDiscountSettings.options.map((item, itemIndex) => ({
        ...item,
        recommended: itemIndex === index
      }))
    }
  };
}

async function saveMallBulkDiscountSettings() {
  savingMallBulkDiscountSettings.value = true;
  try {
    const result = await api("/api/admin/mall-bulk-discount-settings", {
      method: "POST",
      body: JSON.stringify({
        options: settingsData.value.mallBulkDiscountSettings.options.map((item, index) => ({
          id: item.id || null,
          packageSize: Number(item.packageSize || 0),
          label: item.label,
          discountRate: Number(item.discountRate || 100),
          sortOrder: Number(item.sortOrder || index + 1),
          active: item.active !== false,
          recommended: Boolean(item.recommended)
        }))
      })
    });
    settingsData.value = {
      ...settingsData.value,
      mallBulkDiscountSettings: normalizeMallBulkDiscountSettings(result.settings || result.Settings)
    };
    setFeedback("四季商城多购优惠已保存");
  } finally {
    savingMallBulkDiscountSettings.value = false;
  }
}

function updateTeaAddonGiftSettings(patch) {
  settingsData.value = {
    ...settingsData.value,
    teaAddonGiftSettings: {
      ...settingsData.value.teaAddonGiftSettings,
      ...patch
    }
  };
}

async function saveTeaAddonGiftSettings() {
  savingTeaAddonGiftSettings.value = true;
  try {
    const result = await api("/api/admin/tea-addon-gift-settings", {
      method: "POST",
      body: JSON.stringify({
        globalFreeEnabled: Boolean(settingsData.value.teaAddonGiftSettings.globalFreeEnabled)
      })
    });
    settingsData.value = {
      ...settingsData.value,
      teaAddonGiftSettings: normalizeTeaAddonGiftSettings(result.settings || result.Settings)
    };
    setFeedback("茶饮定制附加产品赠送设置已保存");
  } finally {
    savingTeaAddonGiftSettings.value = false;
  }
}

function updateConsultationSettings(patch) {
  settingsData.value = {
    ...settingsData.value,
    consultationSettings: {
      ...settingsData.value.consultationSettings,
      ...patch
    }
  };
}

function addSearchKeyword() {
  const nextSortOrder = Math.max(0, ...settingsData.value.searchHotKeywords.map((item) => Number(item.sortOrder || 0))) + 1;
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: [
      ...settingsData.value.searchHotKeywords,
      {
        id: "",
        keyword: "",
        sortOrder: nextSortOrder,
        active: true
      }
    ]
  };
}

function updateSearchKeyword(index, patch) {
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: settingsData.value.searchHotKeywords.map((item, itemIndex) =>
      itemIndex === index ? { ...item, ...patch } : item
    )
  };
}

function removeSearchKeyword(index) {
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: settingsData.value.searchHotKeywords.filter((_, itemIndex) => itemIndex !== index)
  };
}

async function saveSearchKeywords() {
  savingSearchKeywords.value = true;
  try {
    const result = await api("/api/admin/search-hot-keywords", {
      method: "POST",
      body: JSON.stringify({
        keywords: settingsData.value.searchHotKeywords.map((item, index) => ({
          id: item.id || null,
          keyword: item.keyword,
          sortOrder: Number(item.sortOrder || index + 1),
          active: Boolean(item.active)
        }))
      })
    });

    settingsData.value = {
      ...settingsData.value,
      searchHotKeywords: normalizeSearchHotKeywords(result.keywords || result.Keywords || [])
    };
    setFeedback("搜索热门词已保存");
  } finally {
    savingSearchKeywords.value = false;
  }
}

onMounted(refresh);
</script>

<template>
  <div class="system-settings-page">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">系统设置</div>
        <h2>等级折扣配置</h2>
        <p>统一设置不同会员等级在各商品品类下的优惠折扣，保存后会同步影响顾问端报价、订单金额以及支付与发货留痕。</p>
      </div>

      <div class="hero-actions">
        <button class="ghost" :disabled="loading" @click="refresh">{{ loading ? "加载中..." : "刷新配置" }}</button>
        <button class="primary" :disabled="saving" @click="saveDiscounts">{{ saving ? "保存中..." : "保存折扣配置" }}</button>
      </div>

      <div v-if="feedback" class="feedback">{{ feedback }}</div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">四季商城</div>
          <h3>多购优惠政策</h3>
          <p>配置商品详情页的规格份数和叠加在会员价之后的多购折扣。</p>
        </div>
        <div class="panel-actions">
          <button class="ghost" type="button" @click="addMallBulkDiscountOption">新增规格</button>
          <button class="primary" type="button" :disabled="savingMallBulkDiscountSettings" @click="saveMallBulkDiscountSettings">
            {{ savingMallBulkDiscountSettings ? "保存中..." : "保存多购优惠" }}
          </button>
        </div>
      </div>

      <div class="cycle-setting-list">
        <article v-for="(item, index) in settingsData.mallBulkDiscountSettings.options" :key="`${item.id || 'new'}-${index}`" class="cycle-setting-row">
          <label>
            <span>份数</span>
            <input
              :value="item.packageSize"
              type="number"
              min="1"
              max="999"
              @input="updateMallBulkDiscountOption(index, { packageSize: Number($event.target.value || 0) })"
            />
          </label>
          <label>
            <span>展示名称</span>
            <input
              :value="item.label"
              maxlength="30"
              placeholder="例如：3份装"
              @input="updateMallBulkDiscountOption(index, { label: $event.target.value })"
            />
          </label>
          <label>
            <span>折扣率</span>
            <input
              :value="item.discountRate"
              type="number"
              min="1"
              max="100"
              step="0.1"
              @input="updateMallBulkDiscountOption(index, { discountRate: Number($event.target.value || 100) })"
            />
          </label>
          <label>
            <span>排序</span>
            <input
              :value="item.sortOrder"
              type="number"
              min="1"
              @input="updateMallBulkDiscountOption(index, { sortOrder: Number($event.target.value || 1) })"
            />
          </label>
          <label class="keyword-toggle">
            <span>推荐</span>
            <input
              type="radio"
              name="recommendedMallBulk"
              :checked="item.recommended === true"
              @change="setRecommendedMallBulkDiscount(index)"
            />
          </label>
          <label class="keyword-toggle">
            <span>启用</span>
            <input
              type="checkbox"
              :checked="item.active !== false"
              @change="updateMallBulkDiscountOption(index, { active: $event.target.checked })"
            />
          </label>
          <button class="ghost danger" type="button" @click="removeMallBulkDiscountOption(index)">删除</button>
        </article>
      </div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">茶饮定制</div>
          <h3>附加产品赠送</h3>
          <p>控制茶饮定制详情页中，附加症状命中的药膳茶饮附品是否作为免费赠送计价。</p>
        </div>
        <div class="panel-actions">
          <button class="primary" type="button" :disabled="savingTeaAddonGiftSettings" @click="saveTeaAddonGiftSettings">
            {{ savingTeaAddonGiftSettings ? "保存中..." : "保存赠送设置" }}
          </button>
        </div>
      </div>

      <label class="setting-toggle-row">
        <div>
          <strong>全局启用免费赠送</strong>
          <span>开启后，所有药膳茶饮附加产品均按赠送 ¥0.00 计入订单；关闭时只对单品开启“附品免费”的产品生效。</span>
        </div>
        <input
          type="checkbox"
          :checked="settingsData.teaAddonGiftSettings.globalFreeEnabled"
          @change="updateTeaAddonGiftSettings({ globalFreeEnabled: $event.target.checked })"
        />
      </label>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员端首页</div>
          <h3>首页品牌与背景</h3>
          <p>设置会员端首页顶部 Logo、品牌名、品牌描述和背景图。</p>
        </div>
        <div class="panel-actions">
          <label class="ghost upload-button">
            {{ uploadingHomeLogo ? "上传中..." : "上传 Logo" }}
            <input type="file" accept="image/*" :disabled="uploadingHomeLogo" @change="handleHomeLogoSelected" />
          </label>
          <label class="ghost upload-button">
            {{ uploadingHomeBackground ? "上传中..." : "上传背景图" }}
            <input type="file" accept="image/*" :disabled="uploadingHomeBackground" @change="handleHomeBackgroundSelected" />
          </label>
          <button class="primary" type="button" :disabled="savingMemberHomeSettings" @click="saveMemberHomeSettings">
            {{ savingMemberHomeSettings ? "保存中..." : "保存首页设置" }}
          </button>
        </div>
      </div>

      <div class="home-setting-grid">
        <label>
          <span>品牌名</span>
          <input
            :value="settingsData.memberHomeSettings.brandName"
            maxlength="30"
            placeholder="例如：一方食养馆"
            @input="updateMemberHomeSettings({ brandName: $event.target.value })"
          />
        </label>
        <label>
          <span>品牌描述</span>
          <input
            :value="settingsData.memberHomeSettings.brandDescription"
            maxlength="60"
            placeholder="例如：一人一方 · 药膳食养会员制"
            @input="updateMemberHomeSettings({ brandDescription: $event.target.value })"
          />
        </label>
        <label class="wide-setting">
          <span>Logo 地址</span>
          <input
            :value="settingsData.memberHomeSettings.brandLogoImageUrl"
            maxlength="500"
            placeholder="可为空，留空使用默认叶子 Logo"
            @input="updateMemberHomeSettings({ brandLogoImageUrl: $event.target.value })"
          />
        </label>
        <label class="wide-setting">
          <span>背景图地址</span>
          <input
            :value="settingsData.memberHomeSettings.backgroundImageUrl"
            maxlength="500"
            placeholder="/assets/member-home-bg.svg 或 https://..."
            @input="updateMemberHomeSettings({ backgroundImageUrl: $event.target.value })"
          />
        </label>
        <div class="home-background-preview">
          <div class="home-brand-preview">
            <img v-if="settingsData.memberHomeSettings.brandLogoImageUrl" :src="settingsData.memberHomeSettings.brandLogoImageUrl" alt="首页 Logo 预览" />
            <span v-else>默认 Logo</span>
            <strong>{{ settingsData.memberHomeSettings.brandName || "一方食养馆" }}</strong>
            <em>{{ settingsData.memberHomeSettings.brandDescription || "一人一方 · 药膳食养会员制" }}</em>
          </div>
          <img
            v-if="settingsData.memberHomeSettings.backgroundImageUrl"
            :src="settingsData.memberHomeSettings.backgroundImageUrl"
            alt="会员端首页背景预览"
          />
          <span v-else>未设置背景图</span>
        </div>
      </div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">接诊设置</div>
          <h3>视频接诊</h3>
        </div>
        <div class="panel-actions">
          <button class="primary" type="button" :disabled="savingConsultationSettings" @click="saveConsultationSettings">
            {{ savingConsultationSettings ? "保存中..." : "保存接诊设置" }}
          </button>
        </div>
      </div>

      <label class="setting-toggle-row">
        <div>
          <strong>启用视频接诊</strong>
          <span>关闭后会员不能新发起视频接诊，已有排队或接诊中的视频会话仍可继续处理。</span>
        </div>
        <input
          type="checkbox"
          :checked="settingsData.consultationSettings.liveVideoEnabled"
          @change="updateConsultationSettings({ liveVideoEnabled: $event.target.checked })"
        />
      </label>

      <label class="wide-setting consultation-welcome-setting">
        <span>在线客服自动欢迎语</span>
        <textarea
          :value="settingsData.consultationSettings.onlineChatWelcomeMessage"
          rows="4"
          maxlength="500"
          placeholder="留空后，新在线客服会话不自动发送欢迎语。"
          @input="updateConsultationSettings({ onlineChatWelcomeMessage: $event.target.value })"
        ></textarea>
        <small>用户进入在线客服并创建或恢复会话时，每个会话最多自动发送一次。</small>
      </label>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">支付设置</div>
          <h3>余额支付</h3>
        </div>
        <div class="panel-actions">
          <button class="primary" type="button" :disabled="savingPaymentSettings" @click="savePaymentSettings">
            {{ savingPaymentSettings ? "保存中..." : "保存支付设置" }}
          </button>
        </div>
      </div>

      <label class="setting-toggle-row">
        <div>
          <strong>启用余额支付</strong>
          <span>关闭后会员端支付页不展示余额支付选项，也不展示余额不足组合支付提示。</span>
        </div>
        <input
          type="checkbox"
          :checked="settingsData.paymentSettings.walletPaymentEnabled"
          @change="updatePaymentSettings({ walletPaymentEnabled: $event.target.checked })"
        />
      </label>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员端茶饮方案</div>
          <h3>调理周期设置</h3>
          <p>配置搜索详情页展示的调理天数、说明和客服提示语。</p>
        </div>
        <div class="panel-actions">
          <button class="ghost" type="button" @click="addTreatmentCycleOption">新增周期</button>
          <button class="primary" type="button" :disabled="savingTreatmentCycleSettings" @click="saveTreatmentCycleSettings">
            {{ savingTreatmentCycleSettings ? "保存中..." : "保存周期设置" }}
          </button>
        </div>
      </div>

      <div class="cycle-setting-list">
        <article v-for="(item, index) in settingsData.treatmentCycleSettings.options" :key="`${item.id || 'new'}-${index}`" class="cycle-setting-row">
          <label>
            <span>天数</span>
            <input
              :value="item.days"
              type="number"
              min="1"
              max="365"
              @input="updateTreatmentCycleOption(index, { days: Number($event.target.value || 0) })"
            />
          </label>
          <label>
            <span>周期说明</span>
            <input
              :value="item.label"
              maxlength="50"
              placeholder="例如：精准调理周期"
              @input="updateTreatmentCycleOption(index, { label: $event.target.value })"
            />
          </label>
          <label>
            <span>排序</span>
            <input
              :value="item.sortOrder"
              type="number"
              min="1"
              @input="updateTreatmentCycleOption(index, { sortOrder: Number($event.target.value || 1) })"
            />
          </label>
          <label class="keyword-toggle">
            <span>默认</span>
            <input
              type="radio"
              name="defaultTreatmentCycle"
              :checked="Number(settingsData.treatmentCycleSettings.defaultDays) === Number(item.days)"
              @change="updateTreatmentCycleSettings({ defaultDays: Number(item.days || 0) })"
            />
          </label>
          <label class="keyword-toggle">
            <span>启用</span>
            <input
              type="checkbox"
              :checked="item.active !== false"
              @change="updateTreatmentCycleOption(index, { active: $event.target.checked })"
            />
          </label>
          <button class="ghost danger" type="button" @click="removeTreatmentCycleOption(index)">删除</button>
        </article>
      </div>

      <label class="wide-setting treatment-prompt-setting">
        <span>提示语</span>
        <textarea
          :value="settingsData.treatmentCycleSettings.promptText"
          maxlength="200"
          rows="3"
          placeholder="客服将根据您的情况给您联系，调整调理周期。"
          @input="updateTreatmentCycleSettings({ promptText: $event.target.value })"
        ></textarea>
      </label>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员等级规则</div>
          <h3>按品类设定优惠折扣</h3>
        </div>
      </div>

      <div class="level-grid">
        <article v-for="level in levelCards" :key="level.key" class="level-card">
          <div class="level-head">
            <div>
              <div class="level-name">{{ level.label }}</div>
              <div class="level-benefit">{{ level.benefits }}</div>
            </div>
            <span class="status-chip">{{ level.sortOrder }} 级</span>
          </div>

          <div class="discount-grid">
            <label v-for="discount in level.discounts" :key="`${level.key}-${discount.categoryKey}`" class="discount-row">
              <div>
                <span>{{ discount.categoryLabel }}</span>
                <small>{{ discountHint(discount.discountRate) }}</small>
              </div>
              <div class="discount-input">
                <input
                  :value="discount.discountRate"
                  type="number"
                  min="1"
                  max="100"
                  @input="updateDiscount(level.key, discount.categoryKey, $event.target.value)"
                />
                <em>{{ discountText(discount.discountRate) }}</em>
              </div>
            </label>
          </div>
        </article>
      </div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员端搜索</div>
          <h3>搜索热门词</h3>
          <p>维护会员端搜索页展示的快捷热门词，停用后会员端不再显示。</p>
        </div>
        <div class="panel-actions">
          <button class="ghost" type="button" @click="addSearchKeyword">新增热门词</button>
          <button class="primary" type="button" :disabled="savingSearchKeywords" @click="saveSearchKeywords">
            {{ savingSearchKeywords ? "保存中..." : "保存热门词" }}
          </button>
        </div>
      </div>

      <div class="keyword-list">
        <article v-for="(item, index) in settingsData.searchHotKeywords" :key="`${item.id || 'new'}-${index}`" class="keyword-row">
          <label>
            <span>热门词</span>
            <input
              :value="item.keyword"
              maxlength="30"
              placeholder="例如：睡眠"
              @input="updateSearchKeyword(index, { keyword: $event.target.value })"
            />
          </label>
          <label>
            <span>排序</span>
            <input
              :value="item.sortOrder"
              type="number"
              min="1"
              @input="updateSearchKeyword(index, { sortOrder: Number($event.target.value || 1) })"
            />
          </label>
          <label class="keyword-toggle">
            <span>启用</span>
            <input
              type="checkbox"
              :checked="item.active"
              @change="updateSearchKeyword(index, { active: $event.target.checked })"
            />
          </label>
          <button class="ghost danger" type="button" @click="removeSearchKeyword(index)">删除</button>
        </article>

        <div v-if="!settingsData.searchHotKeywords.length" class="empty-box">暂无热门词，点击“新增热门词”开始配置。</div>
      </div>
    </section>
  </div>
</template>

<style scoped>
.system-settings-page,
.level-grid,
.discount-grid,
.keyword-list {
  display: grid;
  gap: 16px;
}

.hero-card,
.panel-card,
.level-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card,
.level-card {
  padding: 22px;
}

.hero-card {
  display: grid;
  gap: 16px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 30%),
    linear-gradient(160deg, rgba(255, 255, 255, 0.96), rgba(248, 250, 252, 0.96));
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.panel-head h3 {
  margin: 8px 0 10px;
  color: #0f172a;
}

.hero-card h2 {
  font-size: 32px;
}

.hero-card p,
.level-benefit,
.discount-row small,
.feedback {
  color: #64748b;
  line-height: 1.7;
}

.hero-actions,
.panel-actions,
.panel-head,
.level-head,
.discount-row,
.keyword-row,
.cycle-setting-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.panel-actions {
  align-items: center;
}

button {
  border: none;
  border-radius: 16px;
  padding: 12px 16px;
  font-size: 15px;
  font-weight: 800;
  cursor: pointer;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.ghost {
  background: #ffffff;
  color: #334155;
  border: 1px solid #dbe2ea;
}

.danger {
  color: #b91c1c;
  border-color: #fecaca;
  background: #fff7f7;
}

.feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
}

.level-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.level-card {
  display: grid;
  gap: 16px;
  background:
    radial-gradient(circle at top right, rgba(219, 234, 254, 0.44), transparent 26%),
    linear-gradient(180deg, #ffffff, #f8fbff);
}

.level-name {
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.status-chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 36px;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 800;
  background: #dcfce7;
  color: #166534;
}

.discount-row {
  padding: 14px 16px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.discount-row span {
  display: block;
  color: #0f172a;
  font-weight: 800;
}

.discount-input {
  display: flex;
  align-items: center;
  gap: 10px;
}

input {
  width: 92px;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 10px 12px;
  background: #ffffff;
  color: #0f172a;
  font-size: 15px;
}

.keyword-row,
.cycle-setting-row {
  align-items: center;
  padding: 14px 16px;
  border-radius: 20px;
  border: 1px solid #e2e8f0;
  background:
    radial-gradient(circle at 92% 20%, rgba(187, 247, 208, 0.34), transparent 24%),
    #f8fafc;
}

.keyword-row label,
.cycle-setting-row label,
.treatment-prompt-setting,
.consultation-welcome-setting {
  display: grid;
  gap: 8px;
  color: #64748b;
  font-weight: 800;
}

.keyword-row label:first-child,
.cycle-setting-row label:nth-child(2) {
  flex: 1;
}

.keyword-row label:first-child input,
.cycle-setting-row label:nth-child(2) input {
  width: 100%;
}

.cycle-setting-list {
  display: grid;
  gap: 12px;
}

.cycle-setting-row label:first-child input,
.cycle-setting-row label:nth-child(3) input {
  width: 86px;
}

.cycle-setting-row .keyword-toggle input {
  width: auto;
}

.treatment-prompt-setting,
.consultation-welcome-setting {
  margin-top: 16px;
}

.treatment-prompt-setting textarea,
.consultation-welcome-setting textarea {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 12px 14px;
  background: #ffffff;
  color: #0f172a;
  font-size: 15px;
  resize: vertical;
  font: inherit;
}

.consultation-welcome-setting small {
  color: #94a3b8;
  font-weight: 700;
  line-height: 1.6;
}

.home-setting-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
  align-items: stretch;
}

.home-setting-grid label {
  display: grid;
  gap: 10px;
  color: #64748b;
  font-weight: 800;
}

.home-setting-grid input {
  width: 100%;
}

.wide-setting,
.home-background-preview {
  grid-column: 1 / -1;
}

.home-background-preview {
  min-height: 160px;
  padding: 14px;
  border-radius: 22px;
  overflow: hidden;
  border: 1px solid #f0d2b4;
  background:
    radial-gradient(circle at 78% 12%, rgba(247, 181, 82, 0.26), transparent 28%),
    linear-gradient(135deg, #fffaf2, #f8e7d4);
  display: grid;
  grid-template-columns: minmax(0, 1fr) 220px;
  align-items: center;
  gap: 14px;
  color: #9a603a;
  font-weight: 900;
}

.home-background-preview > img {
  width: 100%;
  height: 132px;
  object-fit: cover;
  border-radius: 16px;
}

.home-brand-preview {
  display: grid;
  grid-template-columns: 52px minmax(0, 1fr);
  align-items: center;
  gap: 10px;
  min-width: 0;
}

.home-brand-preview img,
.home-brand-preview > span {
  grid-row: span 2;
  width: 48px;
  height: 48px;
  border-radius: 50%;
}

.home-brand-preview img {
  object-fit: contain;
}

.home-brand-preview > span {
  display: grid;
  place-items: center;
  background: #fff2df;
  color: #a45a20;
  font-size: 12px;
}

.home-brand-preview strong,
.home-brand-preview em {
  display: block;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.home-brand-preview strong {
  color: #6a3219;
  font-size: 22px;
}

.home-brand-preview em {
  color: #9a7357;
  font-size: 13px;
  font-style: normal;
}

.upload-button {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
}

.upload-button input {
  position: absolute;
  inset: 0;
  opacity: 0;
  cursor: pointer;
}

.setting-toggle-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  padding: 18px;
  border-radius: 20px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.setting-toggle-row div {
  display: grid;
  gap: 6px;
}

.setting-toggle-row strong {
  color: #0f172a;
  font-size: 18px;
}

.setting-toggle-row span {
  color: #64748b;
  line-height: 1.6;
}

.setting-toggle-row input {
  width: 46px;
  height: 26px;
  flex: 0 0 auto;
  accent-color: #0f766e;
}

.keyword-toggle {
  align-items: center;
  justify-items: center;
}

.keyword-toggle input {
  width: 22px;
  height: 22px;
  accent-color: #0f766e;
}

.empty-box {
  padding: 18px;
  border-radius: 18px;
  background: #f8fafc;
  color: #64748b;
  font-weight: 800;
  text-align: center;
}

.discount-input em {
  color: #0f766e;
  font-style: normal;
  font-weight: 800;
}

@media (max-width: 1100px) {
  .level-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 760px) {
  .hero-actions,
  .panel-head,
  .level-head,
  .discount-row {
    flex-direction: column;
    align-items: flex-start;
  }

  .home-setting-grid {
    grid-template-columns: 1fr;
  }

  .home-background-preview {
    grid-template-columns: 1fr;
  }
}
</style>
