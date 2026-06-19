<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref } from "vue";
import ConsultantLoginView from "./components/ConsultantLoginView.vue";
import OnlineChatModule from "./components/OnlineChatModule.vue";
import VideoConsultationModule from "./components/VideoConsultationModule.vue";

const defaultModulePath = "/online-chat";
const consultant = ref(readStoredConsultant());
const currentPath = ref(normalizePath(window.location.pathname));
const consultantStatus = reactive({
  queueCount: 0,
  realtimeState: "disconnected"
});

const showLoginPage = computed(() => currentPath.value === "/login");
const activeModulePath = computed(() => (currentPath.value === "/video-consultation" ? "/video-consultation" : "/online-chat"));
const consultantDisplayName = computed(() => consultant.value?.name || consultant.value?.Name || "未登录");
const realtimeLabel = computed(() => {
  return (
    {
      connected: "实时已连接",
      connecting: "实时连接中",
      reconnecting: "实时重连中",
      disconnected: "实时未连接"
    }[consultantStatus.realtimeState] || "实时未连接"
  );
});

function readStoredConsultant() {
  try {
    const user = JSON.parse(localStorage.getItem("tea-consultant") || "null");
    if (user && ("password" in user || "Password" in user)) {
      delete user.password;
      delete user.Password;
      localStorage.setItem("tea-consultant", JSON.stringify(user));
    }
    return user;
  } catch {
    return null;
  }
}

function normalizePath(path) {
  if (!path || path === "/index.html" || path === "/") return defaultModulePath;
  return path.replace(/\/+$/, "") || "/";
}

function navigate(path) {
  const normalized = normalizePath(path);
  if (normalized === currentPath.value) return;
  window.history.pushState({}, "", normalized);
  currentPath.value = normalized;
}

function ensureRouteState() {
  consultant.value = readStoredConsultant();
  if (!consultant.value && !showLoginPage.value) {
    navigate("/login");
    return;
  }

  if (consultant.value && showLoginPage.value) {
    navigate(defaultModulePath);
    return;
  }

  if (consultant.value && !["/online-chat", "/video-consultation"].includes(currentPath.value)) {
    navigate(defaultModulePath);
  }
}

function handlePopState() {
  currentPath.value = normalizePath(window.location.pathname);
  ensureRouteState();
}

function handleAuthChanged(event) {
  consultant.value = event.detail?.consultant ?? readStoredConsultant();
  if (consultant.value) {
    navigate(defaultModulePath);
    return;
  }

  consultantStatus.queueCount = 0;
  consultantStatus.realtimeState = "disconnected";
  navigate("/login");
}

function handleStatusChanged(event) {
  consultantStatus.queueCount = Number(event.detail?.queueCount || 0);
  consultantStatus.realtimeState = event.detail?.realtimeState || "disconnected";
}

function requestLogout() {
  window.dispatchEvent(new CustomEvent("tea-consultant-request-logout"));
}

onMounted(() => {
  ensureRouteState();
  window.addEventListener("popstate", handlePopState);
  window.addEventListener("tea-consultant-auth-changed", handleAuthChanged);
  window.addEventListener("tea-consultant-status-changed", handleStatusChanged);
});

onBeforeUnmount(() => {
  window.removeEventListener("popstate", handlePopState);
  window.removeEventListener("tea-consultant-auth-changed", handleAuthChanged);
  window.removeEventListener("tea-consultant-status-changed", handleStatusChanged);
});
</script>

