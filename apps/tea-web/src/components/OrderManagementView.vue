<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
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

const sessions = computed(() => orderData.value?.records || orderData.value?.Records || []);
const stats = computed(() => orderData.value?.stats || orderData.value?.Stats || {});

const statusTabs = [
  { key: "all", label: "全部订单", payment: "all", fulfillment: "all" },
  { key: "pending-pay", label: "待付款", payment: "pending", fulfillment: "all" },
  { key: "pending-ship", label: "待发货", payment: "all", fulfillment: "paid_pending_ship" },
  { key: "shipping", label: "配送中", payment: "all", fulfillment: "shipped" },
  { key: "completed", label: "已完成", payment: "all", fulfillment: "completed" },
  { key: "after-sale", label: "售后/退款", payment: "refunded", fulfillment: "all" }
];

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
        sessionNo: session.sessionNo || session.SessionNo || "--",
        queuedAt: session.queuedAt || session.QueuedAt || "",
        serviceMode: session.serviceMode || session.ServiceMode || "",
        payableAmount: Number(payment.payableAmount || payment.PayableAmount || plan.totalPrice || plan.TotalPrice || 0),
        totalPrice: Number(payment.amount || payment.Amount || plan.totalPrice || plan.TotalPrice || 0),
        actualPaymentAmount: Number(payment.amount || payment.Amount || plan.totalPrice || plan.TotalPrice || 0),
        adjustmentAmount: Number(payment.adjustmentAmount || payment.AdjustmentAmount || 0),
        dailyPrice: Number(plan.dailyPrice || plan.DailyPrice || 0),
        days: Number(plan.days || plan.Days || 0),
        precautions: plan.precautions || plan.Precautions || "",
        paymentId: payment.id || payment.Id || "",
        paymentStatus: payment.status || payment.Status || "",
        paymentOriginalAmount: Number(payment.originalAmount || payment.OriginalAmount || 0),
        paymentDiscountAmount: Number(payment.discountAmount || payment.DiscountAmount || 0),
        paymentMemberLevelKey: payment.memberLevelKey || payment.MemberLevelKey || "",
        paymentMemberLevelLabel: payment.memberLevelLabel || payment.MemberLevelLabel || "",
        walletUsedAmount: Number(payment.walletUsedAmount || payment.WalletUsedAmount || 0),
        externalPayAmount: Number(payment.externalPayAmount || payment.ExternalPayAmount || 0),
        walletPaymentSelected: Boolean(payment.walletPaymentSelected ?? payment.WalletPaymentSelected ?? false),
        refundReason: payment.refundReason || payment.RefundReason || fulfillment?.refundReason || fulfillment?.RefundReason || "",
        paidAt: payment.paidAt || payment.PaidAt || "",
        fulfillmentId: fulfillment?.id || fulfillment?.Id || "",
        fulfillmentStatus: fulfillment?.status || fulfillment?.Status || "",
        fulfillmentOriginalAmount: Number(fulfillment?.originalAmount || fulfillment?.OriginalAmount || 0),
        fulfillmentDiscountAmount: Number(fulfillment?.discountAmount || fulfillment?.DiscountAmount || 0),
        fulfillmentMemberLevelKey: fulfillment?.memberLevelKey || fulfillment?.MemberLevelKey || "",
        fulfillmentMemberLevelLabel: fulfillment?.memberLevelLabel || fulfillment?.MemberLevelLabel || "",
        carrier: fulfillment?.carrier || fulfillment?.Carrier || "",
        trackingNo: fulfillment?.trackingNo || fulfillment?.TrackingNo || "",
        shippedAt: fulfillment?.shippedAt || fulfillment?.ShippedAt || "",
        deliveredAt: fulfillment?.deliveredAt || fulfillment?.DeliveredAt || "",
        memberLevelLabel: payment.memberLevelLabel || payment.MemberLevelLabel || fulfillment?.memberLevelLabel || fulfillment?.MemberLevelLabel || "普通会员",
        address: [
          member.provinceName || member.ProvinceName,
          member.cityName || member.CityName,
          member.districtName || member.DistrictName,
          member.addressDetail || member.AddressDetail
        ].filter(Boolean).join(""),
        planItems: plan.planItems || plan.PlanItems || []
      };
    })
    .sort((left, right) => String(right.queuedAt).localeCompare(String(left.queuedAt)))
);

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
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

