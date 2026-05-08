<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const feedback = ref("");
const search = ref("");
const transactionType = ref("");
const walletData = ref({ summary: {} });
const transactionData = ref({ pagination: {}, items: [] });
const transactionPaging = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const summary = computed(() => walletData.value.summary || {});
const transactionItems = computed(() => transactionData.value.items || []);

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: {
      "Content-Type": "application/json"
    },
    ...options
  });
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

function directionLabel(value) {
  return String(value || "").trim().toLowerCase() === "out" ? "支出" : "收入";
}

function referenceLabel(item) {
  const referenceType = item?.referenceType || item?.ReferenceType || "";
  const referenceId = item?.referenceId || item?.ReferenceId || "";
  if (!referenceId) return "--";
  switch (referenceType) {
    case "commission_settlement":
      return `结算单 ${referenceId}`;
    case "payment_order":
      return `支付单 ${referenceId}`;
    case "admin_recharge":
      return `后台充值 ${referenceId}`;
    default:
      return referenceId;
  }
}

async function refreshWalletSummary() {
  const result = await api("/api/admin/wallets?page=1&pageSize=1");
  walletData.value = {
    summary: result.summary || result.Summary || {}
  };
}

async function refreshTransactions() {
  const params = new URLSearchParams();
  if (search.value.trim()) params.set("query", search.value.trim());
  if (transactionType.value) params.set("type", transactionType.value);
  params.set("page", String(transactionPaging.value.page || 1));
  params.set("pageSize", String(transactionPaging.value.pageSize || 20));
  const result = await api(`/api/admin/wallet-transactions${params.toString() ? `?${params}` : ""}`);
  transactionData.value = {
    pagination: result.pagination || result.Pagination || {},
    items: result.items || result.Items || []
  };
  transactionPaging.value = {
    page: Number(result.pagination?.page || result.Pagination?.Page || transactionPaging.value.page || 1),
    pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || transactionPaging.value.pageSize || 20),
    totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
    totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
  };
}

async function refreshAll() {
  loading.value = true;
  try {
    await Promise.all([refreshWalletSummary(), refreshTransactions()]);
  } catch (error) {
    setFeedback(error.message || "加载钱包数据失败");
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  transactionPaging.value.page = 1;
  refreshAll();
}

function changeTransactionPage(page) {
  transactionPaging.value.page = page;
  refreshTransactions();
}

function changeTransactionPageSize(pageSize) {
  transactionPaging.value.page = 1;
  transactionPaging.value.pageSize = pageSize;
  refreshTransactions();
}

onMounted(refreshAll);
</script>

<template>
  <div class="page-grid">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">钱包管理</div>
        <h2>会员钱包总览与资金流水</h2>
        <p>这里保留平台钱包统计和资金变化记录。单会员资金操作已统一放到会员管理中处理。</p>
      </div>
      <div class="toolbar">
        <input v-model="search" placeholder="搜索会员姓名、手机号、会员编号" />
        <select v-model="transactionType">
          <option value="">全部流水类型</option>
          <option value="settlement_transfer_in">结算单转入</option>
          <option value="admin_recharge">后台充值</option>
          <option value="order_payment_out">订单支付扣款</option>
          <option value="order_refund_in">订单退款退回</option>
        </select>
        <button class="primary" :disabled="loading" @click="handleSearch">{{ loading ? "加载中..." : "刷新钱包" }}</button>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>会员总数</span>
        <strong>{{ Number(summary.totalMembers || 0) }}</strong>
      </article>
      <article class="stat-card">
        <span>开通钱包会员</span>
        <strong>{{ Number(summary.walletAccountCount || 0) }}</strong>
      </article>
      <article class="stat-card">
        <span>钱包总余额</span>
        <strong>{{ formatCurrency(summary.totalAvailableBalance || 0) }}</strong>
      </article>
      <article class="stat-card">
        <span>累计转入</span>
        <strong>{{ formatCurrency(summary.totalInAmount || 0) }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">钱包流水</div>
          <h3>资金变化记录</h3>
        </div>
        <span class="status-chip">{{ Number(transactionPaging.totalCount || 0) }} 条流水</span>
      </div>
      <div v-if="transactionItems.length" class="record-grid">
        <article v-for="item in transactionItems" :key="item.id || item.Id" class="record-card">
          <div class="row head">
            <div>
              <strong>{{ item.memberName || item.MemberName || "--" }}</strong>
              <p>{{ item.memberPhone || item.MemberPhone || "--" }}</p>
            </div>
            <span class="status-chip" :class="{ out: directionLabel(item.direction || item.Direction) === '支出' }">
              {{ directionLabel(item.direction || item.Direction) }}
            </span>
          </div>
          <div class="meta-grid">
            <span>流水类型：{{ item.typeLabel || item.TypeLabel || "--" }}</span>
            <span>关联单号：{{ referenceLabel(item) }}</span>
            <span>余额变化后：{{ formatCurrency(item.balanceAfter || item.BalanceAfter || 0) }}</span>
            <span>记录时间：{{ formatDateTime(item.createdAt || item.CreatedAt) }}</span>
          </div>
          <div class="amount-row">
            <span>流水金额</span>
            <strong>{{ formatCurrency(item.amount || item.Amount || 0) }}</strong>
          </div>
        </article>
      </div>
      <div v-else class="empty-state">暂无钱包流水</div>
      <PaginationBar
        :page="transactionPaging.page"
        :page-size="transactionPaging.pageSize"
        :total-count="transactionPaging.totalCount"
        :total-pages="transactionPaging.totalPages"
        @change-page="changeTransactionPage"
        @change-page-size="changeTransactionPageSize"
      />
    </section>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.page-grid,
.toolbar,
.stats-grid,
.record-grid,
.meta-grid {
  display: grid;
  gap: 16px;
}

.hero-card,
.panel-card,
.stat-card,
.record-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
  padding: 22px;
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.panel-card h3 {
  margin: 8px 0 0;
  color: #0f172a;
}

.hero-card p,
.feedback,
.empty-state,
.record-card p {
  color: #64748b;
  line-height: 1.7;
}

.toolbar {
  grid-template-columns: minmax(0, 1fr) 220px 160px;
}

.stats-grid {
  grid-template-columns: repeat(4, minmax(0, 1fr));
}

.stat-card span,
.amount-row span,
.meta-grid span {
  color: #64748b;
  font-size: 14px;
}

.stat-card strong,
.amount-row strong {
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
}

.record-grid {
  grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
}

.row.head {
  display: flex;
  justify-content: space-between;
  gap: 16px;
}

.status-chip {
  border-radius: 999px;
  padding: 8px 12px;
  background: rgba(16, 185, 129, 0.12);
  color: #047857;
  font-size: 13px;
  font-weight: 800;
  white-space: nowrap;
}

.status-chip.out {
  background: rgba(239, 68, 68, 0.12);
  color: #b91c1c;
}

.meta-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
  margin-top: 14px;
}

.amount-row {
  display: flex;
  justify-content: space-between;
  align-items: end;
  margin-top: 16px;
}

input,
select {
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
  color: #fff;
  background: linear-gradient(135deg, #10233f, #0f8f79);
}

@media (max-width: 1200px) {
  .toolbar,
  .stats-grid,
  .meta-grid {
    grid-template-columns: 1fr;
  }

  .panel-head,
  .row.head {
    flex-direction: column;
  }
}
</style>