<template>
  <div class="app-shell">
    <div class="bg-orb orb-a"></div>
    <div class="bg-orb orb-b"></div>

    <header v-if="consultant && !showLoginPage" class="topbar">
      <div class="brand">
        <div class="brand-mark">食</div>
        <div>
          <div class="brand-title">食疗养生平台</div>
          <div class="brand-subtitle">顾问工作台</div>
        </div>
      </div>

      <div class="topbar-meta">
        <span class="badge soft">当前顾问：{{ consultantDisplayName }}</span>
        <nav class="module-nav" aria-label="顾问端模块导航">
          <button
            type="button"
            :class="{ active: activeModulePath === '/online-chat' }"
            @click="navigate('/online-chat')"
          >
            在线接诊
          </button>
          <button
            type="button"
            :class="{ active: activeModulePath === '/video-consultation' }"
            @click="navigate('/video-consultation')"
          >
            视频接诊
          </button>
        </nav>
        <span class="badge accent">在线 {{ consultantStatus.queueCount }} 人</span>
        <span
          class="badge"
          :class="{
            soft: consultantStatus.realtimeState === 'disconnected',
            accent: consultantStatus.realtimeState === 'connected',
            cyan: consultantStatus.realtimeState === 'connecting' || consultantStatus.realtimeState === 'reconnecting'
          }"
        >
          {{ realtimeLabel }}
        </span>
        <button class="ghost logout-button" type="button" @click="requestLogout">退出</button>
      </div>
    </header>

    <main class="page-content" :class="{ compact: consultant && !showLoginPage }">
      <ConsultantLoginView v-if="showLoginPage" />
      <VideoConsultationModule v-else-if="activeModulePath === '/video-consultation'" />
      <OnlineChatModule v-else />
    </main>
  </div>
</template>

<style scoped>
.app-shell {
  position: relative;
  max-width: 1600px;
  margin: 0 auto;
  padding: 24px;
}

.bg-orb {
  position: fixed;
  z-index: 0;
  width: 420px;
  height: 420px;
  border-radius: 999px;
  filter: blur(40px);
  opacity: 0.22;
  pointer-events: none;
}

.orb-a {
  top: -120px;
  left: -120px;
  background: #86efac;
}

.orb-b {
  right: -140px;
  top: 120px;
  background: #7dd3fc;
}

.topbar,
.page-content {
  position: relative;
  z-index: 1;
}

.topbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
  padding: 18px 22px;
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.86);
  border: 1px solid rgba(148, 163, 184, 0.18);
  box-shadow: 0 24px 44px rgba(15, 23, 42, 0.08);
  backdrop-filter: blur(18px);
}

.brand {
  display: flex;
  align-items: center;
  gap: 14px;
}

.brand-mark {
  display: grid;
  place-items: center;
  width: 48px;
  height: 48px;
  border-radius: 18px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 22px;
  font-weight: 900;
  box-shadow: 0 14px 24px rgba(16, 185, 129, 0.26);
}

.brand-title {
  font-size: 20px;
  font-weight: 800;
  color: #0f172a;
}

.brand-subtitle {
  margin-top: 4px;
  font-size: 12px;
  color: #64748b;
}

.topbar-meta {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 10px;
  flex-wrap: wrap;
}

.module-nav {
  display: inline-flex;
  gap: 6px;
  padding: 4px;
  border-radius: 16px;
  background: #f1f5f9;
  border: 1px solid rgba(148, 163, 184, 0.18);
}

.module-nav button {
  border: none;
  border-radius: 12px;
  padding: 8px 12px;
  background: transparent;
  color: #475569;
  font-weight: 800;
  cursor: pointer;
}

.module-nav button.active {
  background: #ffffff;
  color: #0f766e;
  box-shadow: 0 8px 18px rgba(15, 23, 42, 0.08);
}

.badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 8px 12px;
  border-radius: 999px;
  font-size: 12px;
  font-weight: 700;
}

.badge.soft {
  background: #eff6ff;
  color: #1d4ed8;
}

.badge.accent {
  background: #ecfeff;
  color: #0f766e;
}

.badge.cyan {
  background: #ecfdf5;
  color: #047857;
}

.logout-button {
  border: none;
  border-radius: 16px;
  padding: 11px 16px;
  background: #ffffff;
  color: #0f172a;
  font-weight: 700;
  cursor: pointer;
  border: 1px solid rgba(148, 163, 184, 0.2);
}

.page-content {
  margin-top: 18px;
}

.page-content.compact {
  margin-top: 16px;
}

@media (max-width: 1080px) {
  .topbar {
    align-items: flex-start;
    flex-direction: column;
  }

  .topbar-meta {
    width: 100%;
    justify-content: flex-start;
  }
}

@media (max-width: 960px) {
  .app-shell {
    padding: 16px;
  }
}
</style>
