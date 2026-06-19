<script setup>
import QRCode from "qrcode";
import { computed, onMounted, reactive, ref, watch } from "vue";
import { api } from "./services/api";

const routes = new Set(["/", "/login", "/apply", "/invite-code", "/commissions", "/points", "/settlements", "/wallet"]);
const member = ref(null);
const currentPath = ref(normalizePath(window.location.pathname));
const busy = ref(false);
const loading = ref(false);
const feedback = ref("");
const inviteQrCodeDataUrl = ref("");
const loginRedirectPath = ref("/");

const loginForm = reactive({
  phone: "",
  password: ""
});

const promotionForm = reactive({
  provinceCode: "",
  cityCode: "",
  districtCode: "",
  reason: ""
});

const regions = reactive({
  provinces: [],
  cities: [],
  districts: []
});

const promotionData = ref({
  member: null,
  settings: null,
  applications: [],
  settlements: [],
  summary: {},
  inviteCode: "",
  inviteRegisterUrl: ""
});

const commissionData = ref({
  summary: { frozenAmount: 0, settleableAmount: 0, settledAmount: 0 },
  records: []
});

const pointData = ref({
  summary: { totalPoints: 0, recordCount: 0 },
  records: []
});

const walletData = ref({
  summary: { availableBalance: 0, totalInAmount: 0, totalOutAmount: 0 },
  transferableSettlements: [],
  recentTransactions: []
});

const activeMemberId = computed(() => member.value?.id || member.value?.Id || "");
const dashboardMember = computed(() => promotionData.value.member || member.value || {});
const promotionRole = computed(() => String(dashboardMember.value?.promotionRole || dashboardMember.value?.PromotionRole || "normal_user").toLowerCase());
const promotionStatus = computed(() => String(dashboardMember.value?.promotionStatus || dashboardMember.value?.PromotionStatus || "inactive").toLowerCase());
const hasPromotionIdentity = computed(() => ["promoter", "city_agent"].includes(promotionRole.value));
const promotionRoleLabel = computed(() => roleLabel(promotionRole.value));
const promotionStatusLabel = computed(() => statusLabel(promotionStatus.value));
const inviteCode = computed(() => promotionData.value.inviteCode || "");
const inviteRegisterUrl = computed(() => promotionData.value.inviteRegisterUrl || "");
const directMembers = computed(() => Number(promotionData.value.summary?.directMembers || promotionData.value.summary?.DirectMembers || 0));
const cityMembers = computed(() => Number(promotionData.value.summary?.cityMembers || promotionData.value.summary?.CityMembers || 0));
const latestPromoterApplication = computed(() =>
  (promotionData.value.applications || []).find((item) =>
    String(item.applicationType || item.ApplicationType || "").toLowerCase() === "promoter"
  ) || null
);
const latestPromoterStatus = computed(() =>
  String(latestPromoterApplication.value?.status || latestPromoterApplication.value?.Status || promotionStatus.value || "inactive").toLowerCase()
);
const canSubmitPromotionApplication = computed(() => latestPromoterStatus.value !== "pending");
const selectedCityName = computed(() => findRegionName(regions.cities, promotionForm.cityCode));
const navItems = [
  { path: "/", label: "概览" },
  { path: "/invite-code", label: "邀请码" },
  { path: "/commissions", label: "红包" },
  { path: "/points", label: "积分" },
  { path: "/settlements", label: "结算" },
  { path: "/wallet", label: "钱包" }
];

function normalizePath(path) {
  const clean = String(path || "/").split(/[?#]/)[0] || "/";
  return routes.has(clean) ? clean : "/";
}

function navigate(path) {
  const nextPath = normalizePath(path);
  currentPath.value = nextPath;
  window.history.pushState({}, "", nextPath);
  void loadForRoute(nextPath);
}

function showMessage(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) feedback.value = "";
  }, 2600);
}

