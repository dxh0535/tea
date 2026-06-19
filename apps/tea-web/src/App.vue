<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import AdminLoginView from "./components/AdminLoginView.vue";
import CityAgentManagementView from "./components/CityAgentManagementView.vue";
import CommissionManagementView from "./components/CommissionManagementView.vue";
import CommissionSettlementsView from "./components/CommissionSettlementsView.vue";
import CustomerFeedbackManagementView from "./components/CustomerFeedbackManagementView.vue";
import DiagnosisRecordsView from "./components/DiagnosisRecordsView.vue";
import ExtraSymptomsManagementView from "./components/ExtraSymptomsManagementView.vue";
import FoodMedicineMaterialsView from "./components/FoodMedicineMaterialsView.vue";
import MemberManagementView from "./components/MemberManagementView.vue";
import MemberProfileView from "./components/MemberProfileView.vue";
import OrderManagementView from "./components/OrderManagementModernView.vue";
import PointsManagementView from "./components/PointsManagementView.vue";
import ProductManagementView from "./components/ProductManagementView.vue";
import PromoterManagementView from "./components/PromoterManagementView.vue";
import PromotionSettingsView from "./components/PromotionSettingsView.vue";
import SystemSettingsView from "./components/SystemSettingsView.vue";
import WalletManagementView from "./components/WalletManagementView.vue";
import WellnessClassroomManagementView from "./components/WellnessClassroomManagementView.vue";
import { apiUrl } from "./lib/api";

function normalizePath(pathname) {
  const path = String(pathname || "/").replace(/\/+$/, "") || "/";
  return path === "/index.html" ? "/" : path;
}

function parseRoute(pathname) {
  const path = normalizePath(pathname);

  if (path === "/login") return { name: "login" };
  if (path === "/") return { name: "member-management" };
  if (path === "/member-management") return { name: "member-management" };
  if (path === "/diagnosis-records") return { name: "diagnosis-records" };
  if (path === "/extra-symptoms") return { name: "extra-symptoms" };
  if (path === "/food-medicine-materials") return { name: "food-medicine-materials" };
  if (path === "/products") return { name: "products" };
  if (path === "/customer-feedbacks") return { name: "customer-feedbacks" };
  if (path === "/classroom") return { name: "classroom", classroomTab: "contents" };
  if (path === "/classroom/topics") return { name: "classroom", classroomTab: "topics" };
  if (path === "/classroom/comments") return { name: "classroom", classroomTab: "comments" };
  if (path === "/classroom/learning") return { name: "classroom", classroomTab: "learning" };
  if (path === "/classroom/orders") return { name: "classroom", classroomTab: "orders" };
  if (path === "/classroom/settings") return { name: "classroom", classroomTab: "settings" };
  if (path === "/orders") return { name: "orders" };
  if (path === "/wallets") return { name: "wallets" };
  if (path === "/promoters") return { name: "promoters" };
  if (path === "/city-agents") return { name: "city-agents" };
  if (path === "/commissions") return { name: "commissions" };
  if (path === "/commission-settlements") return { name: "commission-settlements" };
  if (path === "/points") return { name: "points" };
  if (path === "/promotion-settings") return { name: "promotion-settings" };
  if (path === "/system-settings") return { name: "system-settings" };

  const memberMatch = path.match(/^\/member-profile\/([^/]+)$/);
  if (memberMatch) {
    return {
      name: "member-profile",
      memberId: decodeURIComponent(memberMatch[1])
    };
  }

  return { name: "member-management" };
}

function loadAdmin() {
  try {
    const user = JSON.parse(localStorage.getItem("tea-admin") || "null");
    if (user && ("password" in user || "Password" in user)) {
      delete user.password;
      delete user.Password;
      localStorage.setItem("tea-admin", JSON.stringify(user));
    }
    return user;
  } catch {
    return null;
  }
}

const admin = ref(loadAdmin());
const route = ref(parseRoute(window.location.pathname));
const authReady = ref(false);

