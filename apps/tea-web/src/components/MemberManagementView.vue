<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const emit = defineEmits(["open-member-profile"]);
const props = defineProps({
  admin: {
    type: Object,
    default: null
  }
});

const loading = ref(false);
const rechargeSubmitting = ref(false);
const feedback = ref("");
const search = ref("");
const activeMemberActionId = ref("");
const levelFilter = ref("all");
const walletStatusFilter = ref("all");
const spendFilter = ref("all");
const cityFilter = ref("all");
const registerStartDate = ref("");
const registerEndDate = ref("");
const managementData = ref({
  stats: { members: 0, walletAccountCount: 0, totalAvailableBalance: 0 },
  members: [],
  membershipLevels: []
});
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const rechargeDialog = reactive({
  open: false,
  member: null,
  amount: "",
  remark: "",
  error: ""
});
const levelDialog = reactive({
  open: false,
  member: null,
  targetLevelKey: "",
  remark: "",
  saving: false,
  error: ""
});
const transferDialog = reactive({
  open: false,
  member: null,
  loading: false,
  error: "",
  items: [],
  summary: {},
  pagination: { page: 1, pageSize: 20, totalCount: 0, totalPages: 0 }
});
const relationDialog = reactive({
  open: false,
  member: null,
  relationItem: null,
  loading: false,
  saving: false,
  error: "",
  promoterCandidates: [],
  cityAgentCandidates: [],
  form: {
    referrerPhone: "",
    cityAgentPhone: "",
    cityName: "",
    provinceCode: "",
    cityCode: "",
    districtCode: "",
    remark: ""
  }
});

const regionOptions = reactive({
  provinces: [],
  relationCities: [],
  relationDistricts: []
});

const categoryOptions = [
  { key: "tea", label: "药膳茶饮" },
  { key: "tonic", label: "药膳滋补" },
  { key: "food", label: "药膳美食" }
];

const members = computed(() => managementData.value.members || []);
const stats = computed(() => managementData.value.stats || { members: 0, walletAccountCount: 0, totalAvailableBalance: 0 });
const levelCards = computed(() =>
  [...(managementData.value.membershipLevels || [])].sort(
    (left, right) => Number(left.sortOrder || 0) - Number(right.sortOrder || 0)
  )
);

const filteredMembers = computed(() => {
  return members.value.filter((member) => {
    if (levelFilter.value !== "all" && currentLevelKey(member) !== levelFilter.value) return false;
    if (walletStatusFilter.value === "opened" && !hasWallet(member)) return false;
    if (walletStatusFilter.value === "unopened" && hasWallet(member)) return false;
    if (spendFilter.value === "spent" && walletTotalOutAmount(member) <= 0) return false;
    if (spendFilter.value === "unspent" && walletTotalOutAmount(member) > 0) return false;
    if (cityFilter.value !== "all" && !cityName(member).includes(cityFilter.value)) return false;
    if (registerStartDate.value || registerEndDate.value) {
      const createdTime = new Date(memberCreatedAt(member)).getTime();
      if (Number.isNaN(createdTime)) return false;
      if (registerStartDate.value && createdTime < new Date(`${registerStartDate.value}T00:00:00`).getTime()) return false;
      if (registerEndDate.value && createdTime > new Date(`${registerEndDate.value}T23:59:59`).getTime()) return false;
    }
    return true;
  });
});

const memberLevelTabs = computed(() => [
  { key: "all", label: "全部会员", count: Number(stats.value.members || pagination.value.totalCount || filteredMembers.value.length) },
  ...levelCards.value.map((level) => ({
    key: level.key,
    label: level.label,
    count: levelStats.value[level.key] || 0
  }))
]);

const cityOptions = computed(() => {
  const values = new Set();
  members.value.forEach((member) => {
    const value = cityName(member);
    if (value && value !== "未设置") values.add(value);
  });
  return [...values].sort((left, right) => left.localeCompare(right, "zh-CN"));
});

const memberSummaryStats = computed(() => ({
  total: Number(stats.value.members || pagination.value.totalCount || filteredMembers.value.length),
  todayNew: members.value.filter((member) => isToday(memberCreatedAt(member))).length,
  opened: members.value.filter((member) => hasWallet(member)).length,
  active: members.value.filter((member) => walletTotalOutAmount(member) > 0).length,
  silent: members.value.filter((member) => walletTotalOutAmount(member) <= 0).length,
  totalSpend: members.value.reduce((sum, member) => sum + walletTotalOutAmount(member), 0)
}));

const levelStats = computed(() => {
  const counts = {};
  filteredMembers.value.forEach((member) => {
    const key = currentLevelKey(member);
    counts[key] = (counts[key] || 0) + 1;
  });
  return counts;
});
const relationReferrerCandidates = computed(() => {
  const candidates = [...relationDialog.promoterCandidates, ...relationDialog.cityAgentCandidates];
  const unique = new Map();
  candidates.forEach((item) => {
    const id = memberId(item);
    if (id && !unique.has(id)) unique.set(id, item);
  });
  return [...unique.values()];
});
const matchedReferrer = computed(() => findCandidateByPhone(relationReferrerCandidates.value, relationDialog.form.referrerPhone));
const matchedCityAgent = computed(() => findCandidateByPhone(relationDialog.cityAgentCandidates, relationDialog.form.cityAgentPhone));
const relationReferrerError = computed(() => {
  const phone = normalizeDigits(relationDialog.form.referrerPhone);
  if (!phone) return "";
  if (!matchedReferrer.value) return "未找到可作为推荐人的会员，请确认手机号是否正确";
  if (memberId(matchedReferrer.value) === memberId(relationDialog.member)) return "推荐人不能绑定自己";
  return "";
});
const relationCityAgentError = computed(() => {
  const phone = normalizeDigits(relationDialog.form.cityAgentPhone);
  if (!phone) return "";
  if (!matchedCityAgent.value) return "未找到城市代理，请确认手机号是否正确";
  if (memberId(matchedCityAgent.value) === memberId(relationDialog.member)) return "城市代理不能绑定自己";
  return "";
});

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

async function loadRelationCities(provinceCode) {
  regionOptions.relationCities = [];
  regionOptions.relationDistricts = [];
  if (!provinceCode) return;
  const result = await api(`/api/regions/cities?provinceCode=${encodeURIComponent(provinceCode)}`);
  regionOptions.relationCities = normalizeRegionItems(result);
}

async function loadRelationDistricts(cityCode) {
  regionOptions.relationDistricts = [];
  if (!cityCode) return;
  const result = await api(`/api/regions/districts?cityCode=${encodeURIComponent(cityCode)}`);
  regionOptions.relationDistricts = normalizeRegionItems(result);
}