function currency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function planItemAmount(item) {
  return Number(
    item.subtotal ||
      item.Subtotal ||
      item.totalPrice ||
      item.TotalPrice ||
      item.price ||
      item.Price ||
      0
  );
}

function planItemOriginalUnitPrice(item) {
  return Number(
    item.originalUnitPrice || item.OriginalUnitPrice || item.unitPrice || item.UnitPrice || item.price || item.Price || 0
  );
}

function planItemDays(item) {
  return Number(item.days || item.Days || 0);
}

function planItemQuantity(item) {
  return Number(item.quantity || item.Quantity || 0);
}

function planItemUnitPrice(item) {
  return Number(item.unitPrice || item.UnitPrice || item.price || item.Price || 0);
}

function planItemProductName(item, index = 0) {
  return item.productName || item.ProductName || `产品 ${index + 1}`;
}

function firstPlanItem(record) {
  return record.planItems?.[0] || null;
}

function extraPlanItemCount(record) {
  return Math.max(0, Number(record.planItems?.length || 0) - 1);
}

function planItemDiscountRate(item) {
  return Number(item.discountRate || item.DiscountRate || 100);
}

function planItemDiscountAmount(item) {
  return Number(item.discountAmount || item.DiscountAmount || 0);
}

function planItemOriginalAmount(item) {
  const originalUnitPrice = planItemOriginalUnitPrice(item);
  const days = planItemDays(item);
  const quantity = planItemQuantity(item);

  if (days > 0) {
    return Number((originalUnitPrice * quantity * days).toFixed(2));
  }

  return Number((originalUnitPrice * quantity).toFixed(2));
}

function planItemSummary(item) {
  const unitPrice = planItemUnitPrice(item);
  const days = planItemDays(item);
  const quantity = planItemQuantity(item);
  const amount = planItemAmount(item);

  if (unitPrice > 0 && days > 0) {
    return `${currency(unitPrice)}/天 × ${days}天 = ${currency(amount)}`;
  }

  if (unitPrice > 0 && quantity > 0) {
    return `${currency(unitPrice)} × ${quantity}份 = ${currency(amount)}`;
  }

  if (days > 0) {
    return `${days}天 = ${currency(amount)}`;
  }

  if (quantity > 0) {
    return `${quantity}份 = ${currency(amount)}`;
  }

  return currency(amount);
}

function planItemDiscountSummary(item) {
  const discountAmount = planItemDiscountAmount(item);
  const originalAmount = planItemOriginalAmount(item);
  const discountRate = planItemDiscountRate(item);

  if (discountAmount <= 0) {
    return originalAmount > 0 ? `原价 ${currency(originalAmount)}` : "未使用会员折扣";
  }

  return `原价 ${currency(originalAmount)} · ${discountRate.toFixed(0)}折 · 优惠 ${currency(discountAmount)}`;
}

function recordOriginalTotal(record) {
  return Number((record.planItems || []).reduce((sum, item) => sum + planItemOriginalAmount(item), 0).toFixed(2));
}