const navItems = [
  { key: "member-management", label: "会员管理", path: "/member-management" },
  { key: "diagnosis-records", label: "会员诊断记录", path: "/diagnosis-records" },
  { key: "extra-symptoms", label: "病症管理", path: "/extra-symptoms" },
  { key: "food-medicine-materials", label: "药食同源材料", path: "/food-medicine-materials" },
  { key: "products", label: "产品管理", path: "/products" },
  { key: "customer-feedbacks", label: "客户反馈精选", path: "/customer-feedbacks" },
  {
    key: "classroom",
    label: "养生课堂",
    path: "/classroom",
    children: [
      { key: "contents", label: "内容管理", path: "/classroom" },
      { key: "topics", label: "专题管理", path: "/classroom/topics" },
      { key: "comments", label: "评论管理", path: "/classroom/comments" },
      { key: "learning", label: "学习记录", path: "/classroom/learning" },
      { key: "orders", label: "购买记录", path: "/classroom/orders" },
      { key: "settings", label: "课堂配置", path: "/classroom/settings" }
    ]
  },
  { key: "orders", label: "订单管理", path: "/orders" },
  { key: "wallets", label: "钱包管理", path: "/wallets" },
  { key: "promoters", label: "推广员管理", path: "/promoters" },
  { key: "city-agents", label: "城市代理管理", path: "/city-agents" },
  { key: "commissions", label: "佣金管理", path: "/commissions" },
  { key: "commission-settlements", label: "结算单管理", path: "/commission-settlements" },
  { key: "points", label: "积分管理", path: "/points" },
  { key: "promotion-settings", label: "推广设置", path: "/promotion-settings" },
  { key: "system-settings", label: "系统设置", path: "/system-settings" }
];

const pageMeta = computed(() => {
  switch (route.value.name) {
    case "login":
      return {
        kicker: "管理员登录",
        title: "食疗养生平台后台",
        description: "登录后可进入总后台，统一管理会员、病症、产品、订单以及推广结算相关业务。"
      };
    case "member-management":
      return {
        kicker: "会员中心",
        title: "会员管理",
        description: "维护会员等级、折扣权益和会员档案入口，支撑会员运营和长期服务。"
      };
    case "diagnosis-records":
      return {
        kicker: "病历留档",
        title: "会员诊断记录",
        description: "集中查看会员历次辨证结果、附加症状、图像解读和方案留档。"
      };
    case "extra-symptoms":
      return {
        kicker: "病症配置",
        title: "病症管理",
        description: "按调理大类、二级分类、附加症状三级结构维护后台病症数据，并同步顾问端联动。"
      };
    case "food-medicine-materials":
      return {
        kicker: "食养资料库",
        title: "药食同源材料",
        description: "维护官方目录内药食同源材料的食疗科普说明、分类、标签和启用状态。"
      };
    case "products":
      return {
        kicker: "商品规则",
        title: "产品管理",
        description: "管理主品与附品、病症归属和产品推荐规则，支撑顾问端自动推荐与方案报价。"
      };
    case "customer-feedbacks":
      return {
        kicker: "运营案例",
        title: "客户反馈精选",
        description: "维护脱敏客户反馈案例，按病症方向关联后展示到会员端搜索详情页。"
      };
    case "classroom":
      return {
        kicker: "食养知识",
        title: "养生课堂",
        description: "管理视频、图文、专题、评论、学习记录与课堂收费配置。"
      };
    case "orders":
      return {
        kicker: "交易中心",
        title: "订单管理",
        description: "集中查看支付、履约、物流、优惠留痕和订单处理状态。"
      };
    case "wallets":
      return {
        kicker: "账户资产",
        title: "钱包管理",
        description: "查看平台钱包余额统计和资金流水，单会员资金操作统一在会员管理中处理。"
      };
    case "promoters":
      return {
        kicker: "推广体系",
        title: "推广员管理",
        description: "审核专业推广员申请、维护直属关系和团队归属，支撑推广员佣金体系。"
      };
    case "city-agents":
      return {
        kicker: "推广体系",
        title: "城市代理管理",
        description: "维护城市代理申请、城市归属和团队范围，支撑城市代理佣金体系。"
      };
    case "commissions":
      return {
        kicker: "收益中心",
        title: "佣金管理",
        description: "查看冻结、待结算和已结算佣金，并按受益会员执行佣金结算。"
      };
    case "commission-settlements":
      return {
        kicker: "收益归档",
        title: "结算单管理",
        description: "统一查看已生成的佣金结算单、受益会员、结算金额和相关订单归档。"
      };
    case "points":
      return {
        kicker: "会员激励",
        title: "积分管理",
        description: "管理普通用户分享奖励和积分留痕，支持会员成长运营。"
      };
    case "promotion-settings":
      return {
        kicker: "推广体系",
        title: "推广设置",
        description: "配置分佣比例、积分奖励和结算周期等推广规则。"
      };
    case "system-settings":
      return {
        kicker: "系统配置",
        title: "系统设置",
        description: "统一维护后台通用配置，包括会员等级折扣等系统级参数。"
      };
    case "member-profile":
      return {
        kicker: "会员档案",
        title: "单会员档案详情",
        description: "查看该会员的诊断、方案、支付、履约和推广归属等完整全链路信息。"
      };
    default:
      return {
        kicker: "会员中心",
        title: "会员管理",
        description: "维护会员等级、折扣权益和会员档案入口，支撑会员运营和长期服务。"
      };
  }
});

