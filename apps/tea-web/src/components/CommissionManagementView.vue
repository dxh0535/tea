<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const settlingMemberId = ref("");
const feedback = ref("");
const search = ref("");
const status = ref("");
const commissionData = ref({ stats: {}, records: [] });
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const stats = computed(() => commissionData.value.stats || {});
const records = computed(() => commissionData.value.records || []);

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    method: options.method || "GET",
    headers: {
      "Content-Type": "application/json",
      ...(options.headers || {})
    },
    body: options.body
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

function memberName(member) {
  return member?.name || member?.Name || "--";
}

function memberPhone(member) {
  return member?.phone || member?.Phone || "--";
}

function recordValue(item, key) {
  return item?.record?.[key] ?? item?.Record?.[key.charAt(0).toUpperCase() + key.slice(1)];
}

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function formatDateTime(value) {
  if (!value) return "--";
  return new Date(value).toLocaleString();
}

function statusLabel(value) {
  switch (value) {
    case "frozen":
      return "冻结中";
    case "settleable":
      return "待结算";
    case "settled":
      return "已结算";
    case "invalid":
      return "已失效";
    default:
      return value || "--";
  }
}

function statusClass(value) {
  switch (value) {
    case "settled":
      return "settled";
    case "settleable":
      return "settleable";
    case "invalid":
      return "invalid";
    default:
      return "frozen";
  }
}

