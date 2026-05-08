<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const feedback = ref("");
const search = ref("");
const status = ref("");
const pointData = ref({ stats: {}, records: [] });
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const stats = computed(() => pointData.value.stats || {});
const records = computed(() => pointData.value.records || []);

async function api(path) {
  const response = await fetch(apiUrl(path));
  const data = await response.json();
  if (!response.ok) throw new Error(data.message || data.Message || "请求失败");
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams();
    if (search.value.trim()) params.set("query", search.value.trim());
    if (status.value) params.set("status", status.value);
    params.set("page", String(pagination.value.page || 1));
    params.set("pageSize", String(pagination.value.pageSize || 20));
    const result = await api(`/api/admin/points${params.toString() ? `?${params}` : ""}`);
    pointData.value = {
      stats: result.stats || result.Stats || {},
      records: result.records || result.Records || []
    };
    pagination.value = {
      page: Number(result.pagination?.page || result.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
      totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
    };
  } catch (error) {
    setFeedback(error.message || "加载积分数据失败");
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

function memberName(item) {
  return item?.name || item?.Name || "--";
}

onMounted(refresh);
</script>

<template>
  <div class="page-grid">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">积分管理</div>
        <h2>普通用户积分奖励记录</h2>
        <p>普通用户邀请成功后只获得积分奖励，不参与现金佣金结算。</p>
      </div>
      <div class="toolbar">
        <input v-model="search" placeholder="搜索会员、手机号、订单号" />
        <select v-model="status">
          <option value="">全部状态</option>
          <option value="frozen">冻结中</option>
          <option value="settleable">可用中</option>
          <option value="settled">已结算</option>
          <option value="invalid">已失效</option>
        </select>
        <button class="primary" :disabled="loading" @click="handleSearch">{{ loading ? "加载中..." : "刷新积分" }}</button>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card"><span>积分总数</span><strong>{{ Number(stats.totalPoints || 0) }}</strong></article>
      <article class="stat-card"><span>冻结积分</span><strong>{{ Number(stats.frozenPoints || 0) }}</strong></article>
      <article class="stat-card"><span>可用积分</span><strong>{{ Number(stats.settleablePoints || 0) }}</strong></article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div class="panel-kicker">积分列表</div>
        <h3>邀请奖励明细</h3>
      </div>
      <div v-if="records.length" class="record-grid">
        <article v-for="item in records" :key="item.record?.id || item.Record?.Id" class="record-card">
          <div class="row head">
            <div>
              <strong>{{ memberName(item.beneficiary || item.Beneficiary) }}</strong>
              <p>来源会员：{{ memberName(item.sourceMember || item.SourceMember) }}</p>
            </div>
            <span class="status-chip">{{ item.record?.status || item.Record?.Status || "--" }}</span>
          </div>
          <div class="meta-grid">
            <span>支付单：{{ item.record?.paymentId || item.Record?.PaymentId || "--" }}</span>
            <span>创建时间：{{ (item.record?.createdAt || item.Record?.CreatedAt || "").slice(0, 19).replace('T', ' ') }}</span>
          </div>
          <div class="amount-row">
            <span>奖励积分</span>
            <strong>{{ Number(item.record?.points || item.Record?.Points || 0) }}</strong>
          </div>
        </article>
      </div>
      <div v-else class="empty-state">暂无积分记录</div>

      <PaginationBar
        :page="pagination.page"
        :page-size="pagination.pageSize"
        :total-count="pagination.totalCount"
        :total-pages="pagination.totalPages"
        @change-page="changePage"
        @change-page-size="changePageSize"
      />
    </section>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.page-grid,.stats-grid,.toolbar,.record-grid,.meta-grid{display:grid;gap:16px}
.hero-card,.panel-card,.stat-card,.record-card{border-radius:28px;background:rgba(255,255,255,.94);border:1px solid rgba(148,163,184,.14);box-shadow:0 18px 36px rgba(15,23,42,.08);padding:22px}
.hero-kicker,.panel-kicker{font-size:13px;font-weight:800;color:#0f766e}
.hero-card h2,.panel-card h3{margin:8px 0 0;color:#0f172a}
.hero-card p,.feedback,.empty-state,.record-card p{color:#64748b;line-height:1.7}
.toolbar{grid-template-columns:minmax(0,1fr) 220px 160px}
.stats-grid{grid-template-columns:repeat(3,minmax(0,1fr))}
.stat-card span,.amount-row span,.meta-grid span{color:#64748b;font-size:14px}
.stat-card strong,.amount-row strong{display:block;margin-top:10px;font-size:28px;color:#0f172a}
.record-grid{grid-template-columns:repeat(auto-fit,minmax(300px,1fr))}
.row.head{display:flex;justify-content:space-between;gap:16px}
.status-chip{border-radius:999px;padding:8px 12px;background:rgba(59,130,246,.12);color:#1d4ed8;font-size:13px;font-weight:800}
.meta-grid{grid-template-columns:repeat(2,minmax(0,1fr));margin-top:14px}
.amount-row{display:flex;justify-content:space-between;align-items:end;margin-top:16px}
input,select{width:100%;border:1px solid rgba(148,163,184,.28);background:rgba(248,250,252,.94);border-radius:18px;padding:14px 16px;font:inherit}
button{border:none;border-radius:18px;padding:14px 18px;font:inherit;font-weight:800;cursor:pointer}
.primary{color:#fff;background:linear-gradient(135deg,#10233f,#0f8f79)}
@media (max-width: 1200px){.toolbar,.stats-grid{grid-template-columns:1fr}}
</style>