function relationSelectedCityName() {
  return regionOptions.relationCities.find((item) => item.code === relationDialog.form.cityCode)?.name || relationDialog.form.cityName || "";
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

function adminOperatorPayload() {
  const admin = props.admin || {};
  const operatorName = admin.name || admin.Name || admin.account || admin.Account || "管理员";
  const operatorId = admin.id || admin.Id || admin.account || admin.Account || "admin";
  return { operatorName, operatorId };
}

function memberId(item) {
  return item?.id || item?.Id || "";
}

function memberCode(item) {
  return String(memberId(item)).replace(/^member-/i, "") || "--";
}

function sanitizeText(value, fallback = "--") {
  const text = String(value || "").trim();
  if (!text) return fallback;
  if (/^\?+$/.test(text)) return fallback;
  return text;
}

function memberName(item) {
  return sanitizeText(item?.name || item?.Name);
}

function memberPhone(item) {
  return sanitizeText(item?.phone || item?.Phone);
}

function normalizeDigits(value) {
  return String(value || "").replace(/\D/g, "");
}

function memberGender(item) {
  return sanitizeText(item?.gender || item?.Gender);
}

function memberBirthday(item) {
  return sanitizeText(item?.birthday || item?.Birthday);
}

function memberCreatedAt(item) {
  return item?.createdAt || item?.CreatedAt || "";
}

function isToday(value) {
  if (!value) return false;
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return false;
  const now = new Date();
  return date.getFullYear() === now.getFullYear() &&
    date.getMonth() === now.getMonth() &&
    date.getDate() === now.getDate();
}

function cityName(item) {
  const parts = [
    item?.provinceName || item?.ProvinceName,
    item?.cityName || item?.CityName,
    item?.districtName || item?.DistrictName
  ]
    .map((value) => sanitizeText(value, ""))
    .filter(Boolean);
  return parts.length ? parts.join(" / ") : "未设置";
}

function walletAvailableBalance(member) {
  return Number(member?.walletAvailableBalance || member?.WalletAvailableBalance || 0);
}

function walletTotalInAmount(member) {
  return Number(member?.walletTotalInAmount || member?.WalletTotalInAmount || 0);
}

function walletTotalOutAmount(member) {
  return Number(member?.walletTotalOutAmount || member?.WalletTotalOutAmount || 0);
}

function memberSpendCount(member) {
  return Number(member?.orderCount || member?.OrderCount || member?.paidOrderCount || member?.PaidOrderCount || 0);
}

function hasWallet(member) {
  return Boolean(member?.hasWallet ?? member?.HasWallet ?? false);
}

function currentLevelKey(member) {
  return member?.levelKey || member?.LevelKey || "standard";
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

function currentLevel(member) {
  return levelCards.value.find((item) => item.key === currentLevelKey(member)) || levelCards.value[0] || null;
}

function levelLabel(member) {
  return currentLevel(member)?.label || "普通会员";
}

function levelBenefits(member) {
  return currentLevel(member)?.benefits || "基础食疗服务";
}

function levelDiscounts(member) {
  return currentLevel(member)?.discounts || [];
}

function promotionIdentity(member) {
  const role = String(member?.promotionRole || member?.PromotionRole || "").trim().toLowerCase();
  if (role === "promoter") return "健康管家";
  if (role === "city_agent") return "城市代理";
  return "普通会员";
}

function promotionStatus(member) {
  const status = String(member?.promotionStatus || member?.PromotionStatus || "").trim().toLowerCase();
  if (status === "active") return "已启用";
  if (status === "pending") return "待审核";
  if (status === "rejected") return "已驳回";
  return "未开通";
}

function candidateRoleLabel(member) {
  const role = String(member?.promotionRole || member?.PromotionRole || "").trim().toLowerCase();
  if (role === "city_agent") return "城市代理";
  if (role === "promoter") return "健康管家";
  return "普通会员";
}

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function formatDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "--";
  const year = date.getFullYear();
  const month = `${date.getMonth() + 1}`.padStart(2, "0");
  const day = `${date.getDate()}`.padStart(2, "0");
  const hour = `${date.getHours()}`.padStart(2, "0");
  const minute = `${date.getMinutes()}`.padStart(2, "0");
  return `${year}-${month}-${day} ${hour}:${minute}`;
}

function formatDateParts(value) {
  if (!value) return { date: "--", time: "" };
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return { date: "--", time: "" };
  const year = date.getFullYear();
  const month = `${date.getMonth() + 1}`.padStart(2, "0");
  const day = `${date.getDate()}`.padStart(2, "0");
  const hour = `${date.getHours()}`.padStart(2, "0");
  const minute = `${date.getMinutes()}`.padStart(2, "0");
  return { date: `${year}-${month}-${day}`, time: `${hour}:${minute}` };
}

function maskPhone(value) {
  const text = String(value || "");
  if (text.length < 7) return text || "--";
  return `${text.slice(0, 3)}****${text.slice(-4)}`;
}

function memberInitial(member) {
  return memberName(member).slice(0, 1) || "会";
}

function memberTags(member) {
  const tags = [];
  if (levelLabel(member)) tags.push(levelLabel(member));
  if (promotionIdentity(member) !== "普通会员") tags.push(promotionIdentity(member));
  if (walletTotalOutAmount(member) > 0) tags.push("高价值");
  if (!hasWallet(member)) tags.push("新用户");
  return tags.slice(0, 4);
}

function memberStatusLabel(member) {
  return hasWallet(member) ? "已开通" : "未开通";
}

function resetMemberFilters() {
  search.value = "";
  levelFilter.value = "all";
  walletStatusFilter.value = "all";
  spendFilter.value = "all";
  cityFilter.value = "all";
  registerStartDate.value = "";
  registerEndDate.value = "";
  activeMemberActionId.value = "";
  pagination.value.page = 1;
  refresh();
}

function selectMemberLevelTab(key) {
  levelFilter.value = key;
  activeMemberActionId.value = "";
}

function toggleMemberActions(member) {
  const id = memberId(member);
  activeMemberActionId.value = activeMemberActionId.value === id ? "" : id;
}

function discountText(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "无折扣";
  return `${(rate / 10).toFixed(rate % 10 === 0 ? 0 : 1)}折`;
}

function discountHint(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "按原价购买";
  return `按原价的 ${rate}% 结算`;
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams({
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });

    if (search.value.trim()) {
      params.set("query", search.value.trim());
    }

    const result = await api(`/api/admin/member-management?${params}`);
    managementData.value = {
      stats: result.stats || result.Stats || { members: 0, walletAccountCount: 0, totalAvailableBalance: 0 },
      members: result.members || result.Members || [],
      membershipLevels: normalizeLevels(result.membershipLevels || result.MembershipLevels || [])
    };
    pagination.value = {
      page: Number(result.pagination?.page || result.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
      totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
    };
  } catch (error) {
    setFeedback(error.message || "加载会员数据失败");
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.value.page = 1;
  refresh();
}

function changePage(page) {
  pagination.value.page = page;
  refresh();
}

function changePageSize(pageSize) {
  pagination.value.page = 1;
  pagination.value.pageSize = pageSize;
  refresh();
}

function openLevelDialog(member, levelKey) {
  if (!member || !levelKey || levelKey === currentLevelKey(member)) return;

  levelDialog.open = true;
  levelDialog.member = member;
  levelDialog.targetLevelKey = levelKey;
  levelDialog.remark = "";
  levelDialog.saving = false;
  levelDialog.error = "";
}

function closeLevelDialog() {
  levelDialog.open = false;
  levelDialog.member = null;
  levelDialog.targetLevelKey = "";
  levelDialog.remark = "";
  levelDialog.saving = false;
  levelDialog.error = "";
}

function targetLevelLabel() {
  return levelCards.value.find((item) => item.key === levelDialog.targetLevelKey)?.label || levelDialog.targetLevelKey || "--";
}

async function submitLevelChange() {
  if (!levelDialog.member || !levelDialog.targetLevelKey) return;

  levelDialog.saving = true;
  levelDialog.error = "";
  try {
    const result = await api(`/api/admin/members/${memberId(levelDialog.member)}/level`, {
      method: "POST",
      body: JSON.stringify({
        levelKey: levelDialog.targetLevelKey,
        remark: levelDialog.remark || "",
        ...adminOperatorPayload()
      })
    });

    const savedMember = result.member || result.Member;
    managementData.value = {
      ...managementData.value,
      members: managementData.value.members.map((item) =>
        memberId(item) === memberId(levelDialog.member)
          ? { ...item, levelKey: savedMember.levelKey || savedMember.LevelKey }
          : item
      )
    };

    setFeedback(`${memberName(levelDialog.member)} 的会员等级已更新`);
    closeLevelDialog();
  } catch (error) {
    levelDialog.error = error.message || "会员等级更新失败";
  } finally {
    levelDialog.saving = false;
  }
}

function openRechargeDialog(member) {
  rechargeDialog.member = member;
  rechargeDialog.amount = "";
  rechargeDialog.remark = "";
  rechargeDialog.error = "";
  rechargeDialog.open = true;
}

function closeRechargeDialog() {
  rechargeDialog.open = false;
  rechargeDialog.member = null;
  rechargeDialog.amount = "";
  rechargeDialog.remark = "";
  rechargeDialog.error = "";
}

async function submitRecharge() {
  if (!rechargeDialog.member) return;

  const amount = Number(rechargeDialog.amount);
  if (!amount || Number.isNaN(amount) || amount <= 0) {
    rechargeDialog.error = "请输入大于 0 的充值金额";
    return;
  }

  rechargeSubmitting.value = true;
  rechargeDialog.error = "";
  try {
    const result = await api("/api/admin/wallets/recharge", {
      method: "POST",
      body: JSON.stringify({
        memberId: memberId(rechargeDialog.member),
        amount,
        remark: rechargeDialog.remark || "",
        ...adminOperatorPayload()
      })
    });

    const wallet = result.wallet || result.Wallet || {};
    managementData.value = {
      ...managementData.value,
      members: managementData.value.members.map((item) =>
        memberId(item) === memberId(rechargeDialog.member)
          ? {
              ...item,
              walletAvailableBalance: Number(wallet.availableBalance || wallet.AvailableBalance || 0),
              walletTotalInAmount: Number(wallet.totalInAmount || wallet.TotalInAmount || 0),
              walletTotalOutAmount: Number(wallet.totalOutAmount || wallet.TotalOutAmount || 0),
              hasWallet: true
            }
          : item
      ),
      stats: {
        ...managementData.value.stats,
        walletAccountCount: Number(managementData.value.stats.walletAccountCount || managementData.value.stats.WalletAccountCount || 0) +
          (hasWallet(rechargeDialog.member) ? 0 : 1),
        totalAvailableBalance:
          Number(managementData.value.stats.totalAvailableBalance || managementData.value.stats.TotalAvailableBalance || 0) + amount
      }
    };

    setFeedback(`${memberName(rechargeDialog.member)} 已完成人工充值`);
    closeRechargeDialog();
  } catch (error) {
    rechargeDialog.error = error.message || "人工充值失败";
  } finally {
    rechargeSubmitting.value = false;
  }
}

async function refreshTransferRecords() {
  if (!transferDialog.member) return;

  transferDialog.loading = true;
  transferDialog.error = "";
  try {
    const params = new URLSearchParams({
      page: String(transferDialog.pagination.page || 1),
      pageSize: String(transferDialog.pagination.pageSize || 20)
    });
    const result = await api(`/api/admin/wallets/${encodeURIComponent(memberId(transferDialog.member))}/transfer-records?${params}`);
    transferDialog.member = result.member || result.Member || transferDialog.member;
    transferDialog.summary = result.summary || result.Summary || {};
    transferDialog.items = result.items || result.Items || [];
    transferDialog.pagination = {
      page: Number(result.pagination?.page || result.Pagination?.Page || transferDialog.pagination.page || 1),
      pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || transferDialog.pagination.pageSize || 20),
      totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
      totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
    };
  } catch (error) {
    transferDialog.error = error.message || "加载结算单转入记录失败";
    transferDialog.items = [];
  } finally {
    transferDialog.loading = false;
  }
}

async function openTransferDialog(member) {
  transferDialog.open = true;
  transferDialog.member = member;
  transferDialog.error = "";
  transferDialog.items = [];
  transferDialog.summary = {};
  transferDialog.pagination = { page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };
  await refreshTransferRecords();
}

function closeTransferDialog() {
  transferDialog.open = false;
  transferDialog.member = null;
  transferDialog.error = "";
  transferDialog.items = [];
  transferDialog.summary = {};
  transferDialog.pagination = { page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };
}

function changeTransferPage(page) {
  transferDialog.pagination.page = page;
  refreshTransferRecords();
}

function changeTransferPageSize(pageSize) {
  transferDialog.pagination.page = 1;
  transferDialog.pagination.pageSize = pageSize;
  refreshTransferRecords();
}

function unwrapRelationMember(item) {
  return item?.member || item?.Member || item || null;
}

function relationReferrer(item) {
  return item?.referrer || item?.Referrer || null;
}

function relationCityAgent(item) {
  return item?.cityAgent || item?.CityAgent || null;
}

function findCandidateById(candidates, id) {
  if (!id) return null;
  return candidates.find((item) => memberId(item) === id) || null;
}

function findCandidateByPhone(candidates, phone) {
  const normalizedPhone = normalizeDigits(phone);
  if (!normalizedPhone) return null;
  return candidates.find((item) => normalizeDigits(memberPhone(item)) === normalizedPhone) || null;
}

async function resetRelationFormFromCurrent() {
  const relationItem = relationDialog.relationItem;
  const currentMember = unwrapRelationMember(relationItem) || relationDialog.member;
  const referrerId = currentMember?.referrerMemberId || currentMember?.ReferrerMemberId || "";
  const cityAgentId = currentMember?.cityAgentMemberId || currentMember?.CityAgentMemberId || "";
  const referrer =
    relationReferrer(relationItem) ||
    findCandidateById(relationReferrerCandidates.value, referrerId);
  const cityAgent =
    relationCityAgent(relationItem) ||
    findCandidateById(relationDialog.cityAgentCandidates, cityAgentId);

  relationDialog.form.referrerPhone = referrer ? memberPhone(referrer) : "";
  relationDialog.form.cityAgentPhone = cityAgent ? memberPhone(cityAgent) : "";
  relationDialog.form.cityName = currentMember?.cityName || currentMember?.CityName || "";
  relationDialog.form.provinceCode = currentMember?.provinceCode || currentMember?.ProvinceCode || "";
  relationDialog.form.cityCode = currentMember?.cityCode || currentMember?.CityCode || "";
  relationDialog.form.districtCode = currentMember?.districtCode || currentMember?.DistrictCode || "";
  if (relationDialog.form.provinceCode) {
    await loadRelationCities(relationDialog.form.provinceCode);
  }
  if (relationDialog.form.cityCode) {
    await loadRelationDistricts(relationDialog.form.cityCode);
  }
  relationDialog.form.remark = "";
  relationDialog.error = "";
}

async function openRelationDialog(member) {
  relationDialog.open = true;
  relationDialog.member = member;
  relationDialog.relationItem = null;
  relationDialog.loading = true;
  relationDialog.saving = false;
  relationDialog.error = "";
  relationDialog.promoterCandidates = [];
  relationDialog.cityAgentCandidates = [];
  relationDialog.form.referrerPhone = "";
  relationDialog.form.cityAgentPhone = "";
  relationDialog.form.cityName = cityName(member) === "未设置" ? "" : cityName(member);
  relationDialog.form.provinceCode = member?.provinceCode || member?.ProvinceCode || "";
  relationDialog.form.cityCode = member?.cityCode || member?.CityCode || "";
  relationDialog.form.districtCode = member?.districtCode || member?.DistrictCode || "";
  relationDialog.form.remark = "";

  try {
    await loadRegionProvinces();
    if (relationDialog.form.provinceCode) {
      await loadRelationCities(relationDialog.form.provinceCode);
    }
    if (relationDialog.form.cityCode) {
      await loadRelationDistricts(relationDialog.form.cityCode);
    }
    const result = await api(`/api/admin/relation-bindings?query=${encodeURIComponent(memberId(member))}`);
    relationDialog.promoterCandidates = result.promoterCandidates || result.PromoterCandidates || [];
    relationDialog.cityAgentCandidates = result.cityAgentCandidates || result.CityAgentCandidates || [];
    const relationItems = result.members || result.Members || [];
    relationDialog.relationItem =
      relationItems.find((item) => memberId(unwrapRelationMember(item)) === memberId(member)) || null;
    relationDialog.member = unwrapRelationMember(relationDialog.relationItem) || member;
    await resetRelationFormFromCurrent();
  } catch (error) {
    relationDialog.error = error.message || "加载推广关系失败";
  } finally {
    relationDialog.loading = false;
  }
}

function closeRelationDialog() {
  relationDialog.open = false;
  relationDialog.member = null;
  relationDialog.relationItem = null;
  relationDialog.loading = false;
  relationDialog.saving = false;
  relationDialog.error = "";
  relationDialog.promoterCandidates = [];
  relationDialog.cityAgentCandidates = [];
  relationDialog.form.referrerPhone = "";
  relationDialog.form.cityAgentPhone = "";
  relationDialog.form.cityName = "";
  relationDialog.form.provinceCode = "";
  relationDialog.form.cityCode = "";
  relationDialog.form.districtCode = "";
  relationDialog.form.remark = "";
  regionOptions.relationCities = [];
  regionOptions.relationDistricts = [];
}

async function submitRelationBinding() {
  if (!relationDialog.member) return;
  if (relationDialog.loading || relationDialog.saving) return;
  if (relationReferrerError.value || relationCityAgentError.value) {
    relationDialog.error = relationReferrerError.value || relationCityAgentError.value;
    return;
  }

  relationDialog.saving = true;
  relationDialog.error = "";
  try {
    await api(`/api/admin/relation-bindings/${memberId(relationDialog.member)}`, {
      method: "POST",
      body: JSON.stringify({
        referrerMemberId: normalizeDigits(relationDialog.form.referrerPhone) ? memberId(matchedReferrer.value) : null,
        cityAgentMemberId: normalizeDigits(relationDialog.form.cityAgentPhone) ? memberId(matchedCityAgent.value) : null,
        cityName: relationSelectedCityName() || relationDialog.form.cityName || null,
        provinceCode: relationDialog.form.provinceCode || null,
        cityCode: relationDialog.form.cityCode || null,
        districtCode: relationDialog.form.districtCode || null,
        remark: relationDialog.form.remark || "",
        ...adminOperatorPayload()
      })
    });
    setFeedback(`${memberName(relationDialog.member)} 的推广关系已更新`);
    closeRelationDialog();
    await refresh();
  } catch (error) {
    relationDialog.error = error.message || "推广关系更新失败";
  } finally {
    relationDialog.saving = false;
  }
}

watch(
  () => relationDialog.form.provinceCode,
  async (provinceCode) => {
    relationDialog.form.cityCode = "";
    relationDialog.form.districtCode = "";
    await loadRelationCities(provinceCode);
  }
);

watch(
  () => relationDialog.form.cityCode,
  async (cityCode) => {
    relationDialog.form.districtCode = "";
    await loadRelationDistricts(cityCode);
  }
);

onMounted(async () => {
  await loadRegionProvinces();
  await refresh();
});
</script>

<template>
  <div class="member-management-page">
    <section class="member-console">
      <nav class="member-level-tabs" aria-label="会员等级筛选">
        <button
          v-for="tab in memberLevelTabs"
          :key="tab.key"
          type="button"
          :class="{ active: levelFilter === tab.key }"
          @click="selectMemberLevelTab(tab.key)"
        >
          {{ tab.label }} <span>({{ tab.count }})</span>
        </button>
      </nav>

      <div class="member-filter-bar">
        <label class="date-range-field">
          <span>注册时间</span>
          <input v-model="registerStartDate" type="date" />
          <i>-</i>
          <input v-model="registerEndDate" type="date" />
        </label>
        <label>
          <span>会员等级</span>
          <select v-model="levelFilter">
            <option value="all">全部</option>
            <option v-for="level in levelCards" :key="level.key" :value="level.key">{{ level.label }}</option>
          </select>
        </label>
        <label>
          <span>会员状态</span>
          <select v-model="walletStatusFilter">
            <option value="all">全部</option>
            <option value="opened">已开通</option>
            <option value="unopened">未开通</option>
          </select>
        </label>
        <label>
          <span>消费金额</span>
          <select v-model="spendFilter">
            <option value="all">全部</option>
            <option value="spent">有消费</option>
            <option value="unspent">无消费</option>
          </select>
        </label>
        <label>
          <span>所在城市</span>
          <select v-model="cityFilter">
            <option value="all">全部</option>
            <option v-for="city in cityOptions" :key="city" :value="city">{{ city }}</option>
          </select>
        </label>
        <button class="member-reset-button" type="button" @click="resetMemberFilters">重置</button>
        <button class="member-search-button" type="button" :disabled="loading" @click="handleSearch">
          {{ loading ? "查询中" : "查询" }}
        </button>
      </div>

      <div class="member-search-row">
        <input v-model="search" placeholder="搜索会员姓名、手机号、会员编号、城市" @keyup.enter="handleSearch" />
      </div>

      <div class="member-stats-row">
        <article class="member-stat-card"><i>♙</i><span>会员总数</span><strong>{{ memberSummaryStats.total }}</strong><small>当前筛选 {{ filteredMembers.length }}</small></article>
        <article class="member-stat-card"><i>＋</i><span>今日新增</span><strong>{{ memberSummaryStats.todayNew }}</strong><small>较昨日 ↑ 0</small></article>
        <article class="member-stat-card"><i>♕</i><span>已开通会员</span><strong>{{ memberSummaryStats.opened }}</strong><small>占比 {{ memberSummaryStats.total ? Math.round(memberSummaryStats.opened / memberSummaryStats.total * 100) : 0 }}%</small></article>
        <article class="member-stat-card"><i>♨</i><span>活跃会员</span><strong>{{ memberSummaryStats.active }}</strong><small>有消费记录</small></article>
        <article class="member-stat-card"><i>♮</i><span>沉默会员</span><strong>{{ memberSummaryStats.silent }}</strong><small>暂无消费</small></article>
        <article class="member-stat-card"><i>▣</i><span>会员总消费</span><strong>{{ formatCurrency(memberSummaryStats.totalSpend) }}</strong><small>累计消费金额</small></article>
      </div>

      <div class="member-table-shell">
        <div class="member-table-head">
          <span>会员信息</span>
          <span>食养标签</span>
          <span>消费信息</span>
          <span>会员状态</span>
          <span>注册时间</span>
          <span>最近行为</span>
          <span>操作</span>
        </div>

        <div v-if="filteredMembers.length" class="member-table-body">
          <article v-for="member in filteredMembers" :key="memberId(member)" class="member-table-row">
            <div class="member-cell member-info-cell">
              <div class="member-avatar">{{ memberInitial(member) }}</div>
              <div>
                <strong>{{ memberName(member) }}</strong>
                <p>{{ maskPhone(memberPhone(member)) }} · {{ cityName(member) }}</p>
              </div>
            </div>

            <div class="member-cell member-tags-cell">
              <span v-for="tag in memberTags(member)" :key="`${memberId(member)}-${tag}`">{{ tag }}</span>
              <em v-if="memberTags(member).length < 2">+{{ Math.max(1, levelDiscounts(member).length - memberTags(member).length) }}</em>
            </div>

            <div class="member-cell member-spend-cell">
              <p>累计消费：<strong>{{ formatCurrency(walletTotalOutAmount(member)) }}</strong></p>
              <p>最近消费：<span>{{ walletTotalOutAmount(member) > 0 ? formatDateParts(memberCreatedAt(member)).date : "--" }}</span></p>
              <p>消费次数：<span>{{ memberSpendCount(member) }}</span></p>
            </div>

            <div class="member-cell member-status-cell">
              <span :class="{ unopened: !hasWallet(member) }">{{ memberStatusLabel(member) }}</span>
            </div>

            <div class="member-cell member-time-cell">
              <strong>{{ formatDateParts(memberCreatedAt(member)).date }}</strong>
              <span>{{ formatDateParts(memberCreatedAt(member)).time }}</span>
            </div>

            <div class="member-cell member-behavior-cell">
              <p>最近浏览：{{ walletTotalOutAmount(member) > 0 ? "四季养生" : "--" }}</p>
              <p>最近咨询：{{ promotionStatus(member) }}</p>
            </div>

            <div class="member-cell member-action-cell">
              <button type="button" @click="emit('open-member-profile', memberId(member))">查看详情</button>
              <button type="button" @click="emit('open-member-profile', memberId(member))">食养方案</button>
              <div class="member-more-wrap">
                <button class="member-more-button" type="button" @click="toggleMemberActions(member)">...</button>
                <div v-if="activeMemberActionId === memberId(member)" class="member-action-menu">
                  <button type="button" @click="openRechargeDialog(member); activeMemberActionId = ''">人工充值</button>
                  <button type="button" @click="openTransferDialog(member); activeMemberActionId = ''">结算单转入记录</button>
                  <button type="button" @click="openRelationDialog(member); activeMemberActionId = ''">调整推广关系</button>
                  <label>
                    <span>会员等级设置</span>
                    <select :value="currentLevelKey(member)" @change="openLevelDialog(member, $event.target.value); activeMemberActionId = ''">
                      <option v-for="level in levelCards" :key="level.key" :value="level.key">{{ level.label }}</option>
                    </select>
                  </label>
                </div>
              </div>
            </div>
          </article>
        </div>

        <div v-else class="empty-box">暂无符合条件的会员</div>

        <PaginationBar
          :page="pagination.page"
          :page-size="pagination.pageSize"
          :total-count="pagination.totalCount"
          :total-pages="pagination.totalPages"
          @change-page="changePage"
          @change-page-size="changePageSize"
        />
      </div>
    </section>

    <div v-if="rechargeDialog.open" class="modal-mask" @click.self="closeRechargeDialog">
      <section class="modal-card">
        <div class="modal-head">
          <div>
            <div class="panel-kicker">人工充值</div>
            <h3>为会员钱包直接入账</h3>
          </div>
          <button class="ghost icon-button" @click="closeRechargeDialog">关闭</button>
        </div>

        <div class="modal-member-card">
          <div>
            <strong>{{ memberName(rechargeDialog.member) }}</strong>
            <p>{{ memberPhone(rechargeDialog.member) }} · {{ memberCode(rechargeDialog.member) }}</p>
          </div>
          <div class="wallet-current">
            <span>当前余额</span>
            <strong>{{ formatCurrency(walletAvailableBalance(rechargeDialog.member)) }}</strong>
          </div>
        </div>

        <div class="modal-form">
          <label>
            <span>充值金额</span>
            <input v-model="rechargeDialog.amount" type="number" min="0" step="0.01" placeholder="请输入充值金额" />
          </label>
          <label>
            <span>充值备注</span>
            <textarea v-model="rechargeDialog.remark" rows="4" placeholder="例如：后台补贴、活动赠送、人工调账"></textarea>
          </label>
        </div>

        <div v-if="rechargeDialog.error" class="error-box">{{ rechargeDialog.error }}</div>

        <div class="modal-actions">
          <button class="ghost" :disabled="rechargeSubmitting" @click="closeRechargeDialog">取消</button>
          <button class="primary" :disabled="rechargeSubmitting" @click="submitRecharge">
            {{ rechargeSubmitting ? "充值中..." : "确认充值" }}
          </button>
        </div>
      </section>
    </div>

    <div v-if="levelDialog.open" class="modal-mask" @click.self="closeLevelDialog">
      <section class="modal-card">
        <div class="modal-head">
          <div>
            <div class="panel-kicker">会员等级变更</div>
            <h3>确认调整会员等级</h3>
          </div>
          <button class="ghost icon-button" @click="closeLevelDialog">关闭</button>
        </div>

        <div class="modal-member-card">
          <div>
            <strong>{{ memberName(levelDialog.member) }}</strong>
            <p>{{ memberPhone(levelDialog.member) }} · {{ memberCode(levelDialog.member) }}</p>
          </div>
          <div class="wallet-current">
            <span>等级变化</span>
            <strong>{{ levelLabel(levelDialog.member) }} → {{ targetLevelLabel() }}</strong>
          </div>
        </div>

        <div class="modal-form">
          <label>
            <span>变更备注</span>
            <textarea v-model="levelDialog.remark" rows="4" placeholder="例如：线下核验通过、运营调整、会员补录"></textarea>
          </label>
        </div>

        <div v-if="levelDialog.error" class="error-box">{{ levelDialog.error }}</div>

        <div class="modal-actions">
          <button class="ghost" :disabled="levelDialog.saving" @click="closeLevelDialog">取消</button>
          <button class="primary" :disabled="levelDialog.saving" @click="submitLevelChange">
            {{ levelDialog.saving ? "保存中..." : "确认变更" }}
          </button>
        </div>
      </section>
    </div>

    <div v-if="transferDialog.open" class="modal-mask" @click.self="closeTransferDialog">
      <section class="modal-card transfer-modal-card">
        <div class="modal-head">
          <div>
            <div class="panel-kicker">结算单转入记录</div>
            <h3>查看会员钱包转入明细</h3>
          </div>
          <button class="ghost icon-button" @click="closeTransferDialog">关闭</button>
        </div>

        <div class="modal-member-card">
          <div>
            <strong>{{ memberName(transferDialog.member) }}</strong>
            <p>{{ memberPhone(transferDialog.member) }} · {{ memberCode(transferDialog.member) }}</p>
          </div>
          <div class="wallet-current">
            <span>当前余额</span>
            <strong>{{ formatCurrency(transferDialog.summary.availableBalance ?? transferDialog.summary.AvailableBalance ?? walletAvailableBalance(transferDialog.member)) }}</strong>
          </div>
        </div>

        <div v-if="transferDialog.error" class="error-box">{{ transferDialog.error }}</div>

        <div v-if="transferDialog.loading" class="empty-box">正在加载结算单转入记录...</div>
        <div v-else-if="transferDialog.items.length" class="transfer-list">
          <article v-for="item in transferDialog.items" :key="item.id || item.Id" class="transfer-record-card">
            <div>
              <span>结算单号</span>
              <strong>{{ item.settlementId || item.SettlementId || "--" }}</strong>
            </div>
            <div>
              <span>转入金额</span>
              <strong>{{ formatCurrency(item.amount || item.Amount || 0) }}</strong>
            </div>
            <div>
              <span>转入时间</span>
              <strong>{{ formatDateTime(item.createdAt || item.CreatedAt) }}</strong>
            </div>
            <div>
              <span>转入流水</span>
              <strong>{{ item.walletTransactionId || item.WalletTransactionId || item.id || item.Id || "--" }}</strong>
            </div>
          </article>
        </div>
        <div v-else class="empty-box">暂无结算单转入记录</div>

        <PaginationBar
          :page="transferDialog.pagination.page"
          :page-size="transferDialog.pagination.pageSize"
          :total-count="transferDialog.pagination.totalCount"
          :total-pages="transferDialog.pagination.totalPages"
          @change-page="changeTransferPage"
          @change-page-size="changeTransferPageSize"
        />
      </section>
    </div>

    <div v-if="relationDialog.open" class="modal-mask" @click.self="closeRelationDialog">
      <section class="modal-card relation-modal-card">
        <div class="modal-head">
          <div>
            <div class="panel-kicker">调整推广关系</div>
            <h3>用手机号确认推荐人和城市代理</h3>
          </div>
          <button class="ghost icon-button" @click="closeRelationDialog">关闭</button>
        </div>

        <div class="modal-member-card">
          <div>
            <strong>{{ memberName(relationDialog.member) }}</strong>
            <p>{{ memberPhone(relationDialog.member) }} · {{ memberCode(relationDialog.member) }}</p>
          </div>
          <div class="relation-member-meta">
            <span>{{ promotionIdentity(relationDialog.member) }}</span>
            <strong>{{ cityName(relationDialog.member) }}</strong>
          </div>
        </div>

        <div v-if="relationDialog.loading" class="empty-box">正在加载推广关系数据...</div>

        <template v-else>
          <div class="relation-form-grid">
            <label class="modal-field">
              <span>推荐人手机号</span>
              <input
                v-model="relationDialog.form.referrerPhone"
                placeholder="请输入健康管家或城市代理手机号，留空表示不绑定"
              />
            </label>
            <div
              v-if="relationDialog.form.referrerPhone"
              :class="['relation-match-box', { error: relationReferrerError }]"
            >
              <template v-if="relationReferrerError">{{ relationReferrerError }}</template>
              <template v-else>
                已识别：{{ memberName(matchedReferrer) }} / {{ memberPhone(matchedReferrer) }} / {{ candidateRoleLabel(matchedReferrer) }}
              </template>
            </div>
            <div v-else class="relation-empty-hint">留空保存后，将解除直属推荐人绑定。</div>

            <label class="modal-field">
              <span>城市代理手机号</span>
              <input
                v-model="relationDialog.form.cityAgentPhone"
                placeholder="请输入城市代理手机号，留空表示不绑定"
              />
            </label>
            <div
              v-if="relationDialog.form.cityAgentPhone"
              :class="['relation-match-box', { error: relationCityAgentError }]"
            >
              <template v-if="relationCityAgentError">{{ relationCityAgentError }}</template>
              <template v-else>
                已识别：{{ memberName(matchedCityAgent) }} / {{ memberPhone(matchedCityAgent) }} / {{ cityName(matchedCityAgent) }}
              </template>
            </div>
            <div v-else class="relation-empty-hint">留空保存后，将解除城市代理绑定。</div>

            <label class="modal-field">
              <span>所属地区</span>
              <div class="region-select-grid admin-region-select-grid">
                <select v-model="relationDialog.form.provinceCode">
                  <option value="">请选择省份</option>
                  <option v-for="item in regionOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
                </select>
                <select v-model="relationDialog.form.cityCode" :disabled="!relationDialog.form.provinceCode">
                  <option value="">请选择城市</option>
                  <option v-for="item in regionOptions.relationCities" :key="item.code" :value="item.code">{{ item.name }}</option>
                </select>
                <select v-model="relationDialog.form.districtCode" :disabled="!relationDialog.form.cityCode">
                  <option value="">请选择区县（可选）</option>
                  <option v-for="item in regionOptions.relationDistricts" :key="item.code" :value="item.code">{{ item.name }}</option>
                </select>
              </div>
            </label>
            <label class="modal-field">
              <span>调整备注</span>
              <textarea
                v-model="relationDialog.form.remark"
                rows="4"
                placeholder="例如：会员主动申请、后台核实后调整、代理归属修正"
              ></textarea>
            </label>
          </div>

          <div class="relation-snapshot-card">
            <span>当前关系快照</span>
            <div class="relation-snapshot-grid">
              <strong>当前推荐人：{{ memberName(relationReferrer(relationDialog.relationItem)) }}</strong>
              <strong>当前城市代理：{{ memberName(relationCityAgent(relationDialog.relationItem)) }}</strong>
              <strong>当前城市：{{ cityName(relationDialog.member) }}</strong>
            </div>
          </div>
        </template>

        <div v-if="relationDialog.error" class="error-box">{{ relationDialog.error }}</div>

        <div class="modal-actions">
          <button class="ghost" :disabled="relationDialog.loading || relationDialog.saving" @click="resetRelationFormFromCurrent">
            恢复当前值
          </button>
          <button
            class="primary"
            :disabled="relationDialog.loading || relationDialog.saving || Boolean(relationReferrerError || relationCityAgentError)"
            @click="submitRelationBinding"
          >
            {{ relationDialog.saving ? "保存中..." : "保存推广关系" }}
          </button>
        </div>
      </section>
    </div>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.member-management-page,
.stats-grid,
.member-row-list,
.discount-inline-list {
  display: grid;
  gap: 16px;
}

.hero-card,
.panel-card,
.stat-card,
.member-row-card,
.modal-card,
.discount-inline-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card,
.member-row-card,
.modal-card {
  padding: 22px;
}

.hero-card {
  display: grid;
  gap: 18px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 30%),
    linear-gradient(160deg, rgba(255, 255, 255, 0.96), rgba(248, 250, 252, 0.96));
}

