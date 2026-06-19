<script>
export default {
  name: "RecordDetailPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    return props.ctx;
  }
};
</script>

<template>
<div class="phone-shell record-detail-shell">
  <section class="record-page-card record-detail-page-card">
    <div class="page-head">
      <div>
        <div class="eyebrow">调理记录详情</div>
        <h1>方案与订单详情</h1>
        <p>查看健康评估、食疗方案与支付明细</p>
      </div>
      <button class="ghost small" @click="navigate('/records')">返回记录列表</button>
    </div>

    <template v-if="selectedHistoryRecord">
      <section class="info-card detail-card">
        <div class="section-head"><div class="eyebrow">健康评估</div></div>
        <div v-if="selectedHistoryRecord.symptomGroups.length" class="symptom-list">
          <article v-for="group in selectedHistoryRecord.symptomGroups" :key="group.id" class="symptom-item">
            <strong>{{ group.title }}</strong>
            <div class="symptom-tags">
              <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`">{{ symptom }}</span>
            </div>
          </article>
        </div>
        <div v-if="selectedHistoryRecord.supplement" class="supplement-box">
          <div class="eyebrow">综合补充</div>
          <p>{{ selectedHistoryRecord.supplement }}</p>
        </div>
      </section>

      <section class="order-card detail-card">
        <div class="section-head">
          <div class="eyebrow">调理详情</div>
          <span class="order-status" :class="{ ready: selectedHistoryRecord.paymentStatus === 'pending', paid: selectedHistoryRecord.paymentStatus === 'paid' }">
            {{ recordPaymentStatusLabel(selectedHistoryRecord) }}
          </span>
        </div>
        <div class="order-stack">
          <div class="order-summary">
            <div><span>调理天数</span><strong>{{ selectedHistoryRecord.days }} 天</strong></div>
            <div><span>会话编号</span><strong>{{ selectedHistoryRecord.sessionNo }}</strong></div>
          </div>
          <div v-if="selectedHistoryRecord.planItems.length" class="product-list">
            <article v-for="item in selectedHistoryRecord.planItems" :key="`${selectedHistoryRecord.id}-${item.productId || item.ProductId}`" class="product-item">
              <div>
                <strong>{{ item.productName || item.ProductName }}</strong>
                <p>{{ planItemPriceSummary(item) }}</p>
                <p class="product-discount-line">{{ planItemDiscountSummary(item) }}</p>
                <p>{{ item.line || item.Line }} · {{ planItemDays(item) > 0 ? `${planItemDays(item)} 天` : "按件计费" }}</p>
              </div>
              <span>{{ formatCurrency(planItemSubtotal(item)) }}</span>
            </article>
          </div>
          <div v-if="selectedHistoryRecord.precautions" class="notice-box">
            <div class="eyebrow">注意事项</div>
            <p>{{ selectedHistoryRecord.precautions }}</p>
          </div>

          <div class="order-price-detail">
            <h3>价格明细</h3>
            <div class="order-price-line total">
              <div>
                <strong>商品总价</strong>
                <span>共 {{ selectedHistoryRecord.planItems.length }} 件宝贝</span>
              </div>
              <b>{{ formatCurrency(recordOriginalTotal(selectedHistoryRecord)) }}</b>
            </div>
            <div class="order-price-line discount">
              <div>
                <strong>平台优惠</strong>
              </div>
              <b>- {{ formatCurrency(recordDiscountTotal(selectedHistoryRecord)) }}</b>
            </div>
            <div class="order-price-line subsidy">
              <span>官方限时补贴</span>
              <b>- {{ formatCurrency(recordDiscountTotal(selectedHistoryRecord)) }}</b>
            </div>
            <div class="order-price-footer">
              <span>优惠共减 <strong>{{ formatCurrency(recordDiscountTotal(selectedHistoryRecord)) }}</strong></span>
              <span class="divider"></span>
              <span>合计 <strong>{{ formatCurrency(selectedHistoryRecord.actualPaymentAmount) }}</strong></span>
            </div>
          </div>

          <div v-if="selectedHistoryRecord.paymentStatus === 'pending'" class="wallet-payment-panel">
            <div class="payment-method-title">支付方式</div>
            <button
              v-if="walletPaymentEnabled"
              class="payment-method-row wallet"
              :class="{ selected: walletPaymentSelected }"
              type="button"
              @click="walletPaymentSelected = !walletPaymentSelected"
            >
              <span class="payment-method-icon">钱</span>
              <span class="payment-method-copy">
                <strong>余额支付</strong>
                <em>可用余额 {{ formatCurrency(walletAvailableBalance) }}，优先抵扣 {{ formatCurrency(pendingPaymentWalletUsedAmount) }}</em>
              </span>
              <span class="payment-method-check" aria-hidden="true"></span>
            </button>
            <div class="payment-method-row online" :class="{ selected: pendingPaymentExternalAmount > 0 }">
              <span class="payment-method-icon">微</span>
              <span class="payment-method-copy">
                <strong>在线支付</strong>
                <em>需在线支付 {{ formatCurrency(pendingPaymentExternalAmount) }}</em>
              </span>
            </div>
            <p v-if="walletPaymentEnabled" class="wallet-page-tip">余额不足时，将自动组合在线支付。</p>
          </div>

          <button v-if="selectedHistoryRecord.paymentStatus === 'pending'" class="primary wide pay-button" :disabled="busy" @click="pay">立即支付</button>
        </div>
      </section>
    </template>

    <div v-else class="empty-box section-empty">暂无数据</div>
  </section>
</div>
</template>
