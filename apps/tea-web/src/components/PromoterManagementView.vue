<script setup>
import { computed, onMounted, reactive, ref } from "vue";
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
  promoters: [],
  members: []
});
const applicationsPagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
const promotersPagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const bindingForm = reactive({
  memberId: "",
  referrerMemberId: "",
  cityAgentMemberId: "",
  cityName: ""
});

const stats = computed(() => managementData.value.stats || {});
const applications = computed(() =>
  (managementData.value.applications || []).filter((item) => (item.application?.status || item.Application?.Status || "pending") === "pending")
);
const promoters = computed(() => managementData.value.promoters || []);
const members = computed(() => managementData.value.members || []);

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

function memberId(item) {
  return item?.id || item?.Id || item?.member?.id || item?.member?.Id || "";
}

function memberCode(item) {
  return String(memberId(item)).replace(/^member-/i, "") || "--";
}

function roleLabel(member) {
  const role = member?.promotionRole || member?.PromotionRole || "";
  if (role === "city_agent") return "城市代理商";
  if (role === "promoter") return "专业推广员";
  return "普通用户";
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams({
      applicationPage: String(applicationsPagination.value.page || 1),
      applicationPageSize: String(applicationsPagination.value.pageSize || 20),
      promoterPage: String(promotersPagination.value.page || 1),
      promoterPageSize: String(promotersPagination.value.pageSize || 20)
    });
    if (search.value.trim()) params.set("query", search.value.trim());
    const result = await api(`/api/admin/promoters?${params}`);
    managementData.value = {
      stats: result.stats || result.Stats || {},
      applications: result.applications || result.Applications || [],
      promoters: result.promoters || result.Promoters || [],
      members: result.members || result.Members || []
    };
    applicationsPagination.value = {
      page: Number(result.applicationsPagination?.page || result.ApplicationsPagination?.Page || applicationsPagination.value.page || 1),
      pageSize: Number(result.applicationsPagination?.pageSize || result.ApplicationsPagination?.PageSize || applicationsPagination.value.pageSize || 20),
      totalCount: Number(result.applicationsPagination?.totalCount || result.ApplicationsPagination?.TotalCount || 0),
      totalPages: Number(result.applicationsPagination?.totalPages || result.ApplicationsPagination?.TotalPages || 0)
    };
    promotersPagination.value = {
      page: Number(result.promotersPagination?.page || result.PromotersPagination?.Page || promotersPagination.value.page || 1),
      pageSize: Number(result.promotersPagination?.pageSize || result.PromotersPagination?.PageSize || promotersPagination.value.pageSize || 20),
      totalCount: Number(result.promotersPagination?.totalCount || result.PromotersPagination?.TotalCount || 0),
      totalPages: Number(result.promotersPagination?.totalPages || result.PromotersPagination?.TotalPages || 0)
    };
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  applicationsPagination.value.page = 1;
  promotersPagination.value.page = 1;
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

function changePromotersPage(page) {
  promotersPagination.value.page = page;
  refresh();
}

function changePromotersPageSize(pageSize) {
  promotersPagination.value.page = 1;
  promotersPagination.value.pageSize = pageSize;
  refresh();
}

async function reviewApplication(applicationId, status) {
  actioning.value = true;
  try {
    await api(`/api/admin/promotion-applications/${applicationId}/review`, {
      method: "POST",
      body: JSON.stringify({ status, reviewNote: status === "approved" ? "后台审核通过" : "后台审核驳回" })
    });
    setFeedback(status === "approved" ? "推广员申请已通过" : "推广员申请已驳回");
    await refresh();
  } finally {
    actioning.value = false;
  }
}

async function saveBinding() {
  if (!bindingForm.memberId.trim()) {
    setFeedback("请输入需要调整归属的会员 ID");
    return;
  }

  actioning.value = true;
  try {
    await api(`/api/admin/relation-bindings/${bindingForm.memberId.trim()}`, {
      method: "POST",
      body: JSON.stringify({
        referrerMemberId: bindingForm.referrerMemberId.trim() || null,
        cityAgentMemberId: bindingForm.cityAgentMemberId.trim() || null,
        cityName: bindingForm.cityName.trim() || null
      })
    });
    setFeedback("推广归属关系已更新");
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
        <div class="hero-kicker">推广员管理</div>
        <h2>专业推广员审核与归属管理</h2>
        <p>审核普通用户升级为推广员，查看直属团队与冻结佣金，并支持人工调整会员归属。</p>
      </div>
      <div class="hero-actions">
        <input v-model="search" placeholder="搜索会员姓名、手机号、城市" />
        <button class="primary" :disabled="loading" @click="handleSearch">{{ loading ? "加载中..." : "刷新数据" }}</button>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>推广员总数</span>
        <strong>{{ stats.totalPromoters || 0 }}</strong>
      </article>
      <article class="stat-card">
        <span>待审核申请</span>
        <strong>{{ stats.pendingApplications || 0 }}</strong>
      </article>
      <article class="stat-card">
        <span>已激活推广员</span>
        <strong>{{ stats.activePromoters || 0 }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">申请审核</div>
          <h3>推广员申请单</h3>
        </div>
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
      <div v-else class="empty-state">暂无推广员申请</div>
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
        <div>
          <div class="panel-kicker">推广员列表</div>
          <h3>已生效推广员</h3>
        </div>
      </div>
      <div v-if="promoters.length" class="card-grid">
        <article v-for="item in promoters" :key="item.member?.id || item.Member?.Id" class="entity-card">
          <div class="entity-top">
            <div>
              <h4>{{ memberName(item.member || item.Member) }}</h4>
              <p>{{ memberPhone(item.member || item.Member) }}</p>
            </div>
            <span class="status-chip active">{{ roleLabel(item.member || item.Member) }}</span>
          </div>
          <div class="metric-grid">
            <div class="metric-item">
              <span>直属人数</span>
              <strong>{{ item.directMembers || item.DirectMembers || 0 }}</strong>
            </div>
            <div class="metric-item">
              <span>冻结佣金</span>
              <strong>¥{{ Number(item.frozenCommission || item.FrozenCommission || 0).toFixed(2) }}</strong>
            </div>
            <div class="metric-item">
              <span>待结算佣金</span>
              <strong>¥{{ Number(item.settleableCommission || item.SettleableCommission || 0).toFixed(2) }}</strong>
            </div>
          </div>
        </article>
      </div>
      <div v-else class="empty-state">暂无专业推广员</div>
      <PaginationBar
        :page="promotersPagination.page"
        :page-size="promotersPagination.pageSize"
        :total-count="promotersPagination.totalCount"
        :total-pages="promotersPagination.totalPages"
        @change-page="changePromotersPage"
        @change-page-size="changePromotersPageSize"
      />
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">人工调整</div>
          <h3>会员归属关系调整</h3>
        </div>
      </div>
      <div class="binding-grid">
        <input v-model="bindingForm.memberId" placeholder="会员 ID" />
        <input v-model="bindingForm.referrerMemberId" placeholder="直属推荐人 ID（推广员/城市代理）" />
        <input v-model="bindingForm.cityAgentMemberId" placeholder="城市代理 ID" />
        <input v-model="bindingForm.cityName" placeholder="所属城市" />
        <button class="primary" :disabled="actioning" @click="saveBinding">保存归属关系</button>
      </div>
      <div class="helper-list">
        <span v-for="member in members.slice(0, 8)" :key="member.id || member.Id" class="helper-chip">
          {{ memberName(member) }} / {{ memberCode(member) }}
        </span>
      </div>
    </section>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.promotion-page,
.stats-grid,
.card-grid {
  display: grid;
  gap: 16px;
}

.hero-card,
.panel-card,
.stat-card,
.entity-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card,
.stat-card,
.entity-card {
  padding: 22px;
}

.hero-card {
  display: grid;
  gap: 16px;
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.panel-head h3,
.entity-card h4 {
  margin: 8px 0 0;
  color: #0f172a;
}

.hero-card p,
.entity-copy,
.entity-top p,
.feedback,
.empty-state {
  color: #64748b;
  line-height: 1.7;
}

.hero-actions,
.stats-grid,
.binding-grid,
.metric-grid,
.entity-meta,
.entity-actions {
  display: grid;
  gap: 12px;
}

.hero-actions {
  grid-template-columns: minmax(0, 1fr) 160px;
}

.stats-grid {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}

.stat-card span,
.metric-item span {
  color: #64748b;
  font-size: 14px;
}

.stat-card strong,
.metric-item strong {
  margin-top: 10px;
  display: block;
  font-size: 28px;
  color: #0f172a;
}

.panel-head {
  margin-bottom: 16px;
}

.card-grid {
  grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
}

.entity-top {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  align-items: start;
}

.entity-top p,
.entity-copy {
  margin: 6px 0 0;
}

.status-chip {
  border-radius: 999px;
  padding: 8px 12px;
  background: rgba(148, 163, 184, 0.12);
  color: #334155;
  font-size: 13px;
  font-weight: 800;
}

.status-chip.active {
  background: rgba(16, 185, 129, 0.12);
  color: #047857;
}

.entity-meta {
  grid-template-columns: repeat(2, minmax(0, 1fr));
  margin-top: 14px;
  color: #475569;
  font-size: 14px;
}

.entity-actions {
  grid-template-columns: repeat(2, minmax(0, 120px));
  margin-top: 16px;
}

.binding-grid {
  grid-template-columns: repeat(5, minmax(0, 1fr));
}

.helper-list {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 14px;
}

.helper-chip {
  padding: 8px 12px;
  border-radius: 999px;
  background: rgba(241, 245, 249, 0.96);
  color: #475569;
  font-size: 13px;
}

input {
  width: 100%;
  border: 1px solid rgba(148, 163, 184, 0.28);
  background: rgba(248, 250, 252, 0.94);
  border-radius: 18px;
  padding: 14px 16px;
  font: inherit;
}

button {
  border: none;
  border-radius: 18px;
  padding: 14px 18px;
  font: inherit;
  font-weight: 800;
  cursor: pointer;
}

.primary {
  color: white;
  background: linear-gradient(135deg, #10233f, #0f8f79);
}

.ghost {
  color: #10233f;
  background: rgba(255, 255, 255, 0.98);
  border: 1px solid rgba(148, 163, 184, 0.24);
}

.small {
  padding: 10px 14px;
}

@media (max-width: 1200px) {
  .hero-actions,
  .binding-grid,
  .stats-grid {
    grid-template-columns: 1fr;
  }
}
</style>