function normalizeRegionItems(payload) {
  const items = Array.isArray(payload) ? payload : payload?.items || payload?.Items || [];
  return items.map((item) => ({
    code: item.code || item.Code || "",
    name: item.name || item.Name || ""
  })).filter((item) => item.code && item.name);
}

function findRegionName(items, code) {
  return (items || []).find((item) => String(item.code) === String(code))?.name || "";
}

async function loadProvinces() {
  if (regions.provinces.length) return;
  regions.provinces = normalizeRegionItems(await api("/api/regions/provinces"));
}

async function loadCities(provinceCode) {
  regions.cities = [];
  regions.districts = [];
  if (!provinceCode) return;
  regions.cities = normalizeRegionItems(await api(`/api/regions/cities?provinceCode=${encodeURIComponent(provinceCode)}`));
}

async function loadDistricts(cityCode) {
  regions.districts = [];
  if (!cityCode) return;
  regions.districts = normalizeRegionItems(await api(`/api/regions/districts?cityCode=${encodeURIComponent(cityCode)}`));
}

async function hydratePromotionForm() {
  await loadProvinces();
  const source = latestPromoterApplication.value || dashboardMember.value || {};
  promotionForm.provinceCode = source.provinceCode || source.ProvinceCode || "";
  if (promotionForm.provinceCode) {
    await loadCities(promotionForm.provinceCode);
  }
  promotionForm.cityCode = source.cityCode || source.CityCode || "";
  if (promotionForm.cityCode) {
    await loadDistricts(promotionForm.cityCode);
  }
  promotionForm.districtCode = source.districtCode || source.DistrictCode || "";
  promotionForm.reason = source.reason || source.Reason || "";
}

async function loadCurrentUser() {
  try {
    const result = await api("/api/auth/current");
    const user = result.user || result.User;
    if (String(user?.role || user?.Role || "").toLowerCase() === "member") {
      member.value = user;
      return true;
    }
  } catch {
    member.value = null;
  }
  return false;
}

async function login() {
  if (!loginForm.phone || !loginForm.password) {
    showMessage("请输入手机号和密码");
    return;
  }

  busy.value = true;
  try {
    const result = await api("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ role: "member", phone: loginForm.phone, password: loginForm.password })
    });
    member.value = result.user || result.User;
    const role = String(member.value?.promotionRole || member.value?.PromotionRole || "").toLowerCase();
    const nextPath = loginRedirectPath.value || "/";
    loginRedirectPath.value = "/";
    if (nextPath === "/apply" && ["promoter", "city_agent"].includes(role)) {
      showMessage("你已经是代理，无需重复申请");
      currentPath.value = "/";
      window.history.replaceState({}, "", "/");
      await loadForRoute("/");
      return;
    }
    showMessage("登录成功");
    currentPath.value = nextPath;
    window.history.replaceState({}, "", nextPath);
    await loadForRoute(nextPath);
  } catch (error) {
    showMessage(error.message || "登录失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}

function requestAgentApplication() {
  loginRedirectPath.value = "/apply";
  showMessage("请先登录，登录后进入代理申请");
}

async function logout() {
  await api("/api/auth/logout", { method: "POST" });
  member.value = null;
  currentPath.value = "/login";
  window.history.replaceState({}, "", "/login");
}

async function refreshPromotion() {
  if (!activeMemberId.value) return;
  const result = await api(`/api/member/promotion/dashboard/${encodeURIComponent(activeMemberId.value)}`);
  promotionData.value = {
    member: result.member || result.Member || null,
    settings: result.settings || result.Settings || null,
    applications: result.applications || result.Applications || [],
    settlements: result.settlements || result.Settlements || [],
    summary: result.summary || result.Summary || {},
    inviteCode: result.inviteCode || result.InviteCode || "",
    inviteRegisterUrl: result.inviteRegisterUrl || result.InviteRegisterUrl || ""
  };
}

async function refreshCommissionRecords() {
  if (!activeMemberId.value) return;
  const result = await api(`/api/member/promotion/commissions/${encodeURIComponent(activeMemberId.value)}`);
  commissionData.value = {
    summary: result.summary || result.Summary || { frozenAmount: 0, settleableAmount: 0, settledAmount: 0 },
    records: result.records || result.Records || []
  };
}

async function refreshPointRecords() {
  if (!activeMemberId.value) return;
  const result = await api(`/api/member/promotion/points/${encodeURIComponent(activeMemberId.value)}`);
  pointData.value = {
    summary: result.summary || result.Summary || { totalPoints: 0, recordCount: 0 },
    records: result.records || result.Records || []
  };
}

async function refreshWallet() {
  if (!activeMemberId.value) return;
  const result = await api(`/api/member/wallet/${encodeURIComponent(activeMemberId.value)}`);
  walletData.value = {
    summary: result.summary || result.Summary || { availableBalance: 0, totalInAmount: 0, totalOutAmount: 0 },
    transferableSettlements: result.transferableSettlements || result.TransferableSettlements || [],
    recentTransactions: result.recentTransactions || result.RecentTransactions || []
  };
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
      color: { dark: "#244235", light: "#fffdf8" }
    });
  } catch {
    inviteQrCodeDataUrl.value = "";
  }
}