.hero-copy h2,
.panel-head h3,
.modal-head h3 {
  margin: 8px 0 10px;
  color: #0f172a;
}

.hero-copy h2 {
  font-size: 32px;
}

.hero-copy p,
.member-inline-meta,
.feedback,
.wallet-submeta,
.wallet-block small,
.benefit-copy,
.discount-inline-card small,
.modal-member-card p {
  color: #64748b;
  line-height: 1.7;
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-actions {
  display: grid;
  grid-template-columns: minmax(280px, 1fr) auto;
  gap: 12px;
}

input,
select,
textarea {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 12px 14px;
  background: #f8fafc;
  color: #0f172a;
  font-size: 15px;
  font-family: inherit;
}

textarea {
  resize: vertical;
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

.wide-button {
  width: 100%;
}

.feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
}

.stats-grid {
  grid-template-columns: repeat(5, minmax(0, 1fr));
}

.stat-card {
  padding: 16px;
}

.stat-card span {
  display: block;
  color: #64748b;
  font-size: 13px;
}

.stat-card strong,
.member-name,
.wallet-main strong,
.wallet-current strong,
.info-line strong {
  display: block;
  margin-top: 8px;
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.panel-head,
.modal-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.member-row-card {
  display: grid;
  grid-template-columns: minmax(220px, 1.7fr) minmax(220px, 1.4fr) minmax(220px, 1.3fr) minmax(180px, 0.9fr) minmax(260px, 1.8fr);
  gap: 18px;
  align-items: stretch;
  background:
    radial-gradient(circle at top right, rgba(219, 234, 254, 0.44), transparent 26%),
    linear-gradient(180deg, #ffffff, #f8fbff);
}

.member-block {
  min-width: 0;
  display: grid;
  gap: 10px;
}

.member-base,
.member-status,
.wallet-block,
.action-block,
.level-block {
  padding: 16px;
  border-radius: 24px;
  background: rgba(248, 250, 252, 0.8);
  border: 1px solid #e2e8f0;
}

.member-name-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 10px;
}

.member-inline-meta,
.wallet-submeta {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 14px;
}

.info-line {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}

.info-line span,
.wallet-main span,
.level-select-box span,
.modal-form label span,
.wallet-current span {
  font-size: 13px;
  font-weight: 700;
  color: #64748b;
}

.wallet-main {
  display: grid;
  gap: 4px;
}

.action-block {
  align-content: center;
}

.level-select-box {
  display: grid;
  gap: 8px;
}

.benefit-copy {
  font-size: 13px;
}

.discount-inline-list {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}

.discount-inline-card {
  padding: 14px;
  background: #ffffff;
}

.discount-inline-card span,
.discount-inline-card small {
  display: block;
  color: #64748b;
}

.discount-inline-card strong {
  display: block;
  margin-top: 6px;
  color: #0f172a;
  font-size: 18px;
  font-weight: 800;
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
  background: #f8fafc;
  color: #334155;
}

.status-chip.soft {
  background: #eff6ff;
  color: #1d4ed8;
}

.empty-box {
  display: grid;
  place-items: center;
  min-height: 180px;
  border: 1px dashed #cbd5e1;
  border-radius: 24px;
  background: #f8fafc;
  color: #64748b;
  text-align: center;
  padding: 20px;
}

.modal-mask {
  position: fixed;
  inset: 0;
  background: rgba(15, 23, 42, 0.34);
  display: grid;
  place-items: center;
  padding: 24px;
  z-index: 50;
}

.modal-card {
  width: min(560px, 100%);
  display: grid;
  gap: 18px;
}

.transfer-modal-card {
  width: min(920px, 100%);
  max-height: calc(100vh - 48px);
  overflow: auto;
}

.relation-modal-card {
  width: min(820px, 100%);
  max-height: calc(100vh - 48px);
  overflow: auto;
}

.icon-button {
  white-space: nowrap;
}

.modal-member-card {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 16px 18px;
  border-radius: 22px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
}

.modal-member-card strong {
  font-size: 20px;
  color: #0f172a;
}

.wallet-current {
  text-align: right;
}

.relation-member-meta {
  text-align: right;
}

.relation-member-meta span {
  display: block;
  color: #64748b;
  font-size: 13px;
  font-weight: 800;
}

.relation-member-meta strong {
  display: block;
  margin-top: 6px;
  color: #0f172a;
  font-size: 18px;
}

.modal-form {
  display: grid;
  gap: 14px;
}

.modal-form label {
  display: grid;
  gap: 8px;
}

.relation-form-grid {
  display: grid;
  gap: 12px;
}

.modal-field {
  display: grid;
  gap: 8px;
}

.modal-field span {
  font-size: 13px;
  font-weight: 800;
  color: #64748b;
}

.admin-region-select-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}

.admin-region-select-grid select:disabled {
  color: #94a3b8;
  background: #f8fafc;
}

.relation-match-box,
.relation-empty-hint,
.relation-snapshot-card {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 800;
  line-height: 1.7;
}

.relation-match-box.error {
  background: #fef2f2;
  color: #b91c1c;
}

.relation-empty-hint {
  background: #f8fafc;
  color: #64748b;
  font-weight: 700;
}

.relation-snapshot-card {
  display: grid;
  gap: 10px;
  background: #f8fafc;
  color: #0f172a;
}

.relation-snapshot-card > span {
  color: #64748b;
  font-size: 13px;
  font-weight: 800;
}

.relation-snapshot-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}