function isProtectedRoute(routeName) {
  return routeName !== "login";
}

function navigate(path, replace = false) {
  const normalized = normalizePath(path);
  const current = normalizePath(window.location.pathname);

  if (normalized !== current) {
    if (replace) {
      window.history.replaceState({}, "", normalized);
    } else {
      window.history.pushState({}, "", normalized);
    }
  }

  route.value = parseRoute(normalized);
  window.scrollTo({ top: 0, behavior: "instant" });
}

function syncAuthRoute(replace = false) {
  const hasAdmin = Boolean(admin.value);
  const current = route.value.name;

  if (!hasAdmin && isProtectedRoute(current)) {
    navigate("/login", replace);
    return;
  }

  if (hasAdmin && current === "login") {
    navigate("/member-management", replace);
  }
}

async function verifyAdminByProtectedEndpoint(cachedAdmin) {
  const role = cachedAdmin?.role || cachedAdmin?.Role || "";
  if (role !== "admin") {
    throw new Error("not admin");
  }

  const response = await fetch(apiUrl("/api/admin/member-management?page=1&pageSize=1"));
  if (!response.ok) {
    throw new Error("session expired");
  }

  return cachedAdmin;
}

async function loadCurrentAdminUser(cachedAdmin) {
  const response = await fetch(apiUrl("/api/auth/current"));
  if (response.status === 404) {
    return verifyAdminByProtectedEndpoint(cachedAdmin);
  }

  if (!response.ok) {
    throw new Error("session expired");
  }

  const data = await response.json();
  const user = data.user || data.User;
  const role = user?.role || user?.Role || "";
  if (role !== "admin") {
    throw new Error("not admin");
  }

  return user;
}

async function verifyAdminSession(replace = true) {
  authReady.value = false;
  admin.value = loadAdmin();

  if (!admin.value) {
    syncAuthRoute(replace);
    authReady.value = true;
    return;
  }

  try {
    const user = await loadCurrentAdminUser(admin.value);
    admin.value = user;
    localStorage.setItem("tea-admin", JSON.stringify(user));
    syncAuthRoute(replace);
  } catch {
    localStorage.removeItem("tea-admin");
    admin.value = null;
    syncAuthRoute(replace);
  } finally {
    authReady.value = true;
  }
}

function openMemberProfile(memberId) {
  if (!memberId) return;
  navigate(`/member-profile/${encodeURIComponent(memberId)}`);
}

function openClassroomTab(tab) {
  const child = navItems
    .find((item) => item.key === "classroom")
    ?.children?.find((item) => item.key === tab);
  navigate(child?.path || "/classroom");
}

function handleLoggedIn(user) {
  admin.value = user;
  authReady.value = true;
  localStorage.setItem("tea-admin", JSON.stringify(user));
  navigate("/member-management");
}

async function logout() {
  try {
    await fetch(apiUrl("/api/auth/logout"), { method: "POST" });
  } catch {
    // Local logout should still complete if the network is unavailable.
  }

  localStorage.removeItem("tea-admin");
  admin.value = null;
  navigate("/login");
}

function handlePopState() {
  route.value = parseRoute(window.location.pathname);
  verifyAdminSession(true);
}

onMounted(async () => {
  route.value = parseRoute(window.location.pathname);
  await verifyAdminSession(true);
  window.addEventListener("popstate", handlePopState);
});

onBeforeUnmount(() => {
  window.removeEventListener("popstate", handlePopState);
});
</script>