function beneficiaryIdOf(item) {
  return item?.beneficiary?.id || item?.Beneficiary?.Id || recordValue(item, "beneficiaryMemberId") || "";
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams();
    if (search.value.trim()) params.set("query", search.value.trim());
    if (status.value) params.set("status", status.value);
    params.set("page", String(pagination.value.page || 1));
    params.set("pageSize", String(pagination.value.pageSize || 20));
    const result = await api(`/api/admin/commissions${params.toString() ? `?${params}` : ""}`);
    commissionData.value = {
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
    setFeedback(error.message || "加载佣金数据失败");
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

async function settleByBeneficiary(item) {
  const beneficiaryMemberId = beneficiaryIdOf(item);
  if (!beneficiaryMemberId) {
    setFeedback("当前记录缺少受益会员信息，暂时无法结算。");
    return;
  }

  settlingMemberId.value = beneficiaryMemberId;

  try {
    const result = await api("/api/admin/commissions/settle", {
      method: "POST",
      body: JSON.stringify({ beneficiaryMemberId })
    });
    const settledCount = result?.SettledCount || result?.settledCount || 0;
    const settlementId = result?.Settlement?.Id || result?.settlement?.id || "--";
    setFeedback(`${memberName(item.beneficiary || item.Beneficiary)} 的待结算佣金已完成结算，共处理 ${settledCount} 条，结算单号 ${settlementId}。`);
    await refresh();
  } catch (error) {
    setFeedback(error.message || "佣金结算失败");
  } finally {
    settlingMemberId.value = "";
  }
}

onMounted(refresh);
</script>

<template>
  <div class="page-grid">
    <section class="hero-card">
      <div class="hero-copy">
        <div class="hero-kicker">佣金管理</div>
        <h2>推广收益与结算中心</h2>
        <p>统一查看推广员佣金、城市代理佣金的冻结、待结算和已结算状态，并支持按受益会员执行佣金结算。</p>
      </div>

      <div class="toolbar-card">
        <div class="toolbar-grid">
          <input v-model="search" placeholder="搜索受益会员、来源会员、手机号、订单号、会话号" />
          <select v-model="status">
            <option value="">全部状态</option>
            <option value="frozen">冻结中</option>
            <option value="settleable">待结算</option>
            <option value="settled">已结算</option>
            <option value="invalid">已失效</option>
          </select>
          <button class="primary" :disabled="loading" @click="handleSearch">
            {{ loading ? "刷新中..." : "刷新佣金" }}
          </button>
        </div>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>佣金总额</span>
        <strong>{{ formatCurrency(stats.totalAmount) }}</strong>
      </article>
      <article class="stat-card">
        <span>冻结佣金</span>
        <strong>{{ formatCurrency(stats.frozenAmount) }}</strong>
      </article>
      <article class="stat-card">
        <span>待结算佣金</span>
        <strong>{{ formatCurrency(stats.settleableAmount) }}</strong>
      </article>
      <article class="stat-card">
        <span>已结算佣金</span>
        <strong>{{ formatCurrency(stats.settledAmount) }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">佣金列表</div>
          <h3>推广收益明细</h3>
        </div>
        <div class="panel-note">{{ Number(pagination.totalCount || records.length) }} 条记录</div>
      </div>

      <div v-if="records.length" class="record-grid">
        <article
          v-for="item in records"
          :key="recordValue(item, 'id')"
          class="record-card"
        >
          <div class="record-head">
            <div>
              <div class="record-title">
                <strong>{{ memberName(item.beneficiary || item.Beneficiary) }}</strong>
                <span :class="['status-chip', statusClass(recordValue(item, 'status'))]">
                  {{ statusLabel(recordValue(item, "status")) }}
                </span>
              </div>
              <p>来源会员：{{ memberName(item.sourceMember || item.SourceMember) }} / {{ memberPhone(item.sourceMember || item.SourceMember) }}</p>
            </div>
            <div class="amount-box">
              <span>佣金金额</span>
              <strong>{{ formatCurrency(recordValue(item, "amount")) }}</strong>
            </div>
          </div>

          <div class="meta-grid">
            <div class="meta-item">
              <span>受益会员</span>
              <strong>{{ memberName(item.beneficiary || item.Beneficiary) }}</strong>
              <small>{{ memberPhone(item.beneficiary || item.Beneficiary) }}</small>
            </div>
            <div class="meta-item">
              <span>佣金层级</span>
              <strong>{{ recordValue(item, "level") }} 级</strong>
              <small>{{ recordValue(item, "beneficiaryRole") || "--" }}</small>
            </div>
            <div class="meta-item">
              <span>所属城市</span>
              <strong>{{ recordValue(item, "cityName") || "未绑定城市" }}</strong>
              <small>支付单：{{ recordValue(item, "paymentId") || "--" }}</small>
            </div>
            <div class="meta-item">
              <span>创建时间</span>
              <strong>{{ formatDateTime(recordValue(item, "createdAt")) }}</strong>
              <small>结算时间：{{ formatDateTime(recordValue(item, "settledAt")) }}</small>
            </div>
          </div>

          <div class="settlement-card">
            <div class="settlement-copy">
              <span>结算留痕</span>
              <strong>{{ recordValue(item, "settlementId") || "尚未生成结算单" }}</strong>
              <small>
                {{ recordValue(item, "settlementId") ? "该笔佣金已归档到结算单中。" : "当前记录尚未结算，可在满足签收条件后执行结算。" }}
              </small>
            </div>
            <button
              v-if="recordValue(item, 'status') === 'settleable'"
              class="primary settle-button"
              :disabled="settlingMemberId === beneficiaryIdOf(item)"
              @click="settleByBeneficiary(item)"
            >
              {{ settlingMemberId === beneficiaryIdOf(item) ? "结算中..." : "按受益人结算全部待结算佣金" }}
            </button>
          </div>
        </article>
      </div>

      <div v-else class="empty-state">暂无佣金记录</div>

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
.page-grid,
.stats-grid,
.record-grid {
  display: grid;
  gap: 18px;
}

.hero-card,
.panel-card,
.stat-card,
.record-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.95);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card {
  padding: 24px;
}

.hero-card {
  display: grid;
  gap: 18px;
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.panel-head h3 {
  margin: 10px 0 0;
  color: #0f172a;
  font-size: 34px;
}

.hero-card p,
.feedback,
.empty-state {
  margin: 0;
  color: #64748b;
  line-height: 1.8;
}

.toolbar-card {
  border-radius: 24px;
  background: rgba(248, 250, 252, 0.8);
  border: 1px solid rgba(148, 163, 184, 0.16);
  padding: 18px;
}

.toolbar-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 200px 150px;
  gap: 14px;
}

.feedback {
  margin-top: 14px;
  font-size: 14px;
  color: #0f766e;
  font-weight: 700;
}

.stats-grid {
  grid-template-columns: repeat(4, minmax(0, 1fr));
}

.stat-card {
  padding: 20px 22px;
}

.stat-card span,
.panel-note,
.meta-item span,
.amount-box span {
  color: #64748b;
  font-size: 14px;
}

.stat-card strong {
  display: block;
  margin-top: 10px;
  font-size: 28px;
  color: #0f172a;
}

.panel-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 18px;
}

.panel-note {
  border-radius: 999px;
  background: rgba(241, 245, 249, 0.9);
  padding: 8px 14px;
  font-weight: 800;
}

.record-grid {
  grid-template-columns: repeat(auto-fit, minmax(360px, 1fr));
}

.record-card {
  padding: 22px;
}

.record-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 18px;
}