.relation-snapshot-grid strong {
  padding: 12px;
  border-radius: 14px;
  background: #ffffff;
  color: #0f172a;
  font-size: 14px;
  word-break: break-all;
}

.error-box {
  padding: 12px 14px;
  border-radius: 16px;
  background: #fef2f2;
  color: #b91c1c;
  font-weight: 700;
}

.modal-actions {
  display: flex;
  justify-content: flex-end;
  gap: 12px;
}

.transfer-list {
  display: grid;
  gap: 12px;
}

.transfer-record-card {
  display: grid;
  grid-template-columns: 1.3fr 1fr 1.2fr 1.5fr;
  gap: 14px;
  padding: 16px;
  border-radius: 20px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
}

.transfer-record-card span {
  display: block;
  color: #64748b;
  font-size: 13px;
  font-weight: 700;
}

.transfer-record-card strong {
  display: block;
  margin-top: 6px;
  color: #0f172a;
  font-size: 16px;
  font-weight: 900;
  word-break: break-all;
}

@media (max-width: 1680px) {
  .stats-grid {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .member-row-card {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .level-block {
    grid-column: 1 / -1;
  }
}

@media (max-width: 1180px) {
  .hero-actions,
  .stats-grid,
  .member-row-card,
  .discount-inline-list,
  .transfer-record-card {
    grid-template-columns: 1fr;
  }

  .member-name-row,
  .panel-head,
  .modal-head,
  .modal-member-card {
    flex-direction: column;
    align-items: flex-start;
  }

  .wallet-current,
  .relation-member-meta {
    text-align: left;
  }

  .relation-snapshot-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 760px) {
  .modal-actions {
    flex-direction: column-reverse;
  }

  .modal-actions button {
    width: 100%;
  }
}

.member-management-page {
  color: #2a211b;
}

.member-console {
  overflow: visible;
  border: 1px solid #f2e7dc;
  border-radius: 14px;
  background: #fff;
  box-shadow: 0 12px 30px rgba(84, 55, 34, 0.06);
}

.member-level-tabs {
  display: flex;
  gap: 14px;
  align-items: center;
  padding: 16px 20px 14px;
  border-bottom: 1px solid #f0e7df;
}

.member-level-tabs button {
  min-width: 132px;
  height: 44px;
  border: 1px solid #f0e4da;
  border-radius: 8px;
  background: #fff;
  color: #6b5b50;
  box-shadow: 0 8px 18px rgba(72, 48, 31, 0.04);
}

.member-level-tabs button.active {
  border-color: #ffd8c4;
  background: #fff1e8;
  color: #ff5a1f;
}

.member-filter-bar {
  display: grid;
  grid-template-columns: 250px 170px 170px 170px 170px 78px 82px;
  gap: 14px;
  align-items: center;
  padding: 18px 20px 12px;
}

.member-filter-bar label {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr);
  gap: 9px;
  align-items: center;
  color: #8b7b70;
  font-size: 13px;
  font-weight: 800;
}

.member-filter-bar input,
.member-filter-bar select,
.member-search-row input,
.member-action-menu select {
  height: 38px;
  border: 1px solid #eadfd5;
  border-radius: 7px;
  padding: 0 12px;
  background: #fff;
  color: #2a211b;
  font-size: 14px;
}

.date-range-field {
  grid-template-columns: auto 1fr auto 1fr !important;
}

.date-range-field i {
  color: #a99b91;
  font-style: normal;
}

.member-reset-button,
.member-search-button {
  height: 38px;
  border: 0;
  border-radius: 7px;
  padding: 0 14px;
  font-size: 14px;
}

.member-reset-button {
  background: #f8f2ed;
  color: #6f5d50;
}

.member-search-button {
  background: linear-gradient(135deg, #ff7a2b, #f45116);
  color: #fff;
}

.member-search-row {
  padding: 0 20px 18px;
}

.member-stats-row {
  display: grid;
  grid-template-columns: repeat(6, minmax(0, 1fr));
  gap: 14px;
  padding: 0 20px 20px;
}

.member-stat-card {
  position: relative;
  min-height: 104px;
  padding: 18px 16px 14px 60px;
  border: 1px solid #eee1d5;
  border-radius: 9px;
  background: #fff;
  box-shadow: 0 8px 18px rgba(72, 48, 31, 0.04);
}

.member-stat-card i {
  position: absolute;
  left: 18px;
  top: 20px;
  display: grid;
  place-items: center;
  width: 34px;
  height: 34px;
  border-radius: 50%;
  background: #fff3e8;
  color: #d98a38;
  font-style: normal;
  font-size: 18px;
}

.member-stat-card span,
.member-stat-card small {
  display: block;
  color: #8d7e73;
  font-size: 13px;
}

.member-stat-card strong {
  display: block;
  margin: 8px 0 7px;
  color: #2a211b;
  font-size: 27px;
  line-height: 1;
}

.member-table-shell {
  position: relative;
  border-top: 1px solid #f0e7df;
}

.member-table-head,
.member-table-row {
  display: grid;
  grid-template-columns: 1.45fr 1.2fr 1.25fr 0.8fr 0.9fr 1.05fr 1.08fr;
  align-items: center;
}

.member-table-head {
  min-height: 46px;
  padding: 0 20px;
  background: linear-gradient(180deg, #fbf8f5, #f7f0ea);
  color: #8a7b70;
  font-size: 13px;
  font-weight: 900;
}

.member-table-row {
  position: relative;
  min-height: 104px;
  padding: 0 20px;
  border-bottom: 1px solid #f0e7df;
  background: #fff;
}

.member-cell {
  min-width: 0;
  padding-right: 14px;
}

.member-info-cell {
  display: grid;
  grid-template-columns: 44px minmax(0, 1fr);
  gap: 12px;
  align-items: center;
}

.member-avatar {
  display: grid;
  place-items: center;
  width: 42px;
  height: 42px;
  border-radius: 50%;
  background: linear-gradient(135deg, #ffe3ca, #d18a3b);
  color: #7a3a0c;
  font-weight: 900;
}

.member-info-cell strong,
.member-spend-cell strong,
.member-time-cell strong {
  color: #2b221c;
  font-size: 15px;
  font-weight: 900;
}

.member-info-cell p,
.member-spend-cell p,
.member-time-cell span,
.member-behavior-cell p {
  margin: 4px 0 0;
  color: #77685e;
  font-size: 13px;
  line-height: 1.55;
}

.member-tags-cell {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.member-tags-cell span,
.member-tags-cell em {
  padding: 5px 9px;
  border-radius: 999px;
  background: #fff0df;
  color: #9a5524;
  font-size: 12px;
  font-style: normal;
  font-weight: 800;
}

.member-tags-cell span:nth-child(2n) {
  background: #edf8ed;
  color: #198754;
}

.member-status-cell span {
  display: inline-flex;
  padding: 5px 10px;
  border-radius: 999px;
  background: #dcfce7;
  color: #16a34a;
  font-size: 12px;
  font-weight: 900;
}

.member-status-cell span.unopened {
  background: #fff0df;
  color: #ff5a1f;
}

.member-action-cell {
  position: relative;
  display: grid;
  grid-template-columns: 76px 76px 34px;
  gap: 8px;
  align-items: center;
}

.member-action-cell > button,
.member-more-button,
.member-action-menu button {
  min-height: 32px;
  border: 1px solid #eadfd5;
  border-radius: 7px;
  background: #fff;
  color: #4b3e35;
  font-size: 12px;
  font-weight: 900;
  box-shadow: none;
}

.member-more-button {
  width: 34px;
  padding: 0;
}

.member-more-wrap {
  position: relative;
}

.member-action-menu {
  position: absolute;
  right: 0;
  top: 38px;
  z-index: 30;
  display: grid;
  gap: 8px;
  width: 190px;
  padding: 10px;
  border: 1px solid #eadfd5;
  border-radius: 10px;
  background: #fff;
  box-shadow: 0 16px 32px rgba(72, 48, 31, 0.15);
}

.member-action-menu label {
  display: grid;
  gap: 6px;
  color: #8a7b70;
  font-size: 12px;
  font-weight: 800;
}

@media (max-width: 1500px) {
  .member-filter-bar {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .member-stats-row {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .member-table-shell {
    overflow-x: auto;
  }

  .member-table-head,
  .member-table-row {
    min-width: 1180px;
  }
}
</style>