<template>
  <div class="admin-theme">
    <div v-if="!authReady" class="auth-loading">
      正在确认登录状态...
    </div>

    <div v-else-if="route.name === 'login'" class="login-shell">
      <AdminLoginView @logged-in="handleLoggedIn" />
    </div>

    <div v-else class="shell">
      <aside class="sidebar">
        <div class="brand-card">
          <div class="brand-mark">食</div>
          <div>
            <div class="brand-title">食疗养生平台</div>
            <div class="brand-subtitle">管理员后台</div>
          </div>
        </div>

        <section class="account-card">
          <div>
            <div class="sidebar-kicker">当前管理员</div>
            <div class="account-name">{{ admin?.name || admin?.account || "管理员" }}</div>
          </div>
          <button class="sidebar-action" @click="logout">退出登录</button>
        </section>

        <nav class="nav-list">
          <div v-for="item in navItems" :key="item.key" class="nav-group">
            <button
              :class="['nav-item', { active: route.name === item.key }]"
              @click="navigate(item.path)"
            >
              {{ item.label }}
            </button>
            <div v-if="item.children?.length && route.name === item.key" class="subnav-list">
              <button
                v-for="child in item.children"
                :key="child.key"
                :class="['subnav-item', { active: route.classroomTab === child.key }]"
                @click="navigate(child.path)"
              >
                <span></span>
                {{ child.label }}
              </button>
            </div>
          </div>
        </nav>

      </aside>

      <main class="main">
        <header class="topbar">
          <div class="topbar-copy">
            <div class="topbar-kicker">{{ pageMeta.kicker }}</div>
            <h1>{{ pageMeta.title }}</h1>
            <p>{{ pageMeta.description }}</p>
          </div>
          <div class="topbar-mark">
            <span>运营管理工作台</span>
            <small>围绕会员、病症、产品、订单、推广和结算开展统一管理。</small>
          </div>
        </header>

        <section class="content">
          <MemberManagementView
            v-if="route.name === 'member-management'"
            :admin="admin"
            @open-member-profile="openMemberProfile"
          />
          <DiagnosisRecordsView v-else-if="route.name === 'diagnosis-records'" />
          <ExtraSymptomsManagementView v-else-if="route.name === 'extra-symptoms'" />
          <FoodMedicineMaterialsView v-else-if="route.name === 'food-medicine-materials'" />
          <ProductManagementView v-else-if="route.name === 'products'" />
          <CustomerFeedbackManagementView v-else-if="route.name === 'customer-feedbacks'" />
          <WellnessClassroomManagementView
            v-else-if="route.name === 'classroom'"
            :initial-tab="route.classroomTab"
            @tab-change="openClassroomTab"
          />
          <OrderManagementView v-else-if="route.name === 'orders'" />
          <WalletManagementView v-else-if="route.name === 'wallets'" />
          <PromoterManagementView v-else-if="route.name === 'promoters'" />
          <CityAgentManagementView v-else-if="route.name === 'city-agents'" />
          <CommissionManagementView v-else-if="route.name === 'commissions'" />
          <CommissionSettlementsView v-else-if="route.name === 'commission-settlements'" />
          <PointsManagementView v-else-if="route.name === 'points'" />
          <PromotionSettingsView v-else-if="route.name === 'promotion-settings'" />
          <SystemSettingsView v-else-if="route.name === 'system-settings'" />
          <MemberProfileView
            v-else-if="route.name === 'member-profile'"
            :member-id="route.memberId"
            @back="navigate('/member-management')"
          />
          <MemberManagementView v-else :admin="admin" @open-member-profile="openMemberProfile" />
        </section>
      </main>
    </div>
  </div>
</template>

