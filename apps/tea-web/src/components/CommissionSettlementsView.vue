<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const feedback = ref("");
const search = ref("");
const settlementData = ref({ stats: {}, settlements: [] });
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const stats = computed(() => settlementData.value.stats || {});
const settlements = computed(() => settlementData.value.settlements || []);

async function api(path) {
  const response = await fetch(apiUrl(path));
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

function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function formatDateTime(value) {
  if (!value) return "--";
  return new Date(value).toLocaleString();
}

function memberName(item) {
  return item?.name || item?.Name || "--";
}

function memberPhone(item) {
  return item?.phone || item?.Phone || "--";
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams({
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });
    if (search.value.trim()) params.set("query", search.value.trim());
    const result = await api(`/api/admin/commission-settlements?${params}`);
    settlementData.value = {
      stats: result.stats || result.Stats || {},
      settlements: result.settlements || result.Settlements || []
    };
    pagination.value = {
      page: Number(result.pagination?.page || result.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
      totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
    };
  } catch (error) {
    setFeedback(error.message || "加载结算单失败");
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

onMounted(refresh);
</script>

<template>
  <div class="page-grid">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">结算单管理</div>
        <h2>佣金结算单与归档记录</h2>
        <p>集中查看已经完成的佣金结算单、受益会员、结算金额和归档明细，形成完整的推广收益留痕。</p>
      </div>

      <div class="toolbar-card">
        <div class="toolbar-grid">
          <input v-model="search" placeholder="搜索结算单号、受益会员姓名、手机号、城市" />
          <button class="primary" :disabled="loading" @click="handleSearch">
            {{ loading ? "刷新中..." : "刷新结算单" }}
          </button>
        </div>
      </div>
    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>结算单总数</span>
        <strong>{{ Number(stats.totalSettlements || 0) }}</strong>
      </article>
      <article class="stat-card">
        <span>结算总金额</span>
        <strong>{{ formatCurrency(stats.totalAmount) }}</strong>
      </article>
      <article class="stat-card">
        <span>受益会员数</span>
        <strong>{{ Number(stats.totalBeneficiaries || 0) }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">结算单列表</div>
          <h3>推广收益结算归档</h3>
        </div>
        <div class="panel-note">{{ Number(pagination.totalCount || settlements.length) }} 笔结算单</div>
      </div>

      <div v-if="settlements.length" class="settlement-grid">
        <article
          v-for="item in settlements"
          :key="item.settlement?.id || item.Settlement?.Id"
          class="settlement-card"
        >
          <div class="settlement-head">
            <div>
              <div class="settlement-title">
                <strong>{{ item.settlement?.id || item.Settlement?.Id || "--" }}</strong>
                <span class="status-chip">已完成</span>
              </div>
              <p>受益会员：{{ memberName(item.beneficiary || item.Beneficiary) }} / {{ memberPhone(item.beneficiary || item.Beneficiary) }}</p>
            </div>
            <div class="amount-box">
              <span>结算金额</span>
              <strong>{{ formatCurrency(item.settlement?.totalAmount || item.Settlement?.TotalAmount) }}</strong>
            </div>
          </div>

          <div class="meta-grid">
            <div class="meta-item">
              <span>创建时间</span>
              <strong>{{ formatDateTime(item.settlement?.createdAt || item.Settlement?.CreatedAt) }}</strong>
              <small>完成时间：{{ formatDateTime(item.settlement?.completedAt || item.Settlement?.CompletedAt) }}</small>
            </div>
            <div class="meta-item">
              <span>归档数量</span>
              <strong>{{ item.recordCount || item.RecordCount || 0 }} 条佣金记录</strong>
              <small>用于本次结算归档的佣金记录总数</small>
            </div>
            <div class="meta-item">
              <span>所属城市</span>
              <strong>{{ item.beneficiary?.cityName || item.Beneficiary?.CityName || "未绑定城市" }}</strong>
              <small>会员身份：{{ item.beneficiary?.promotionRoleLabel || item.Beneficiary?.PromotionRoleLabel || item.beneficiary?.promotionRole || item.Beneficiary?.PromotionRole || "--" }}</small>
            </div>
            <div class="meta-item">
              <span>关联支付单</span>
              <strong>{{ (item.relatedPayments || item.RelatedPayments || []).length }} 笔</strong>
              <small>
                {{
                  (item.relatedPayments || item.RelatedPayments || [])
                    .slice(0, 3)
                    .map(payment => payment?.id || payment?.Id)
                    .join(" / ") || "暂无关联支付单"
                }}
              </small>
            </div>
          </div>

          <div class="records-panel">
            <div class="records-title">结算明细</div>
            <div class="records-list">
              <div
                v-for="record in (item.records || item.Records || [])"
                :key="record.id || record.Id"
                class="record-row"
              >
                <div>
                  <strong>{{ record.paymentId || record.PaymentId || "--" }}</strong>
                  <small>{{ record.cityName || record.CityName || "未绑定城市" }} / {{ record.level || record.Level || 0 }} 级佣金</small>
                </div>
                <span>{{ formatCurrency(record.amount || record.Amount) }}</span>
              </div>
            </div>
          </div>
        </article>
      </div>

      <div v-else class="empty-state">暂无结算单记录</div>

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
.settlement-grid {
  display: grid;
  gap: 18px;
}

.hero-card,
.panel-card,
.stat-card,
.settlement-card {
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
  grid-template-columns: minmax(0, 1fr) 160px;
  gap: 14px;
}

.feedback {
  margin-top: 14px;
  font-size: 14px;
  color: #0f766e;
  font-weight: 700;
}

.stats-grid {
  grid-template-columns: repeat(3, minmax(0, 1fr));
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
  font-size: 30px;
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

.settlement-grid {
  grid-template-columns: repeat(auto-fit, minmax(360px, 1fr));
}

.settlement-card {
  padding: 22px;
}

.settlement-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 18px;
}

.settlement-title {
  display: flex;
  align-items: center;
  gap: 10px;
}

.settlement-title strong {
  font-size: 22px;
  color: #0f172a;
}

.settlement-head p {
  margin: 8px 0 0;
  color: #64748b;
}

.status-chip {
  border-radius: 999px;
  padding: 8px 12px;
  background: rgba(16, 185, 129, 0.12);
  color: #047857;
  font-size: 13px;
  font-weight: 800;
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

.records-panel {
  margin-top: 18px;
  border-radius: 22px;
  background: linear-gradient(135deg, rgba(240, 249, 255, 0.7), rgba(248, 250, 252, 0.92));
  border: 1px solid rgba(148, 163, 184, 0.16);
  padding: 16px 18px;
}

.records-title {
  font-size: 15px;
  font-weight: 800;
  color: #0f172a;
}

.records-list {
  display: grid;
  gap: 12px;
  margin-top: 12px;
}

.record-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  border-radius: 16px;
  background: rgba(255, 255, 255, 0.78);
  border: 1px solid rgba(148, 163, 184, 0.12);
  padding: 12px 14px;
}

.record-row strong {
  display: block;
  color: #0f172a;
}

.record-row small {
  display: block;
  margin-top: 4px;
  color: #64748b;
}

.record-row span {
  color: #0f172a;
  font-weight: 800;
}

.empty-state {
  border-radius: 24px;
  background: rgba(248, 250, 252, 0.78);
  padding: 48px 24px;
  text-align: center;
}

input {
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
    grid-template-columns: 1fr;
  }

  .toolbar-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 720px) {
  .meta-grid {
    grid-template-columns: 1fr;
  }

  .hero-card h2,
  .panel-head h3 {
    font-size: 28px;
  }

  .settlement-head {
    flex-direction: column;
  }

  .amount-box {
    text-align: left;
  }
}
</style>
