<script>
export default {
  name: "PlanPaymentPage",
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
<div class="phone-shell">
  <section class="record-page-card plan-payment-page">
    <div class="page-head">
      <div>
        <div class="eyebrow">调理方案</div>
        <h2>确认方案与支付</h2>
      </div>
      <button class="ghost small" @click="navigate('/online-chat')">返回在线咨询</button>
    </div>

    <template v-if="selectedPlanPaymentRecord?.planItems?.length">
      <section class="order-card detail-card">
        <div class="section-head">
          <div class="eyebrow">顾问推荐方案</div>
          <span class="order-status" :class="{ ready: selectedPlanPaymentRecord.paymentStatus === 'pending', paid: selectedPlanPaymentRecord.paymentStatus === 'paid' }">
            {{ recordPaymentStatusLabel(selectedPlanPaymentRecord) }}
          </span>
        </div>
        <div class="order-stack">
          <div class="order-summary">
            <div><span>调理天数</span><strong>{{ selectedPlanPaymentRecord.days }} 天</strong></div>
            <div><span>会话编号</span><strong>{{ selectedPlanPaymentRecord.sessionNo }}</strong></div>
          </div>

          <div class="product-list">
            <article v-for="item in selectedPlanPaymentRecord.planItems" :key="item.productId || item.ProductId" class="product-item">
              <div>
                <strong>{{ item.productName || item.ProductName }}</strong>
                <p>{{ planItemPriceSummary(item) }}</p>
                <p class="product-discount-line">{{ planItemDiscountSummary(item) }}</p>
                <p>{{ item.line || item.Line }} · {{ planItemDays(item) > 0 ? `${planItemDays(item)} 天` : "按件计费" }}</p>
              </div>
              <span>{{ formatCurrency(planItemSubtotal(item)) }}</span>
            </article>
          </div>

          <div v-if="selectedPlanPaymentRecord.precautions" class="notice-box">
            <div class="eyebrow">注意事项</div>
            <p>{{ selectedPlanPaymentRecord.precautions }}</p>
          </div>

          <div class="order-price-detail">
            <h3>价格明细</h3>
            <div class="order-price-line total">
              <div>
                <strong>商品总价</strong>
                <span>共 {{ selectedPlanPaymentRecord.planItems.length }} 件宝贝</span>
              </div>
              <b>{{ formatCurrency(recordOriginalTotal(selectedPlanPaymentRecord)) }}</b>
            </div>
            <div class="order-price-line discount">
              <div>
                <strong>平台优惠</strong>
              </div>
              <b>- {{ formatCurrency(recordDiscountTotal(selectedPlanPaymentRecord)) }}</b>
            </div>
            <div class="order-price-line subsidy">
              <span>官方限时补贴</span>
              <b>- {{ formatCurrency(recordDiscountTotal(selectedPlanPaymentRecord)) }}</b>
            </div>
            <div class="order-price-footer">
              <span>优惠共减 <strong>{{ formatCurrency(recordDiscountTotal(selectedPlanPaymentRecord)) }}</strong></span>
              <span class="divider"></span>
              <span>合计 <strong>{{ formatCurrency(selectedPlanPaymentRecord.actualPaymentAmount) }}</strong></span>
            </div>
          </div>

          <div v-if="selectedPlanPaymentRecord.paymentStatus === 'pending'" class="wallet-payment-panel">
            <div class="payment-method-title">支付方式</div>
            <button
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
            <p class="wallet-page-tip">余额不足时，将自动组合在线支付。</p>
          </div>

          <button v-if="selectedPlanPaymentRecord.paymentStatus === 'pending'" class="primary wide pay-button" :disabled="busy" @click="pay">立即支付</button>
          <button v-else class="ghost wide" @click="navigate('/online-chat')">返回在线咨询</button>
        </div>
      </section>
    </template>

    <div v-else class="empty-box section-empty">
      <strong>正在读取调理方案</strong>
      <span>如果长时间没有显示，请返回在线咨询后重新打开方案卡片。</span>
    </div>
  </section>
</div>
</template>