.record-title {
  display: flex;
  align-items: center;
  gap: 10px;
}

.record-title strong {
  font-size: 22px;
  color: #0f172a;
}

.record-head p {
  margin: 8px 0 0;
  color: #64748b;
}

.status-chip {
  border-radius: 999px;
  padding: 8px 12px;
  font-size: 13px;
  font-weight: 800;
}

.status-chip.frozen {
  background: rgba(59, 130, 246, 0.12);
  color: #1d4ed8;
}

.status-chip.settleable {
  background: rgba(245, 158, 11, 0.14);
  color: #b45309;
}

.status-chip.settled {
  background: rgba(16, 185, 129, 0.12);
  color: #047857;
}

.status-chip.invalid {
  background: rgba(239, 68, 68, 0.12);
  color: #b91c1c;
}

.amount-box {
  min-width: 130px;
  text-align: right;
}

.amount-box strong {
  display: block;
  margin-top: 8px;
  color: #0f172a;
  font-size: 28px;
}

.meta-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 14px;
  margin-top: 18px;
}

.meta-item {
  border-radius: 20px;
  background: rgba(248, 250, 252, 0.85);
  border: 1px solid rgba(148, 163, 184, 0.16);
  padding: 14px 16px;
}

.meta-item strong {
  display: block;
  margin-top: 8px;
  color: #0f172a;
  font-size: 18px;
}

.meta-item small {
  display: block;
  margin-top: 6px;
  color: #64748b;
  line-height: 1.7;
}

.settlement-card {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  margin-top: 18px;
  border-radius: 22px;
  background: linear-gradient(135deg, rgba(240, 249, 255, 0.7), rgba(248, 250, 252, 0.92));
  border: 1px solid rgba(148, 163, 184, 0.16);
  padding: 16px 18px;
}

.settlement-copy span {
  display: block;
  color: #64748b;
  font-size: 14px;
}

.settlement-copy strong {
  display: block;
  margin-top: 8px;
  color: #0f172a;
  font-size: 18px;
}

.settlement-copy small {
  display: block;
  margin-top: 6px;
  color: #64748b;
  line-height: 1.7;
}

.settle-button {
  min-width: 220px;
}

.empty-state {
  border-radius: 24px;
  background: rgba(248, 250, 252, 0.78);
  padding: 48px 24px;
  text-align: center;
}

input,
select {
  width: 100%;
  border: 1px solid rgba(148, 163, 184, 0.24);
  border-radius: 18px;
  background: #fff;
  padding: 14px 16px;
  font-size: 15px;
  color: #0f172a;
  box-sizing: border-box;
}

.primary {
  border: none;
  border-radius: 18px;
  background: linear-gradient(135deg, #0f766e, #16a34a);
  color: #fff;
  font-size: 15px;
  font-weight: 800;
  cursor: pointer;
}

.primary:disabled {
  cursor: not-allowed;
  opacity: 0.72;
}

@media (max-width: 980px) {
  .stats-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .toolbar-grid {
    grid-template-columns: 1fr;
  }

  .settlement-card {
    flex-direction: column;
    align-items: stretch;
  }

  .settle-button {
    min-width: 0;
    width: 100%;
  }
}

@media (max-width: 720px) {
  .stats-grid,
  .meta-grid {
    grid-template-columns: 1fr;
  }

  .hero-card h2,
  .panel-head h3 {
    font-size: 28px;
  }

  .record-head {
    flex-direction: column;
  }

  .amount-box {
    text-align: left;
  }
}
</style>