<style scoped>
:global(body) {
  margin: 0;
  background:
    radial-gradient(circle at top left, rgba(255, 226, 198, 0.62), transparent 35%),
    radial-gradient(circle at top right, rgba(229, 239, 228, 0.48), transparent 30%),
    linear-gradient(180deg, #f7f4ee, #f2f5f2);
  color: #183153;
  font-family: "Microsoft YaHei", "PingFang SC", sans-serif;
}

.admin-theme {
  min-height: 100vh;
}

.login-shell {
  min-height: 100vh;
}

.auth-loading {
  min-height: 100vh;
  display: grid;
  place-items: center;
  color: #16324f;
  font-size: 16px;
  font-weight: 800;
}

.shell {
  display: grid;
  grid-template-columns: 280px minmax(0, 1fr);
  min-height: 100vh;
}

.sidebar {
  display: flex;
  flex-direction: column;
  gap: 18px;
  padding: 28px 20px;
  background: linear-gradient(180deg, rgba(255, 250, 244, 0.96), rgba(255, 255, 255, 0.9));
  border-right: 1px solid rgba(232, 214, 201, 0.9);
  backdrop-filter: blur(16px);
}

.brand-card,
.account-card {
  border: 1px solid #d9e5eb;
  border-radius: 24px;
  background: #fff;
  box-shadow: 0 18px 40px rgba(102, 67, 38, 0.08);
}

.brand-card {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 18px 20px;
}

.brand-mark {
  width: 52px;
  height: 52px;
  border-radius: 18px;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #ff7a1c, #d66a2a);
  color: #fff;
  font-size: 26px;
  font-weight: 800;
}

.brand-title {
  font-size: 20px;
  font-weight: 800;
  color: #16324f;
}

.brand-subtitle {
  margin-top: 4px;
  color: #6d8192;
  font-size: 13px;
}

.account-card {
  padding: 18px 20px;
}

.account-card {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.sidebar-kicker {
  font-size: 12px;
  font-weight: 800;
  color: #c46a2a;
  letter-spacing: 0.08em;
  text-transform: uppercase;
}

.account-name {
  margin-top: 8px;
  color: #16324f;
  font-size: 16px;
  font-weight: 700;
  line-height: 1.6;
}

.sidebar-action {
  border: 1px solid #ead8cb;
  background: #fff8f2;
  color: #16324f;
  border-radius: 999px;
  padding: 10px 16px;
  font-weight: 700;
  cursor: pointer;
}

.nav-list {
  display: grid;
  gap: 8px;
}

.nav-group {
  display: grid;
  gap: 6px;
}

.nav-item {
  border: 1px solid transparent;
  background: rgba(255, 255, 255, 0.68);
  color: #5c514a;
  padding: 13px 16px;
  border-radius: 12px;
  text-align: left;
  font-size: 15px;
  font-weight: 700;
  cursor: pointer;
  transition: all 0.2s ease;
}

.nav-item:hover {
  background: #fff;
  border-color: #ead8cb;
}

.nav-item.active {
  background: linear-gradient(135deg, #ff7a1c, #ff5a16);
  color: #fff;
  box-shadow: 0 16px 30px rgba(255, 106, 26, 0.22);
}

.subnav-list {
  display: grid;
  gap: 4px;
  margin: 2px 0 8px 14px;
  padding: 8px 0 8px 12px;
  border-left: 1px solid rgba(234, 216, 203, 0.9);
}

.subnav-item {
  border: 0;
  background: transparent;
  color: #6f6259;
  min-height: 34px;
  padding: 7px 10px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  gap: 9px;
  font-weight: 700;
  text-align: left;
  cursor: pointer;
}

.subnav-item span {
  width: 5px;
  height: 5px;
  border-radius: 50%;
  background: currentColor;
  opacity: 0.55;
}

.subnav-item.active {
  background: #fff0e5;
  color: #ff5a16;
}

.main {
  padding: 28px;
}

.topbar {
  display: flex;
  align-items: stretch;
  justify-content: space-between;
  gap: 18px;
  margin-bottom: 24px;
}

.topbar-copy,
.topbar-mark {
  border-radius: 28px;
  border: 1px solid #eadfd6;
  background: rgba(255, 255, 255, 0.92);
  box-shadow: 0 18px 40px rgba(32, 63, 82, 0.08);
}

.topbar-copy {
  flex: 1 1 auto;
  padding: 24px 28px;
}

.topbar-mark {
  width: 320px;
  padding: 24px;
  background:
    radial-gradient(circle at top left, rgba(255, 106, 26, 0.13), transparent 35%),
    #fff;
}

.topbar-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #c46a2a;
  letter-spacing: 0.08em;
  text-transform: uppercase;
}

.topbar-copy h1 {
  margin: 10px 0 0;
  font-size: 34px;
  line-height: 1.2;
  color: #16324f;
}

.topbar-copy p,
.topbar-mark small {
  margin: 12px 0 0;
  color: #667b8f;
  line-height: 1.8;
  font-size: 15px;
}

.topbar-mark span {
  display: block;
  color: #16324f;
  font-size: 18px;
  font-weight: 800;
}

.content {
  min-width: 0;
}

@media (max-width: 1180px) {
  .shell {
    grid-template-columns: 1fr;
  }

  .sidebar {
    border-right: none;
    border-bottom: 1px solid rgba(199, 215, 223, 0.9);
  }

  .topbar {
    grid-template-columns: 1fr;
    flex-direction: column;
  }

  .topbar-mark {
    width: auto;
  }
}

@media (max-width: 720px) {
  .main,
  .sidebar {
    padding: 18px;
  }

  .topbar-copy h1 {
    font-size: 28px;
  }
}
</style>