async function loadForRoute(path = currentPath.value) {
  if (!member.value && path !== "/login") {
    currentPath.value = "/login";
    window.history.replaceState({}, "", "/login");
    return;
  }

  if (path === "/login") return;
  loading.value = true;
  try {
    await refreshPromotion();
    if (path === "/apply") await hydratePromotionForm();
    if (path === "/invite-code") await refreshInviteQrCode();
    if (path === "/commissions") await refreshCommissionRecords();
    if (path === "/points") await refreshPointRecords();
    if (path === "/wallet") await refreshWallet();
  } catch (error) {
    showMessage(error.message || "数据加载失败，请稍后重试");
  } finally {
    loading.value = false;
  }
}

async function submitPromotionApplication() {
  if (!canSubmitPromotionApplication.value) {
    showMessage("当前已有待审核申请，请耐心等待管理员审核");
    return;
  }

  busy.value = true;
  try {
    await api("/api/member/promotion/apply-promoter", {
      method: "POST",
      body: JSON.stringify({
        memberId: activeMemberId.value,
        cityName: selectedCityName.value,
        provinceCode: promotionForm.provinceCode,
        cityCode: promotionForm.cityCode,
        districtCode: promotionForm.districtCode,
        reason: promotionForm.reason
      })
    });
    showMessage("推广员申请已提交");
    await refreshPromotion();
    navigate("/");
  } catch (error) {
    showMessage(error.message || "提交失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}

async function copyInviteLink() {
  if (!inviteRegisterUrl.value) {
    showMessage("当前暂无健康邀请码链接");
    return;
  }

  try {
    await navigator.clipboard.writeText(inviteRegisterUrl.value);
    showMessage("健康邀请码链接已复制");
  } catch {
    showMessage("复制失败，请稍后重试");
  }
}

async function transferSettlementToWallet(settlementId) {
  if (!settlementId || busy.value) return;
  busy.value = true;
  try {
    await api("/api/member/wallet/transfer-settlement", {
      method: "POST",
      body: JSON.stringify({ memberId: activeMemberId.value, settlementId })
    });
    showMessage("结算单已转入钱包");
    await Promise.all([refreshPromotion(), refreshWallet()]);
  } catch (error) {
    showMessage(error.message || "转入钱包失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function formatDate(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

function roleLabel(role) {
  switch (String(role || "").toLowerCase()) {
    case "promoter":
      return "专业推广员";
    case "city_agent":
      return "城市代理商";
    default:
      return "普通会员";
  }
}

function statusLabel(status) {
  switch (String(status || "").toLowerCase()) {
    case "active":
    case "approved":
      return "已通过";
    case "pending":
      return "审核中";
    case "rejected":
      return "已驳回";
    default:
      return "未申请";
  }
}

function commissionStatusLabel(value) {
  switch (String(value || "").toLowerCase()) {
    case "frozen":
      return "冻结中";
    case "settleable":
      return "待结算";
    case "settled":
      return "已结算";
    case "invalid":
      return "已失效";
    default:
      return "未结算";
  }
}

function settlementStatusLabel(value) {
  switch (String(value || "").toLowerCase()) {
    case "completed":
      return "已完成";
    case "processing":
      return "处理中";
    case "pending":
      return "待处理";
    default:
      return "未结算";
  }
}

function transactionDirectionLabel(value) {
  return String(value || "").toLowerCase() === "out" ? "支出" : "收入";
}

watch(() => promotionForm.provinceCode, async (value, oldValue) => {
  if (value === oldValue) return;
  promotionForm.cityCode = "";
  promotionForm.districtCode = "";
  await loadCities(value);
});

watch(() => promotionForm.cityCode, async (value, oldValue) => {
  if (value === oldValue) return;
  promotionForm.districtCode = "";
  await loadDistricts(value);
});

watch(inviteRegisterUrl, () => {
  if (currentPath.value === "/invite-code") {
    void refreshInviteQrCode();
  }
});

onMounted(async () => {
  window.addEventListener("popstate", () => {
    currentPath.value = normalizePath(window.location.pathname);
    void loadForRoute(currentPath.value);
  });

  const authenticated = await loadCurrentUser();
  if (!authenticated) {
    currentPath.value = "/login";
    window.history.replaceState({}, "", "/login");
    return;
  }

  await loadForRoute(currentPath.value);
});
</script>

<template>
  <main class="promotion-app">
    <section v-if="currentPath === '/login'" class="login-shell">
      <div class="login-panel">
        <div class="brand-mark">茶</div>
        <div class="login-copy">
          <span>推广小程序</span>
          <h1>登录推广中心</h1>
          <p>查看推广身份、邀请二维码、红包积分与结算记录。</p>
        </div>
        <div class="form-stack">
          <input v-model="loginForm.phone" placeholder="请输入手机号" />
          <input v-model="loginForm.password" type="password" placeholder="请输入密码" />
          <button class="primary wide" :disabled="busy" @click="login">{{ busy ? "登录中..." : "立即登录" }}</button>
          <button class="secondary wide" type="button" @click="requestAgentApplication">代理申请</button>
        </div>
      </div>
    </section>

    <template v-else>
      <header class="app-header">
        <div>
          <span>推广小程序</span>
          <strong>{{ dashboardMember.name || dashboardMember.Name || member?.name || member?.Name || "会员" }}</strong>
        </div>
        <button class="ghost" @click="logout">退出</button>
      </header>

      <nav class="tab-bar" aria-label="推广功能导航">
        <button
          v-for="item in navItems"
          :key="item.path"
          type="button"
          :class="{ active: currentPath === item.path }"
          @click="navigate(item.path)"
        >
          {{ item.label }}
        </button>
      </nav>

      <div v-if="loading" class="loading-card">正在加载...</div>

      <section v-if="currentPath === '/'" class="page-stack">
        <div class="hero-panel">
          <div>
            <span>当前身份</span>
            <h1>{{ promotionRoleLabel }}</h1>
            <p>{{ promotionStatusLabel }} · {{ dashboardMember.cityName || dashboardMember.CityName || "未设置城市" }}</p>
          </div>
          <button class="secondary" @click="navigate(hasPromotionIdentity ? '/invite-code' : '/apply')">
            {{ hasPromotionIdentity ? "查看邀请码" : "申请推广员" }}
          </button>
        </div>

        <div class="metric-grid">
          <article>
            <span>邀请人数</span>
            <strong>{{ directMembers }}</strong>
          </article>
          <article>
            <span>城市团队</span>
            <strong>{{ cityMembers }}</strong>
          </article>
          <article>
            <span>邀请码</span>
            <strong>{{ inviteCode || "--" }}</strong>
          </article>
        </div>

        <div class="action-grid">
          <button @click="navigate('/apply')">推广申请</button>
          <button @click="navigate('/commissions')">红包明细</button>
          <button @click="navigate('/points')">积分记录</button>
          <button @click="navigate('/settlements')">结算记录</button>
        </div>
      </section>

      <section v-else-if="currentPath === '/apply'" class="page-stack">
        <div class="section-card">
          <div class="section-head">
            <span>申请状态</span>
            <strong>{{ statusLabel(latestPromoterStatus) }}</strong>
          </div>
          <p class="muted">提交推广员申请后，由后台管理员审核。审核通过后即可查看推广收益和团队概览。</p>
        </div>

        <div class="section-card form-card">
          <label>
            <span>省份</span>
            <select v-model="promotionForm.provinceCode">
              <option value="">请选择省份</option>
              <option v-for="item in regions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
          </label>
          <label>
            <span>城市</span>
            <select v-model="promotionForm.cityCode" :disabled="!promotionForm.provinceCode">
              <option value="">请选择城市</option>
              <option v-for="item in regions.cities" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
          </label>
          <label>
            <span>区县</span>
            <select v-model="promotionForm.districtCode" :disabled="!promotionForm.cityCode">
              <option value="">请选择区县（可选）</option>
              <option v-for="item in regions.districts" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
          </label>
          <label>
            <span>申请说明</span>
            <textarea v-model="promotionForm.reason" placeholder="请填写申请原因、团队情况或推广计划。"></textarea>
          </label>
          <button class="primary wide" :disabled="busy || !canSubmitPromotionApplication" @click="submitPromotionApplication">
            {{ canSubmitPromotionApplication ? "提交申请" : "审核中，请勿重复提交" }}
          </button>
        </div>
      </section>

      <section v-else-if="currentPath === '/invite-code'" class="page-stack">
        <div class="section-card invite-card">
          <div class="section-head">
            <span>健康邀请码</span>
            <strong>{{ inviteCode || "--" }}</strong>
          </div>
          <div v-if="inviteQrCodeDataUrl" class="qr-shell">
            <img :src="inviteQrCodeDataUrl" alt="健康邀请码二维码" />
          </div>
          <div v-else class="empty-card">邀请码生成中，请稍后再试</div>
          <div class="link-box">{{ inviteRegisterUrl || "暂无注册链接" }}</div>
          <button class="primary wide" :disabled="!inviteRegisterUrl" @click="copyInviteLink">复制注册链接</button>
        </div>
      </section>

      <section v-else-if="currentPath === '/commissions'" class="page-stack">
        <div class="metric-grid">
          <article><span>冻结红包</span><strong>{{ formatCurrency(commissionData.summary.frozenAmount || commissionData.summary.FrozenAmount) }}</strong></article>
          <article><span>待结算</span><strong>{{ formatCurrency(commissionData.summary.settleableAmount || commissionData.summary.SettleableAmount) }}</strong></article>
          <article><span>已结算</span><strong>{{ formatCurrency(commissionData.summary.settledAmount || commissionData.summary.SettledAmount) }}</strong></article>
        </div>
        <article v-for="item in commissionData.records" :key="item.id || item.Id" class="record-card">
          <div><strong>{{ commissionStatusLabel(item.status || item.Status) }}</strong><span>{{ formatDate(item.createdAt || item.CreatedAt) }}</span></div>
          <p>红包编号：{{ item.id || item.Id }}</p>
          <p>所属城市：{{ item.cityName || item.CityName || "未设置" }}</p>
          <b>{{ formatCurrency(item.amount || item.Amount) }}</b>
        </article>
        <div v-if="!commissionData.records.length" class="empty-card">暂无红包记录</div>
      </section>

      <section v-else-if="currentPath === '/points'" class="page-stack">
        <div class="metric-grid two">
          <article><span>累计积分</span><strong>{{ Number(pointData.summary.totalPoints || pointData.summary.TotalPoints || 0) }}</strong></article>
          <article><span>记录数</span><strong>{{ Number(pointData.summary.recordCount || pointData.summary.RecordCount || 0) }}</strong></article>
        </div>
        <article v-for="item in pointData.records" :key="item.id || item.Id" class="record-card">
          <div><strong>{{ Number(item.points || item.Points || 0) }} 积分</strong><span>{{ formatDate(item.createdAt || item.CreatedAt) }}</span></div>
          <p>积分编号：{{ item.id || item.Id }}</p>
          <p>关联会话：{{ item.sessionId || item.SessionId || "--" }}</p>
        </article>
        <div v-if="!pointData.records.length" class="empty-card">暂无积分记录</div>
      </section>

      <section v-else-if="currentPath === '/settlements'" class="page-stack">
        <article v-for="item in promotionData.settlements" :key="item.id || item.Id" class="record-card">
          <div><strong>{{ settlementStatusLabel(item.status || item.Status) }}</strong><span>{{ formatDate(item.completedAt || item.CompletedAt || item.createdAt || item.CreatedAt) }}</span></div>
          <p>结算单号：{{ item.id || item.Id }}</p>
          <p>转入钱包：{{ item.transferredToWallet || item.TransferredToWallet ? "已转入" : "未转入" }}</p>
          <b>{{ formatCurrency(item.totalAmount || item.TotalAmount) }}</b>
        </article>
        <div v-if="!promotionData.settlements.length" class="empty-card">暂无结算记录</div>
      </section>

      <section v-else-if="currentPath === '/wallet'" class="page-stack">
        <div class="metric-grid">
          <article><span>可用余额</span><strong>{{ formatCurrency(walletData.summary.availableBalance || walletData.summary.AvailableBalance) }}</strong></article>
          <article><span>累计转入</span><strong>{{ formatCurrency(walletData.summary.totalInAmount || walletData.summary.TotalInAmount) }}</strong></article>
          <article><span>累计支出</span><strong>{{ formatCurrency(walletData.summary.totalOutAmount || walletData.summary.TotalOutAmount) }}</strong></article>
        </div>
        <div class="section-card">
          <div class="section-head"><span>可转入结算单</span><strong>{{ walletData.transferableSettlements.length }}</strong></div>
          <article v-for="item in walletData.transferableSettlements" :key="item.id || item.Id" class="record-card embedded">
            <div><strong>{{ formatCurrency(item.totalAmount || item.TotalAmount) }}</strong><span>{{ formatDate(item.completedAt || item.CompletedAt || item.createdAt || item.CreatedAt) }}</span></div>
            <p>结算单号：{{ item.id || item.Id }}</p>
            <button class="primary" :disabled="busy" @click="transferSettlementToWallet(item.id || item.Id)">转入钱包</button>
          </article>
          <div v-if="!walletData.transferableSettlements.length" class="empty-card">暂无可转入结算单</div>
        </div>
        <article v-for="item in walletData.recentTransactions" :key="item.id || item.Id" class="record-card">
          <div><strong>{{ transactionDirectionLabel(item.direction || item.Direction) }}</strong><span>{{ formatDate(item.createdAt || item.CreatedAt) }}</span></div>
          <p>{{ item.typeLabel || item.TypeLabel || item.type || item.Type || "钱包流水" }}</p>
          <b>{{ transactionDirectionLabel(item.direction || item.Direction) === "支出" ? "-" : "+" }}{{ formatCurrency(item.amount || item.Amount) }}</b>
        </article>
      </section>
    </template>

    <div v-if="feedback" class="feedback-toast">{{ feedback }}</div>
  </main>
</template>