function recordDiscountTotal(record) {
  return Number((record.planItems || []).reduce((sum, item) => sum + planItemDiscountAmount(item), 0).toFixed(2));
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

function maskPhone(value) {
  const text = String(value || "");
  if (text.length < 7) return text || "--";
  return `${text.slice(0, 3)}****${text.slice(-4)}`;
}

function paymentLabel(status) {
  return (
    {
      pending: "待支付",
      paid: "已支付",
      refunded: "已退款",
      closed: "已关闭"
    }[status] || "未生成支付单"
  );
}

function fulfillmentLabel(status) {
  return (
    {
      paid_pending_ship: "待发货",
      shipped: "已发货",
      delivered: "已签收",
      completed: "已完成",
      closed: "已关闭"
    }[status] || "未生成履约单"
  );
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
  if (label === "已退款" || label === "已取消") return "neutral";
  return "neutral";
}

function paymentMethodLabel(record) {
  if (record.walletUsedAmount > 0 && record.externalPayAmount > 0) return "混合支付";
  if (record.walletUsedAmount > 0 && record.externalPayAmount <= 0) return "余额支付";
  if (record.externalPayAmount > 0 || record.paymentStatus === "paid") return "微信支付";
  return "--";
}

function paymentMethodIcon(record) {
  if (paymentMethodLabel(record) === "微信支付") return "微";
  if (paymentMethodLabel(record) === "余额支付") return "钱";
  if (paymentMethodLabel(record) === "混合支付") return "混";
  return "支";
}

function promotionSettlementLabel(record) {
  if (record.paymentStatus === "refunded" || record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") {
    return "已失效";
  }

  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") {
    return "待结算";
  }

  if (record.paymentStatus === "paid" || record.fulfillmentStatus === "paid_pending_ship" || record.fulfillmentStatus === "shipped") {
    return "冻结中";
  }

  return "未生效";
}

function promotionSettlementTone(record) {
  if (record.paymentStatus === "refunded" || record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") {
    return "danger";
  }

  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") {
    return "success";
  }

  if (record.paymentStatus === "paid" || record.fulfillmentStatus === "paid_pending_ship" || record.fulfillmentStatus === "shipped") {
    return "warning";
  }

  return "neutral";
}

function promotionSettlementHint(record) {
  if (record.paymentStatus === "refunded" || record.paymentStatus === "closed" || record.fulfillmentStatus === "closed") {
    return "订单关闭或退款后，推广红包不再参与结算。";
  }

  if (record.fulfillmentStatus === "delivered" || record.fulfillmentStatus === "completed") {
    return "订单已签收，关联红包已转入待结算。";
  }

  if (record.paymentStatus === "paid" || record.fulfillmentStatus === "paid_pending_ship" || record.fulfillmentStatus === "shipped") {
    return "订单已支付，等待签收后自动转入待结算。";
  }

  return "支付成功后，推广红包会进入冻结状态。";
}

function serviceModeLabel(value) {
  return value === "uploaded_media" ? "图视类" : "视频类";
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
    refundForms[record.paymentId] = {
      reason: record.refundReason || ""
    };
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
  await api(`/api/fulfillment/${record.fulfillmentId}/deliver`, {
    method: "POST"
  });
  setFeedback(`${record.memberName} 的订单已标记签收，红包已转入待结算。`);
  await refresh();
}

async function refund(record) {
  if (!record.paymentId) return;
  const form = ensureRefundForm(record);
  await api(`/api/payments/${record.paymentId}/refund`, {
    method: "POST",
    body: JSON.stringify({
      reason: form.reason || ""
    })
  });
  setFeedback(`${record.memberName} 的订单已退款，金额已退回钱包。`);
  await refresh();
}

watch(
  orderRecords,
  (records) => {
    records.forEach((record) => {
      ensureShipmentForm(record);
      ensureRefundForm(record);
    });
  },
  { immediate: true }
);

watch([paymentFilter, fulfillmentFilter], () => {
  pagination.value.page = 1;
  refresh();
});

onMounted(refresh);
</script>

