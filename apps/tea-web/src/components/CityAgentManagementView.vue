<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const actioning = ref(false);
const feedback = ref("");
const search = ref("");
const managementData = ref({
  stats: {},
  applications: [],
  cityAgents: []
});
const applicationsPagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
const cityAgentsPagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const stats = computed(() => managementData.value.stats || {});
const applications = computed(() =>
  (managementData.value.applications || []).filter((item) => (item.application?.status || item.Application?.Status || "pending") === "pending")
);
const cityAgents = computed(() => managementData.value.cityAgents || []);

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
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

function memberName(item) {
  return item?.name || item?.Name || item?.member?.name || item?.member?.Name || "--";
}

function memberPhone(item) {
  return item?.phone || item?.Phone || item?.member?.phone || item?.member?.Phone || "--";
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams({
      applicationPage: String(applicationsPagination.value.page || 1),
      applicationPageSize: String(applicationsPagination.value.pageSize || 20),
      cityAgentPage: String(cityAgentsPagination.value.page || 1),
      cityAgentPageSize: String(cityAgentsPagination.value.pageSize || 20)
    });
    if (search.value.trim()) params.set("query", search.value.trim());
    const result = await api(`/api/admin/city-agents?${params}`);
    managementData.value = {
      stats: result.stats || result.Stats || {},
      applications: result.applications || result.Applications || [],
      cityAgents: result.cityAgents || result.CityAgents || []
    };
    applicationsPagination.value = {
      page: Number(result.applicationsPagination?.page || result.ApplicationsPagination?.Page || applicationsPagination.value.page || 1),
      pageSize: Number(result.applicationsPagination?.pageSize || result.ApplicationsPagination?.PageSize || applicationsPagination.value.pageSize || 20),
      totalCount: Number(result.applicationsPagination?.totalCount || result.ApplicationsPagination?.TotalCount || 0),
      totalPages: Number(result.applicationsPagination?.totalPages || result.ApplicationsPagination?.TotalPages || 0)
    };
    cityAgentsPagination.value = {
      page: Number(result.cityAgentsPagination?.page || result.CityAgentsPagination?.Page || cityAgentsPagination.value.page || 1),
      pageSize: Number(result.cityAgentsPagination?.pageSize || result.CityAgentsPagination?.PageSize || cityAgentsPagination.value.pageSize || 20),
      totalCount: Number(result.cityAgentsPagination?.totalCount || result.CityAgentsPagination?.TotalCount || 0),
      totalPages: Number(result.cityAgentsPagination?.totalPages || result.CityAgentsPagination?.TotalPages || 0)
    };
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  applicationsPagination.value.page = 1;
  cityAgentsPagination.value.page = 1;
  refresh();
}

function changeApplicationsPage(page) {
  applicationsPagination.value.page = page;
  refresh();
}

function changeApplicationsPageSize(pageSize) {
  applicationsPagination.value.page = 1;
  applicationsPagination.value.pageSize = pageSize;
  refresh();
}

function changeCityAgentsPage(page) {
  cityAgentsPagination.value.page = page;
  refresh();
}

function changeCityAgentsPageSize(pageSize) {
  cityAgentsPagination.value.page = 1;
  cityAgentsPagination.value.pageSize = pageSize;
  refresh();
}

async function reviewApplication(applicationId, status) {
  actioning.value = true;
  try {
    await api(`/api/admin/promotion-applications/${applicationId}/review`, {
      method: "POST",
      body: JSON.stringify({ status, reviewNote: status === "approved" ? "城市代理审核通过" : "城市代理审核驳回" })
    });
    setFeedback(status === "approved" ? "城市代理申请已通过" : "城市代理申请已驳回");
    await refresh();
  } finally {
    actioning.value = false;
  }
}

onMounted(refresh);
</script>

