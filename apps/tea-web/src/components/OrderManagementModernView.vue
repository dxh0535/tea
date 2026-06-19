<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const admin = ref(JSON.parse(localStorage.getItem("tea-admin") || "null"));
const orderData = ref(null);
const feedback = ref("");
const loading = ref(false);
const search = ref("");
const paymentFilter = ref("all");
const fulfillmentFilter = ref("all");
const startDate = ref("");
const endDate = ref("");
const activeActionOrderId = ref("");
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
const shipmentForms = reactive({});
const refundForms = reactive({});

const statusTabs = [
  { key: "all", label: "全部订单", payment: "all", fulfillment: "all" },
  { key: "pending-pay", label: "待付款", payment: "pending", fulfillment: "all" },
  { key: "pending-ship", label: "待发货", payment: "all", fulfillment: "paid_pending_ship" },
  { key: "shipping", label: "配送中", payment: "all", fulfillment: "shipped" },
  { key: "completed", label: "已完成", payment: "all", fulfillment: "completed" },
  { key: "after-sale", label: "售后/退款", payment: "refunded", fulfillment: "all" }
];

const sessions = computed(() => orderData.value?.records || orderData.value?.Records || []);
const stats = computed(() => orderData.value?.stats || orderData.value?.Stats || {});
const activeStatusTab = computed(() => {
  const matched = statusTabs.find((item) => item.payment === paymentFilter.value && item.fulfillment === fulfillmentFilter.value);
  return matched?.key || "all";
});

const orderRecords = computed(() =>
  sessions.value
    .filter((item) => (item.plan || item.Plan) && (item.payment || item.Payment || item.fulfillment || item.Fulfillment))
    .map((item) => {
      const member = item.member || item.Member || {};
      const session = item.session || item.Session || {};
      const plan = item.plan || item.Plan || {};
      const payment = item.payment || item.Payment || {};
      const fulfillment = item.fulfillment || item.Fulfillment || null;

      return {
        id: payment.id || payment.Id || fulfillment?.id || fulfillment?.Id || session.id || session.Id,
        memberName: member.name || member.Name || "--",
        memberPhone: member.phone || member.Phone || "--",
        memberLevelLabel: payment.memberLevelLabel || payment.MemberLevelLabel || fulfillment?.memberLevelLabel || fulfillment?.MemberLevelLabel || "普通会员",
        address: [
          member.provinceName || member.ProvinceName,
          member.cityName || member.CityName,
          member.districtName || member.DistrictName,
          member.addressDetail || member.AddressDetail
        ].filter(Boolean).join(""),
        sessionNo: session.sessionNo || session.SessionNo || "--",
        queuedAt: session.queuedAt || session.QueuedAt || "",
        actualPaymentAmount: Number(payment.amount || payment.Amount || plan.totalPrice || plan.TotalPrice || 0),
        paymentId: payment.id || payment.Id || "",
        paymentStatus: payment.status || payment.Status || "",
        paymentOriginalAmount: Number(payment.originalAmount || payment.OriginalAmount || 0),
        paymentDiscountAmount: Number(payment.discountAmount || payment.DiscountAmount || 0),
        walletUsedAmount: Number(payment.walletUsedAmount || payment.WalletUsedAmount || 0),
        externalPayAmount: Number(payment.externalPayAmount || payment.ExternalPayAmount || 0),
        refundReason: payment.refundReason || payment.RefundReason || fulfillment?.refundReason || fulfillment?.RefundReason || "",
        fulfillmentId: fulfillment?.id || fulfillment?.Id || "",
        fulfillmentStatus: fulfillment?.status || fulfillment?.Status || "",
        fulfillmentOriginalAmount: Number(fulfillment?.originalAmount || fulfillment?.OriginalAmount || 0),
        fulfillmentDiscountAmount: Number(fulfillment?.discountAmount || fulfillment?.DiscountAmount || 0),
        carrier: fulfillment?.carrier || fulfillment?.Carrier || "",
        trackingNo: fulfillment?.trackingNo || fulfillment?.TrackingNo || "",
        shippedAt: fulfillment?.shippedAt || fulfillment?.ShippedAt || "",
        deliveredAt: fulfillment?.deliveredAt || fulfillment?.DeliveredAt || "",
        planItems: plan.planItems || plan.PlanItems || []
      };
    })
    .sort((left, right) => String(right.queuedAt).localeCompare(String(left.queuedAt)))
);