<template>
  <div class="orders-page">
    <section class="toolbar-card filters-card">
      <div class="filters-head">
        <div>
          <div class="toolbar-kicker">订单筛选</div>
          <h2>快速检索与状态过滤</h2>
        </div>
        <button class="primary refresh-button" :disabled="loading" @click="handleSearch">
          {{ loading ? "加载中..." : "刷新订单" }}
        </button>
      </div>

      <div class="filter-grid">
        <input v-model="search" placeholder="搜索会员姓名、手机号、会话号、支付单号、物流单号" />
        <select v-model="paymentFilter">
          <option value="all">全部支付状态</option>
          <option value="pending">待支付</option>
          <option value="paid">已支付</option>
          <option value="refunded">已退款</option>
          <option value="closed">已关闭</option>
        </select>
        <select v-model="fulfillmentFilter">
          <option value="all">全部履约状态</option>
          <option value="paid_pending_ship">待发货</option>
          <option value="shipped">已发货</option>
          <option value="delivered">已签收</option>
          <option value="completed">已完成</option>
          <option value="closed">已关闭</option>
        </select>
      </div>

    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>订单总数</span>
        <strong>{{ Number(pagination.totalCount || orderRecords.length) }}</strong>
      </article>
      <article class="stat-card">
        <span>已支付订单</span>
        <strong>{{ Number(stats.paidOrders || 0) }}</strong>
      </article>
      <article class="stat-card">
        <span>待发货</span>
        <strong>{{ Number(stats.pendingShipments || 0) }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">订单列表</div>
          <h3>食疗订单与物流履约</h3>
        </div>
        <span class="status-chip">{{ loading ? "加载中" : `${Number(pagination.totalCount || orderRecords.length)} 笔订单` }}</span>
      </div>

      <div v-if="orderRecords.length" class="order-list">
        <article v-for="record in orderRecords" :key="record.id" class="order-card">
          <div class="order-top">
            <div>
              <div class="order-title">{{ record.memberName }} · {{ record.sessionNo }}</div>
              <div class="order-meta">
                {{ record.memberPhone }} · {{ serviceModeLabel(record.serviceMode) }} · 创建时间 {{ formatDateTime(record.queuedAt) }}
              </div>
            </div>
            <div class="status-list">
              <span class="status-chip accent">{{ paymentLabel(record.paymentStatus) }}</span>
              <span class="status-chip soft">{{ fulfillmentLabel(record.fulfillmentStatus) }}</span>
            </div>
          </div>

          <div class="order-body">
            <section class="order-info">
              <div class="metric-grid">
                <article class="metric-card">
                  <span>支付单号</span>
                  <strong>{{ record.paymentId || "--" }}</strong>
                </article>
                <article class="metric-card">
                  <span>履约单号</span>
                  <strong>{{ record.fulfillmentId || "--" }}</strong>
                </article>
                <article class="metric-card">
                  <span>会员等级</span>
                  <strong>{{ record.paymentMemberLevelLabel || record.paymentMemberLevelKey || "--" }}</strong>
                </article>
                <article class="metric-card">
                  <span>调理天数</span>
                  <strong>{{ record.days || "--" }}<template v-if="record.days"> 天</template></strong>
                </article>
                <article class="metric-card">
                  <span>应支付价格</span>
                  <strong>{{ currency(record.payableAmount) }}</strong>
                </article>
                  <article class="metric-card">
                    <span>实际支付价格</span>
                    <strong>{{ currency(record.actualPaymentAmount) }}</strong>
                  </article>
                  <article class="metric-card">
                    <span>钱包抵扣</span>
                    <strong>{{ currency(record.walletUsedAmount) }}</strong>
                  </article>
                  <article class="metric-card">
                    <span>外部支付</span>
                    <strong>{{ currency(record.externalPayAmount) }}</strong>
                  </article>
                  <article class="metric-card">
                    <span>退款原因</span>
                    <strong>{{ record.refundReason || "--" }}</strong>
                  </article>
                  <article class="metric-card">
                    <span>日均价格</span>
                    <strong>{{ currency(record.dailyPrice) }}</strong>
                  </article>
                <article class="metric-card">
                  <span>调价差额</span>
                  <strong>{{ currency(record.adjustmentAmount) }}</strong>
                </article>
                <article class="metric-card">
                  <span>原价总额</span>
                  <strong>{{ currency(record.paymentOriginalAmount || recordOriginalTotal(record)) }}</strong>
                </article>
                <article class="metric-card">
                  <span>优惠金额</span>
                  <strong>{{ currency(record.paymentDiscountAmount || recordDiscountTotal(record)) }}</strong>
                </article>
                <article class="metric-card">
                  <span>支付时间</span>
                  <strong>{{ formatDateTime(record.paidAt) }}</strong>
                </article>
              </div>

              <div v-if="record.planItems.length" class="plan-items">
                <article
                  v-for="(item, index) in record.planItems"
                  :key="item.id || item.Id || `${record.id}-item-${index}`"
                  class="plan-item"
                >
                  <div>
                    <div class="plan-name">{{ item.productName || item.ProductName || `产品 ${index + 1}` }}</div>
                    <div class="plan-meta">{{ planItemSummary(item) }}</div>
                    <div class="plan-discount-meta">{{ planItemDiscountSummary(item) }}</div>
                  </div>
                  <strong>{{ currency(planItemAmount(item)) }}</strong>
                </article>
              </div>

              <div v-if="record.precautions" class="note-card">
                <div class="subsection-kicker">注意事项</div>
                <div class="note-content">{{ record.precautions }}</div>
              </div>

              <section class="audit-card">
                <div class="subsection-kicker">优惠留痕</div>
                <div class="audit-grid">
                  <article class="audit-item">
                    <span>支付单快照</span>
                    <strong>{{ record.paymentMemberLevelLabel || record.paymentMemberLevelKey || "--" }}</strong>
                    <small>原价 {{ currency(record.paymentOriginalAmount || recordOriginalTotal(record)) }}</small>
                    <small>优惠 {{ currency(record.paymentDiscountAmount || recordDiscountTotal(record)) }}</small>
                  </article>
                  <article class="audit-item">
                    <span>发货单快照</span>
                    <strong>{{ record.fulfillmentMemberLevelLabel || record.fulfillmentMemberLevelKey || "--" }}</strong>
                    <small>原价 {{ currency(record.fulfillmentOriginalAmount || record.paymentOriginalAmount || recordOriginalTotal(record)) }}</small>
                    <small>优惠 {{ currency(record.fulfillmentDiscountAmount || record.paymentDiscountAmount || recordDiscountTotal(record)) }}</small>
                  </article>
                </div>
              </section>
            </section>

            <aside class="logistics-card">
              <div class="section-title">物流信息</div>

              <div class="logistics-grid">
                <article class="logistics-item">
                  <span>物流公司</span>
                  <input
                    v-model="ensureShipmentForm(record).carrier"
                    :disabled="record.fulfillmentStatus !== 'paid_pending_ship'"
                    placeholder="例如：顺丰"
                  />
                </article>
                <article class="logistics-item">
                  <span>物流单号</span>
                  <input
                    v-model="ensureShipmentForm(record).trackingNo"
                    :disabled="record.fulfillmentStatus !== 'paid_pending_ship'"
                    placeholder="录入物流单号"
                  />
                </article>
                <article class="logistics-item">
                  <span>发货时间</span>
                  <strong>{{ formatDateTime(record.shippedAt) }}</strong>
                </article>
                  <article class="logistics-item">
                    <span>签收时间</span>
                    <strong>{{ formatDateTime(record.deliveredAt) }}</strong>
                  </article>
                  <article class="logistics-item logistics-item-wide">
                    <span>退款备注</span>
                    <input
                      v-model="ensureRefundForm(record).reason"
                      :disabled="record.paymentStatus !== 'paid'"
                      placeholder="可填写退款原因，便于后续留痕"
                    />
                  </article>
                </div>

              <div class="promotion-state-card">
                <div class="subsection-kicker">推广结算状态</div>
                <div class="promotion-state-row">
                  <span class="status-chip" :class="promotionSettlementTone(record)">
                    {{ promotionSettlementLabel(record) }}
                  </span>
                  <small>{{ promotionSettlementHint(record) }}</small>
                </div>
              </div>

              <div class="logistics-actions">
                <button
                  class="primary full-width"
                  :disabled="record.fulfillmentStatus !== 'paid_pending_ship'"
                  @click="ship(record)"
                >
                  {{ record.fulfillmentStatus === "paid_pending_ship" ? "提交物流并标记发货" : "当前订单无需发货操作" }}
                </button>
                <button
                  class="ghost full-width"
                  :disabled="record.fulfillmentStatus !== 'shipped'"
                  @click="deliver(record)"
                >
                  {{ record.fulfillmentStatus === "shipped" ? "标记签收并转待结算" : "当前订单无需签收操作" }}
                </button>
                <button
                  class="danger full-width"
                  :disabled="record.paymentStatus !== 'paid'"
                  @click="refund(record)"
                >
                  {{ record.paymentStatus === "paid" ? "退款并退回钱包" : "当前订单无需退款操作" }}
                </button>
              </div>
            </aside>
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
    </section>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.orders-page,
.stats-grid,
.order-list,
.order-body,
.order-info,
.metric-grid,
.plan-items,
.logistics-grid,
.logistics-actions,
.audit-grid {
  display: grid;
  gap: 16px;
}

.toolbar-card,
.panel-card,
.stat-card,
.order-card,
.metric-card,
.plan-item,
.logistics-card,
.logistics-item,
.note-card,
.audit-card,
.audit-item {
  border-radius: 24px;
  background: rgba(255, 255, 255, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.toolbar-card,
.panel-card,
.order-card,
.logistics-card,
.audit-card {
  padding: 20px;
}

.toolbar-kicker,
.panel-kicker,
.section-title,
.subsection-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.panel-head h3,
.filters-head h2 {
  margin: 8px 0 0;
  color: #0f172a;
}

.filters-head h2 {
  font-size: 28px;
}

.order-meta,
.plan-meta,
.plan-discount-meta,
.note-content,
.audit-item small {
  color: #64748b;
  line-height: 1.7;
}

.plan-discount-meta {
  margin-top: 4px;
  color: #0f766e;
  font-size: 13px;
  font-weight: 700;
}

.filters-card {
  display: grid;
  gap: 14px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 28%),
    linear-gradient(180deg, #ffffff, #f8fbff);
}

.filters-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.refresh-button {
  min-width: 132px;
}

.filter-grid {
  display: grid;
  grid-template-columns: minmax(360px, 1.8fr) minmax(220px, 1fr) minmax(220px, 1fr);
  gap: 12px;
  align-items: stretch;
}

input,
select {
  width: 100%;
  min-height: 52px;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 12px 14px;
  background: #f8fafc;
  color: #0f172a;
  font-size: 15px;
}

button {
  border: none;
  border-radius: 16px;
  padding: 12px 16px;
  font-size: 15px;
  font-weight: 800;
  cursor: pointer;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.ghost {
  background: rgba(255, 255, 255, 0.96);
  border: 1px solid #dbe7f3;
  color: #0f172a;
}

.danger {
  background: linear-gradient(135deg, #ef4444, #dc2626);
  color: #ffffff;
}

.full-width {
  width: 100%;
}

.feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
}

.stats-grid {
  grid-template-columns: repeat(3, minmax(0, 1fr));
  align-items: stretch;
}

.stat-card,
.metric-card,
.plan-item,
.logistics-item {
  padding: 16px;
}

.stat-card {
  min-height: 128px;
  display: flex;
  flex-direction: column;
  justify-content: space-between;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 32%),
    linear-gradient(180deg, #ffffff, #f8fbff);
}

.stat-card span,
.metric-card span,
.logistics-item span,
.audit-item span {
  display: block;
  font-size: 13px;
  color: #64748b;
}

.stat-card strong,
.metric-card strong,
.logistics-item strong,
.order-title,
.plan-name,
.audit-item strong {
  display: block;
  margin-top: 8px;
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.stat-card strong {
  margin-top: 14px;
  font-size: 38px;
  line-height: 1;
}

.panel-head,
.order-top,
.status-list,
.plan-item {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.order-card {
  padding: 24px;
  background:
    linear-gradient(180deg, rgba(255, 255, 255, 0.98), rgba(248, 250, 252, 0.98));
}

.order-top {
  padding-bottom: 16px;
  border-bottom: 1px solid #e5edf5;
}

.order-body {
  grid-template-columns: minmax(0, 1.4fr) 360px;
  margin-top: 18px;
}

.order-info {
  gap: 18px;
}

.metric-grid {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}

.metric-card {
  background: #f8fafc;
  border: 1px solid #e7eef5;
}

.plan-item {
  align-items: center;
  background: #ffffff;
  border: 1px solid #e7eef5;
}

.logistics-card {
  background:
    radial-gradient(circle at top right, rgba(219, 234, 254, 0.42), transparent 30%),
    linear-gradient(180deg, #ffffff, #f8fbff);
  border: 1px solid #dbe7f3;
}

.logistics-grid {
  margin-top: 14px;
}

.logistics-item-wide {
  grid-column: 1 / -1;
}

.status-chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 36px;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 800;
  background: #f8fafc;
  color: #334155;
}

.status-chip.accent {
  background: #dcfce7;
  color: #166534;
}

.status-chip.soft {
  background: #eff6ff;
  color: #1d4ed8;
}

.status-chip.warning {
  background: #fff7e8;
  color: #b45309;
}

.status-chip.success {
  background: #dcfce7;
  color: #166534;
}

.status-chip.danger {
  background: #fee2e2;
  color: #b91c1c;
}

.status-chip.neutral {
  background: #f3f4f6;
  color: #4b5563;
}

.note-card {
  background: #f8fafc;
  border: 1px solid #e7eef5;
}

.audit-card {
  background:
    radial-gradient(circle at top right, rgba(20, 184, 166, 0.08), transparent 32%),
    linear-gradient(180deg, #ffffff, #f8fbff);
  border: 1px solid #dbe7f3;
}

.promotion-state-card {
  display: grid;
  gap: 10px;
  padding: 16px;
  border-radius: 18px;
  background: linear-gradient(180deg, #fbfdff, #f5f9fd);
  border: 1px solid #dbe7f3;
}

.promotion-state-row {
  display: grid;
  gap: 8px;
}

.promotion-state-row small {
  color: #6b7280;
  font-size: 13px;
  line-height: 1.6;
}

.audit-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
  margin-top: 14px;
}

.audit-item {
  padding: 16px;
  background: #ffffff;
  border: 1px solid #e7eef5;
}

.empty-box {
  display: grid;
  place-items: center;
  min-height: 140px;
  border: 1px dashed #cbd5e1;
  border-radius: 22px;
  background: #f8fafc;
  color: #64748b;
  text-align: center;
  padding: 20px;
}

@media (max-width: 1360px) {
  .order-body {
    grid-template-columns: 1fr;
  }

  .filter-grid,
  .metric-grid,
  .stats-grid,
  .audit-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 780px) {
  .filter-grid,
  .metric-grid,
  .stats-grid,
  .audit-grid {
    grid-template-columns: 1fr;
  }

  .filters-head,
  .panel-head,
  .order-top,
  .plan-item {
    flex-direction: column;
    align-items: flex-start;
  }

  .refresh-button {
    width: 100%;
  }
}
</style>
