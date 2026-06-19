<script>
export default {
  name: "WalletPage",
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
<div class="phone-shell wallet-page-shell">
  <section class="record-page-card">
    <div class="page-head">
      <div>
        <div class="eyebrow">个人中心</div>
      </div>
      <button class="ghost small" @click="navigate('/profile')">个人中心</button>
    </div>

    <section class="info-card detail-card wallet-summary-card">
      <div class="section-head"><div class="eyebrow">钱包概览</div></div>
      <div class="wallet-summary-head">
        <span>钱包余额可用于订单支付，这里展示当前余额和近期钱包流水。</span>
      </div>
      <div class="promotion-summary-grid wallet-summary-grid wallet-balance-grid">
        <article class="promotion-summary-item compact wallet-summary-item wallet-balance-item active">
          <span>可用余额</span>
          <strong>{{ formatCurrency(walletAvailableBalance) }}</strong>
          <em>当前可用于订单支付的站内余额</em>
        </article>
        <article class="promotion-summary-item compact wallet-summary-item wallet-balance-item">
          <span>累计转入</span>
          <strong>{{ formatCurrency(walletTotalInAmount) }}</strong>
          <em>后台充值与其他入账累计</em>
        </article>
        <article class="promotion-summary-item compact wallet-summary-item wallet-balance-item">
          <span>累计支出</span>
          <strong>{{ formatCurrency(walletTotalOutAmount) }}</strong>
          <em>订单支付与退款前累计扣减</em>
        </article>
      </div>
    </section>

    <section class="info-card detail-card wallet-records-card">
      <div class="section-head"><div class="eyebrow">钱包流水</div></div>
      <p class="wallet-page-tip">这里会记录后台充值、订单扣款和退款退回等钱包余额变化。</p>
      <div v-if="walletRecentTransactions.length" class="record-list compact-list">
        <article
          v-for="item in walletRecentTransactions"
          :key="item.id || item.Id"
          class="record-list-item static-card"
        >
          <div class="record-status-row">
            <span class="record-status-badge" :class="walletTransactionDirectionLabel(item.direction || item.Direction) === '支出' ? 'invalid' : 'settled'">
              {{ walletTransactionDirectionLabel(item.direction || item.Direction) }}
            </span>
            <small class="record-status-hint">{{ item.typeLabel || item.TypeLabel || walletTransactionTypeLabel(item.type || item.Type) }}</small>
          </div>
          <div class="record-list-meta single-column">
            <span>流水编号：{{ item.id || item.Id }}</span>
            <span>流水类型：{{ item.typeLabel || item.TypeLabel || walletTransactionTypeLabel(item.type || item.Type) }}</span>
            <span>关联单号：{{ item.referenceId || item.ReferenceId || '--' }}</span>
            <span>记录时间：{{ formatRecordDate(item.createdAt || item.CreatedAt) }}</span>
          </div>
          <div class="record-list-bottom">
            <span class="record-price-label">变化后余额</span>
            <strong class="record-price">{{ formatCurrency(item.balanceAfter || item.BalanceAfter || 0) }}</strong>
          </div>
          <p class="wallet-record-amount">
            {{ walletTransactionDirectionLabel(item.direction || item.Direction) === "支出" ? "-" : "+" }}
            {{ formatCurrency(item.amount || item.Amount || 0) }}
          </p>
        </article>
      </div>
      <div v-else class="empty-box section-empty">暂无钱包流水</div>
    </section>
  </section>
</div>
</template>