const pageStats = computed(() => ({
  total: Number(pagination.value.totalCount || orderRecords.value.length),
  pendingPay: orderRecords.value.filter((item) => item.paymentStatus === "pending").length,
  pendingShip: Number(stats.value.pendingShipments || 0),
  shipping: orderRecords.value.filter((item) => item.fulfillmentStatus === "shipped").length,
  completed: Number(stats.value.deliveredOrders || 0),
  refunded: orderRecords.value.filter((item) => item.paymentStatus === "refunded").length
}));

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

function currency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function maskPhone(value) {
  const text = String(value || "");
  if (text.length < 7) return text || "--";
  return `${text.slice(0, 3)}****${text.slice(-4)}`;
}

function formatDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleString("zh-CN", { hour12: false });
}

function formatShortDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  const pad = (number) => String(number).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function paymentLabel(status) {
  return ({ pending: "待支付", paid: "已支付", refunded: "已退款", closed: "已关闭" }[status] || "未生成支付单");
}

function fulfillmentLabel(status) {
  return ({
    paid_pending_ship: "待发货",
    shipped: "已发货",
    delivered: "已签收",
    completed: "已完成",
    closed: "已关闭"
  }[status] || "未生成履约单");
}

function orderStatusLabel(record) {
  if (record.paymentStatus === "pending") return "待付款";
  if (record.paymentStatus === "refunded") return "已退款";
  if (record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") return "已取消";
  if (record.fulfillmentStatus === "paid_pending_ship") return "待发货";
  if (record.fulfillmentStatus === "shipped") return "配送中";
  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") return "已完成";
  return paymentLabel(record.paymentStatus);
}

function orderStatusTone(record) {
  const label = orderStatusLabel(record);
  if (label === "待付款") return "warning";
  if (label === "待发货") return "danger";
  if (label === "配送中") return "info";
  if (label === "已完成") return "success";
  return "neutral";
}

function promotionSettlementLabel(record) {
  if (record.paymentStatus === "refunded" || record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") return "已失效";
  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") return "待结算";
  if (record.paymentStatus === "paid" || record.fulfillmentStatus === "paid_pending_ship" || record.fulfillmentStatus === "shipped") return "冻结中";
  return "未生效";
}

function promotionSettlementTone(record) {
  if (record.paymentStatus === "refunded" || record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") return "danger";
  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") return "success";
  if (record.paymentStatus === "paid" || record.fulfillmentStatus === "paid_pending_ship" || record.fulfillmentStatus === "shipped") return "warning";
  return "neutral";
}

function paymentMethodLabel(record) {
  if (record.walletUsedAmount > 0 && record.externalPayAmount > 0) return "混合支付";
  if (record.walletUsedAmount > 0 && record.externalPayAmount <= 0) return "余额支付";
  if (record.externalPayAmount > 0 || record.paymentStatus === "paid") return "微信支付";
  return "--";
}

function paymentMethodIcon(record) {
  const label = paymentMethodLabel(record);
  if (label === "微信支付") return "微";
  if (label === "余额支付") return "钱";
  if (label === "混合支付") return "混";
  return "支";
}

function planItemAmount(item) {
  return Number(item?.subtotal || item?.Subtotal || item?.totalPrice || item?.TotalPrice || item?.price || item?.Price || 0);
}

function planItemUnitPrice(item) {
  return Number(item?.unitPrice || item?.UnitPrice || item?.price || item?.Price || 0);
}

function planItemOriginalUnitPrice(item) {
  return Number(item?.originalUnitPrice || item?.OriginalUnitPrice || item?.unitPrice || item?.UnitPrice || item?.price || item?.Price || 0);
}

function planItemDays(item) {
  return Number(item?.days || item?.Days || 0);
}

function planItemQuantity(item) {
  return Number(item?.quantity || item?.Quantity || 0);
}

function planItemDiscountAmount(item) {
  return Number(item?.discountAmount || item?.DiscountAmount || 0);
}

function planItemDiscountRate(item) {
  return Number(item?.discountRate || item?.DiscountRate || 100);
}

function planItemOriginalAmount(item) {
  const originalUnitPrice = planItemOriginalUnitPrice(item);
  const days = planItemDays(item);
  const quantity = planItemQuantity(item);
  return Number((originalUnitPrice * Math.max(1, quantity) * Math.max(1, days || 1)).toFixed(2));
}

function recordDiscountTotal(record) {
  return Number((record.planItems || []).reduce((sum, item) => sum + planItemDiscountAmount(item), 0).toFixed(2));
}

function planItemName(item, index = 0) {
  return item?.productName || item?.ProductName || `产品 ${index + 1}`;
}

function firstPlanItem(record) {
  return record.planItems?.[0] || null;
}

function extraPlanItemCount(record) {
  return Math.max(0, Number(record.planItems?.length || 0) - 1);
}

function planItemSummary(item) {
  if (!item) return "--";
  const unitPrice = planItemUnitPrice(item);
  const days = planItemDays(item);
  const quantity = planItemQuantity(item);
  const amount = planItemAmount(item);
  if (unitPrice > 0 && days > 0) return `${currency(unitPrice)}/天 × ${days}天`;
  if (unitPrice > 0 && quantity > 0) return `${currency(unitPrice)} × ${quantity}份`;
  return currency(amount);
}

function planItemDiscountSummary(item) {
  const discountAmount = planItemDiscountAmount(item);
  if (discountAmount <= 0) return `原价 ${currency(planItemOriginalAmount(item))}`;
  return `原价 ${currency(planItemOriginalAmount(item))} · ${planItemDiscountRate(item).toFixed(0)}折 · 优惠 ${currency(discountAmount)}`;
}

function ensureShipmentForm(record) {
  if (!record.fulfillmentId) return { carrier: "顺丰", trackingNo: "" };
  if (!shipmentForms[record.fulfillmentId]) {
    shipmentForms[record.fulfillmentId] = {
      carrier: record.carrier || "顺丰",
      trackingNo: record.trackingNo || ""
    };
  }
  return shipmentForms[record.fulfillmentId];
}

function ensureRefundForm(record) {
  if (!record.paymentId) return { reason: "" };
  if (!refundForms[record.paymentId]) {
    refundForms[record.paymentId] = { reason: record.refundReason || "" };
  }
  return refundForms[record.paymentId];
}

async function refresh() {
  if (!admin.value) return;
  loading.value = true;
  try {
    const params = new URLSearchParams({
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });
    if (search.value.trim()) params.set("query", search.value.trim());
    if (paymentFilter.value !== "all") params.set("paymentStatus", paymentFilter.value);
    if (fulfillmentFilter.value !== "all") params.set("fulfillmentStatus", fulfillmentFilter.value);
    if (startDate.value) params.set("startTime", `${startDate.value}T00:00:00`);
    if (endDate.value) params.set("endTime", `${endDate.value}T23:59:59`);
    orderData.value = await api(`/api/admin/orders?${params}`);
    pagination.value = {
      page: Number(orderData.value?.pagination?.page || orderData.value?.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(orderData.value?.pagination?.pageSize || orderData.value?.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(orderData.value?.pagination?.totalCount || orderData.value?.Pagination?.TotalCount || 0),
      totalPages: Number(orderData.value?.pagination?.totalPages || orderData.value?.Pagination?.TotalPages || 0)
    };
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.value.page = 1;
  refresh();
}

function resetFilters() {
  search.value = "";
  paymentFilter.value = "all";
  fulfillmentFilter.value = "all";
  startDate.value = "";
  endDate.value = "";
  pagination.value.page = 1;
  refresh();
}

function selectStatusTab(tab) {
  paymentFilter.value = tab.payment;
  fulfillmentFilter.value = tab.fulfillment;
  pagination.value.page = 1;
  refresh();
}

function toggleActions(record) {
  activeActionOrderId.value = activeActionOrderId.value === record.id ? "" : record.id;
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

async function ship(record) {
  const form = ensureShipmentForm(record);
  if (!record.fulfillmentId) return;
  await api(`/api/fulfillment/${record.fulfillmentId}/ship`, {
    method: "POST",
    body: JSON.stringify({
      carrier: form.carrier || "顺丰",
      trackingNo: form.trackingNo || ""
    })
  });
  setFeedback(`${record.memberName} 的订单物流信息已提交`);
  await refresh();
}

async function deliver(record) {
  if (!record.fulfillmentId) return;
  await api(`/api/fulfillment/${record.fulfillmentId}/deliver`, { method: "POST" });
  setFeedback(`${record.memberName} 的订单已标记签收，红包已转入待结算。`);
  await refresh();
}

async function refund(record) {
  if (!record.paymentId) return;
  const form = ensureRefundForm(record);
  await api(`/api/payments/${record.paymentId}/refund`, {
    method: "POST",
    body: JSON.stringify({ reason: form.reason || "" })
  });
  setFeedback(`${record.memberName} 的订单已退款，金额已退回钱包。`);
  await refresh();
}

onMounted(refresh);
</script>

<template>
  <div class="orders-modern-page">
    <section class="order-console">
      <nav class="order-status-tabs" aria-label="订单状态筛选">
        <button
          v-for="tab in statusTabs"
          :key="tab.key"
          type="button"
          :class="{ active: activeStatusTab === tab.key }"
          @click="selectStatusTab(tab)"
        >
          {{ tab.label }}
        </button>
      </nav>

      <div class="order-filter-bar">
        <label class="date-range-field">
          <span>下单时间</span>
          <input v-model="startDate" type="date" />
          <i>-</i>
          <input v-model="endDate" type="date" />
        </label>
        <label>
          <span>订单状态</span>
          <select v-model="fulfillmentFilter">
            <option value="all">全部</option>
            <option value="paid_pending_ship">待发货</option>
            <option value="shipped">配送中</option>
            <option value="delivered">已签收</option>
            <option value="completed">已完成</option>
            <option value="closed">已关闭</option>
          </select>
        </label>
        <label>
          <span>支付状态</span>
          <select v-model="paymentFilter">
            <option value="all">全部</option>
            <option value="pending">待付款</option>
            <option value="paid">已支付</option>
            <option value="refunded">已退款</option>
            <option value="closed">已关闭</option>
          </select>
        </label>
        <label class="search-field">
          <span>关键词</span>
          <input v-model="search" placeholder="订单号 / 会员 / 手机 / 物流单号" @keyup.enter="handleSearch" />
        </label>
        <button class="reset-button" type="button" @click="resetFilters">重置</button>
        <button class="search-button" type="button" :disabled="loading" @click="handleSearch">
          {{ loading ? "查询中" : "搜索" }}
        </button>
      </div>

      <div class="order-stats-row">
        <article class="order-stat-card"><span>订单总数</span><strong>{{ pageStats.total }}</strong><i>▤</i></article>
        <article class="order-stat-card"><span>待付款</span><strong>{{ pageStats.pendingPay }}</strong><i>▣</i></article>
        <article class="order-stat-card"><span>待发货</span><strong>{{ pageStats.pendingShip }}</strong><i>□</i></article>
        <article class="order-stat-card"><span>配送中</span><strong>{{ pageStats.shipping }}</strong><i>▭</i></article>
        <article class="order-stat-card"><span>已完成</span><strong>{{ pageStats.completed }}</strong><i>✓</i></article>
        <article class="order-stat-card"><span>售后/退款</span><strong>{{ pageStats.refunded }}</strong><i>↶</i></article>
      </div>

      <div class="orders-table-shell">
        <div class="orders-table-head">
          <span>订单信息</span>
          <span>收件人 / 联系方式</span>
          <span>商品信息</span>
          <span>金额</span>
          <span>支付方式</span>
          <span>订单状态</span>
          <span>操作</span>
        </div>

        <div v-if="orderRecords.length" class="orders-table-body">
          <article v-for="record in orderRecords" :key="record.id" class="order-table-row">
            <div class="order-cell order-no-cell">
              <p><span>订单号：</span><strong>{{ record.sessionNo }}</strong></p>
              <p><span>下单时间：</span>{{ formatShortDateTime(record.queuedAt) }}</p>
              <em>{{ record.memberLevelLabel }}</em>
            </div>

            <div class="order-cell receiver-cell">
              <strong>{{ record.memberName }}</strong>
              <span>{{ maskPhone(record.memberPhone) }}</span>
              <small>{{ record.address || "暂未填写收货地址" }}</small>
            </div>

            <div class="order-cell product-cell">
              <div class="product-thumb">{{ planItemName(firstPlanItem(record) || {}, 0).slice(0, 1) }}</div>
              <div>
                <strong>{{ planItemName(firstPlanItem(record) || {}, 0) }}</strong>
                <span>{{ firstPlanItem(record) ? planItemSummary(firstPlanItem(record)) : "--" }}</span>
                <small>
                  规格：{{ planItemDays(firstPlanItem(record) || {}) ? `${planItemDays(firstPlanItem(record) || {})}天` : `${planItemQuantity(firstPlanItem(record) || {}) || 1}份` }}
                  <template v-if="extraPlanItemCount(record)"> · 另 {{ extraPlanItemCount(record) }} 件</template>
                </small>
              </div>
            </div>

            <div class="order-cell amount-cell">
              <strong>{{ currency(record.actualPaymentAmount) }}</strong>
              <span>含运费 ¥0.00</span>
              <small v-if="recordDiscountTotal(record) > 0">优惠 {{ currency(recordDiscountTotal(record)) }}</small>
            </div>

            <div class="order-cell pay-cell">
              <i>{{ paymentMethodIcon(record) }}</i>
              <span>{{ paymentMethodLabel(record) }}</span>
            </div>

            <div class="order-cell status-cell">
              <span class="order-status" :class="orderStatusTone(record)">{{ orderStatusLabel(record) }}</span>
              <small>{{ fulfillmentLabel(record.fulfillmentStatus) }}</small>
            </div>

            <div class="order-cell action-cell">
              <button type="button" @click="toggleActions(record)">
                {{ activeActionOrderId === record.id ? "收起处理" : (record.fulfillmentStatus === "shipped" ? "查看物流" : "查看详情") }}
              </button>
            </div>

            <div v-if="activeActionOrderId === record.id" class="order-expanded-panel">
              <section>
                <h4>商品与优惠留痕</h4>
                <div class="expanded-products">
                  <article v-for="(item, index) in record.planItems" :key="item.id || item.Id || `${record.id}-item-${index}`">
                    <strong>{{ planItemName(item, index) }}</strong>
                    <span>{{ planItemSummary(item) }}</span>
                    <small>{{ planItemDiscountSummary(item) }}</small>
                  </article>
                </div>
              </section>

              <section>
                <h4>物流 / 售后处理</h4>
                <div class="expanded-form-grid">
                  <label>
                    <span>物流公司</span>
                    <input v-model="ensureShipmentForm(record).carrier" :disabled="record.fulfillmentStatus !== 'paid_pending_ship'" placeholder="例如：顺丰" />
                  </label>
                  <label>
                    <span>物流单号</span>
                    <input v-model="ensureShipmentForm(record).trackingNo" :disabled="record.fulfillmentStatus !== 'paid_pending_ship'" placeholder="录入物流单号" />
                  </label>
                  <label class="wide">
                    <span>退款备注</span>
                    <input v-model="ensureRefundForm(record).reason" :disabled="record.paymentStatus !== 'paid'" placeholder="可填写退款原因，便于后续留痕" />
                  </label>
                </div>
                <div class="expanded-meta">
                  <span>发货：{{ formatDateTime(record.shippedAt) }}</span>
                  <span>签收：{{ formatDateTime(record.deliveredAt) }}</span>
                  <span :class="promotionSettlementTone(record)">推广结算：{{ promotionSettlementLabel(record) }}</span>
                </div>
                <div class="expanded-actions">
                  <button class="search-button" type="button" :disabled="record.fulfillmentStatus !== 'paid_pending_ship'" @click="ship(record)">提交物流并发货</button>
                  <button class="reset-button" type="button" :disabled="record.fulfillmentStatus !== 'shipped'" @click="deliver(record)">标记签收</button>
                  <button class="danger-button" type="button" :disabled="record.paymentStatus !== 'paid'" @click="refund(record)">退款</button>
                </div>
              </section>
            </div>
          </article>
        </div>

        <div v-else class="empty-box">当前没有符合条件的订单记录。</div>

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

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.orders-modern-page {
  color: #2a211b;
}

.order-console {
  overflow: hidden;
  border: 1px solid #f2e7dc;
  border-radius: 14px;
  background: #fff;
  box-shadow: 0 12px 30px rgba(84, 55, 34, 0.06);
}

.order-status-tabs {
  display: flex;
  gap: 46px;
  align-items: center;
  height: 64px;
  padding: 0 28px;
  border-bottom: 1px solid #f0e7df;
}

.order-status-tabs button {
  position: relative;
  border: 0;
  background: transparent;
  color: #7b6b60;
  font-size: 15px;
  font-weight: 800;
  cursor: pointer;
}

.order-status-tabs button.active {
  color: #ff5a1f;
}

.order-status-tabs button.active::after {
  content: "";
  position: absolute;
  right: 0;
  bottom: -22px;
  left: 0;
  height: 3px;
  border-radius: 999px;
  background: #ff6a21;
}

.order-filter-bar {
  display: grid;
  grid-template-columns: 260px 190px 190px minmax(220px, 1fr) 80px 88px;
  gap: 18px;
  align-items: center;
  padding: 20px 28px 18px;
  border-bottom: 1px solid #f0e7df;
}

.order-filter-bar label {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr);
  gap: 10px;
  align-items: center;
  color: #8b7b70;
  font-size: 13px;
  font-weight: 700;
}

.order-filter-bar input,
.order-filter-bar select,
.expanded-form-grid input {
  width: 100%;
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
  text-align: center;
}

.search-field {
  grid-template-columns: auto minmax(0, 1fr) !important;
}

.reset-button,
.search-button,
.danger-button,
.action-cell button {
  height: 38px;
  border: 0;
  border-radius: 7px;
  padding: 0 16px;
  font-size: 14px;
  font-weight: 800;
  cursor: pointer;
}

.reset-button {
  background: #f8f2ed;
  color: #6f5d50;
}

.search-button {
  background: linear-gradient(135deg, #ff7a2b, #f45116);
  color: #fff;
  box-shadow: 0 8px 16px rgba(244, 81, 22, 0.2);
}

.danger-button {
  background: #fff1f0;
  color: #d92d20;
}

button:disabled {
  cursor: not-allowed;
  opacity: 0.48;
  box-shadow: none;
}

.order-stats-row {
  display: grid;
  grid-template-columns: repeat(6, minmax(0, 1fr));
  gap: 14px;
  padding: 18px 28px 22px;
}

.order-stat-card {
  position: relative;
  min-height: 82px;
  padding: 16px;
  border: 1px solid #eee1d5;
  border-radius: 9px;
  background: #fff;
  box-shadow: 0 8px 18px rgba(72, 48, 31, 0.04);
}

.order-stat-card span,
.amount-cell span,
.amount-cell small,
.receiver-cell span,
.receiver-cell small,
.product-cell span,
.product-cell small,
.status-cell small {
  color: #8d7e73;
  font-size: 13px;
  line-height: 1.6;
}

.order-stat-card strong {
  display: block;
  margin-top: 8px;
  color: #2a211b;
  font-size: 28px;
  line-height: 1;
}

.order-stat-card i {
  position: absolute;
  right: 16px;
  bottom: 18px;
  color: #b98460;
  font-size: 28px;
  font-style: normal;
}

.orders-table-shell {
  border-top: 1px solid #f0e7df;
}

.orders-table-head,
.order-table-row {
  display: grid;
  grid-template-columns: 1.28fr 1.35fr 1.8fr 0.86fr 0.85fr 0.78fr 0.92fr;
  align-items: center;
}

.orders-table-head {
  min-height: 46px;
  padding: 0 28px;
  background: linear-gradient(180deg, #fbf8f5, #f7f0ea);
  color: #8a7b70;
  font-size: 13px;
  font-weight: 800;
}

.order-table-row {
  position: relative;
  min-height: 118px;
  padding: 0 28px;
  border-bottom: 1px solid #f0e7df;
  background: #fff;
}

.order-cell {
  min-width: 0;
  padding-right: 16px;
}

.order-cell p {
  margin: 0 0 8px;
  color: #807166;
  font-size: 13px;
}

.order-no-cell strong,
.receiver-cell strong,
.product-cell strong,
.amount-cell strong {
  color: #2b221c;
  font-size: 14px;
  font-weight: 900;
}

.order-no-cell em {
  display: inline-flex;
  margin-top: 4px;
  padding: 4px 8px;
  border-radius: 5px;
  background: #fff0df;
  color: #d36a1f;
  font-size: 12px;
  font-style: normal;
  font-weight: 800;
}

.receiver-cell,
.amount-cell,
.status-cell {
  display: grid;
  gap: 4px;
}

.receiver-cell small {
  max-width: 210px;
}

.product-cell {
  display: grid;
  grid-template-columns: 76px minmax(0, 1fr);
  gap: 12px;
  align-items: center;
}

.product-thumb {
  display: grid;
  place-items: center;
  width: 72px;
  height: 72px;
  border-radius: 8px;
  background:
    radial-gradient(circle at 72% 22%, rgba(255, 255, 255, 0.55), transparent 26%),
    linear-gradient(135deg, #e5b36f, #b67233);
  color: #fff;
  font-size: 28px;
  font-weight: 900;
}

.amount-cell strong {
  font-size: 15px;
}

.amount-cell span,
.amount-cell small {
  color: #ff5a1f;
  font-weight: 800;
}

.pay-cell {
  display: flex;
  gap: 8px;
  align-items: center;
  color: #2f2823;
  font-weight: 800;
}

.pay-cell i {
  display: grid;
  place-items: center;
  width: 25px;
  height: 25px;
  border-radius: 6px;
  background: #22c55e;
  color: #fff;
  font-style: normal;
  font-size: 12px;
}

.order-status {
  font-size: 14px;
  font-weight: 900;
}

.order-status.warning { color: #d97706; }
.order-status.danger { color: #f45116; }
.order-status.info { color: #1e88e5; }
.order-status.success { color: #16a34a; }
.order-status.neutral { color: #6b7280; }

.action-cell {
  display: flex;
  align-items: center;
}

.action-cell button {
  height: 32px;
  min-width: 82px;
  border: 1px solid #eadfd5;
  background: #fff;
  color: #4b3e35;
  font-size: 12px;
  box-shadow: none;
}

.order-expanded-panel {
  grid-column: 1 / -1;
  display: grid;
  grid-template-columns: 1.15fr 1fr;
  gap: 18px;
  margin: 0 0 18px;
  padding: 16px;
  border: 1px solid #f0e1d4;
  border-radius: 10px;
  background: #fffaf6;
}

.order-expanded-panel h4 {
  margin: 0 0 12px;
  color: #4b3628;
  font-size: 15px;
}

.expanded-products {
  display: grid;
  gap: 8px;
}

.expanded-products article {
  display: grid;
  grid-template-columns: 1fr auto auto;
  gap: 10px;
  align-items: center;
  padding: 9px 10px;
  border-radius: 8px;
  background: #fff;
  color: #6b5b4f;
  font-size: 13px;
}

.expanded-form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}

.expanded-form-grid label {
  display: grid;
  gap: 5px;
  color: #8a7b70;
  font-size: 12px;
  font-weight: 800;
}

.expanded-form-grid .wide {
  grid-column: 1 / -1;
}

.expanded-meta,
.expanded-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 12px;
}

.expanded-meta span {
  padding: 5px 8px;
  border-radius: 999px;
  background: #fff;
  color: #7c6c60;
  font-size: 12px;
}

.expanded-meta .warning { color: #d97706; }
.expanded-meta .success { color: #16a34a; }
.expanded-meta .danger { color: #d92d20; }

.empty-box {
  display: grid;
  place-items: center;
  min-height: 160px;
  color: #8a7b70;
}

@media (max-width: 1440px) {
  .order-filter-bar {
    grid-template-columns: 1fr 180px 180px;
  }

  .reset-button,
  .search-button {
    width: 100%;
  }

  .order-stats-row {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .orders-table-shell {
    overflow-x: auto;
  }

  .orders-table-head,
  .order-table-row {
    min-width: 1220px;
  }
}
</style>