<template>
  <div class="promotion-page">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">城市代理管理</div>
        <h2>城市代理审核与团队查看</h2>
        <p>管理城市代理申请，查看当前城市覆盖和城市代理佣金承接情况。</p>
      </div>
      <div class="hero-actions">
        <input v-model="search" placeholder="搜索城市、会员姓名、手机号" />
        <button class="primary" :disabled="loading" @click="handleSearch">{{ loading ? "加载中..." : "刷新数据" }}</button>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card"><span>城市代理总数</span><strong>{{ stats.totalCityAgents || 0 }}</strong></article>
      <article class="stat-card"><span>待审核申请</span><strong>{{ stats.pendingApplications || 0 }}</strong></article>
      <article class="stat-card"><span>覆盖城市数</span><strong>{{ stats.coveredCities || 0 }}</strong></article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div class="panel-kicker">申请审核</div>
        <h3>城市代理申请单</h3>
      </div>
      <div v-if="applications.length" class="card-grid">
        <article v-for="item in applications" :key="item.application?.id || item.Application?.Id" class="entity-card">
          <div class="entity-top">
            <div>
              <h4>{{ memberName(item.member || item.Member) }}</h4>
              <p>{{ memberPhone(item.member || item.Member) }}</p>
            </div>
            <span class="status-chip">{{ item.application?.status || item.Application?.Status || "pending" }}</span>
          </div>
          <div class="entity-meta">
            <span>申请城市：{{ item.application?.cityName || item.Application?.CityName || "未填写" }}</span>
            <span>申请时间：{{ (item.application?.createdAt || item.Application?.CreatedAt || "").slice(0, 10) || "--" }}</span>
          </div>
          <p class="entity-copy">{{ item.application?.reason || item.Application?.Reason || "未填写申请说明" }}</p>
          <div class="entity-actions" v-if="(item.application?.status || item.Application?.Status) === 'pending'">
            <button class="primary small" :disabled="actioning" @click="reviewApplication(item.application?.id || item.Application?.Id, 'approved')">通过</button>
            <button class="ghost small" :disabled="actioning" @click="reviewApplication(item.application?.id || item.Application?.Id, 'rejected')">驳回</button>
          </div>
        </article>
      </div>
      <div v-else class="empty-state">暂无城市代理申请</div>
      <PaginationBar
        :page="applicationsPagination.page"
        :page-size="applicationsPagination.pageSize"
        :total-count="applicationsPagination.totalCount"
        :total-pages="applicationsPagination.totalPages"
        @change-page="changeApplicationsPage"
        @change-page-size="changeApplicationsPageSize"
      />
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div class="panel-kicker">城市代理列表</div>
        <h3>已生效城市代理</h3>
      </div>
      <div v-if="cityAgents.length" class="card-grid">
        <article v-for="item in cityAgents" :key="item.member?.id || item.Member?.Id" class="entity-card">
          <div class="entity-top">
            <div>
              <h4>{{ memberName(item.member || item.Member) }}</h4>
              <p>{{ memberPhone(item.member || item.Member) }}</p>
            </div>
            <span class="status-chip active">{{ item.member?.cityName || item.Member?.CityName || "未设置城市" }}</span>
          </div>
          <div class="metric-grid">
            <div class="metric-item"><span>团队人数</span><strong>{{ item.cityMembers || item.CityMembers || 0 }}</strong></div>
            <div class="metric-item"><span>冻结佣金</span><strong>¥{{ Number(item.frozenCommission || item.FrozenCommission || 0).toFixed(2) }}</strong></div>
            <div class="metric-item"><span>待结算佣金</span><strong>¥{{ Number(item.settleableCommission || item.SettleableCommission || 0).toFixed(2) }}</strong></div>
          </div>
        </article>
      </div>
      <div v-else class="empty-state">暂无城市代理</div>
      <PaginationBar
        :page="cityAgentsPagination.page"
        :page-size="cityAgentsPagination.pageSize"
        :total-count="cityAgentsPagination.totalCount"
        :total-pages="cityAgentsPagination.totalPages"
        @change-page="changeCityAgentsPage"
        @change-page-size="changeCityAgentsPageSize"
      />
    </section>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.promotion-page,.stats-grid,.card-grid,.hero-actions,.metric-grid,.entity-meta,.entity-actions{display:grid;gap:16px}
.hero-card,.panel-card,.stat-card,.entity-card{border-radius:28px;background:rgba(255,255,255,.94);border:1px solid rgba(148,163,184,.14);box-shadow:0 18px 36px rgba(15,23,42,.08);padding:22px}
.hero-kicker,.panel-kicker{font-size:13px;font-weight:800;color:#0f766e}
.hero-card h2,.entity-card h4{margin:8px 0 0;color:#0f172a}
.hero-card p,.entity-copy,.entity-top p,.feedback,.empty-state{color:#64748b;line-height:1.7}
.hero-actions{grid-template-columns:minmax(0,1fr) 160px}
.stats-grid{grid-template-columns:repeat(3,minmax(0,1fr))}
.stat-card span,.metric-item span{color:#64748b;font-size:14px}
.stat-card strong,.metric-item strong{display:block;margin-top:10px;font-size:28px;color:#0f172a}
.card-grid{grid-template-columns:repeat(auto-fit,minmax(280px,1fr))}
.entity-top{display:flex;justify-content:space-between;gap:12px}
.status-chip{border-radius:999px;padding:8px 12px;background:rgba(148,163,184,.12);color:#334155;font-size:13px;font-weight:800}
.status-chip.active{background:rgba(16,185,129,.12);color:#047857}
.entity-meta{grid-template-columns:repeat(2,minmax(0,1fr));color:#475569;font-size:14px}
.entity-actions{grid-template-columns:repeat(2,minmax(0,120px))}
input{width:100%;border:1px solid rgba(148,163,184,.28);background:rgba(248,250,252,.94);border-radius:18px;padding:14px 16px;font:inherit}
button{border:none;border-radius:18px;padding:14px 18px;font:inherit;font-weight:800;cursor:pointer}
.primary{color:#fff;background:linear-gradient(135deg,#10233f,#0f8f79)}
.ghost{color:#10233f;background:#fff;border:1px solid rgba(148,163,184,.24)}
.small{padding:10px 14px}
@media (max-width: 1200px){.hero-actions,.stats-grid{grid-template-columns:1fr}}
</style>
