<script>
export default {
  name: "SettlementRecordsPage",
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
  <section class="record-page-card">
    <div class="page-head">
      <div>
        <div class="eyebrow">推广中心</div>
      </div>
      <button class="ghost small" @click="navigate('/profile')">返回个人中心</button>
    </div>

    <section class="info-card detail-card">
      <div class="section-head"><div class="eyebrow">历史结算单</div></div>
      <p class="wallet-page-tip">这里显示平台已经完成汇总结算的结算单记录，一条结算单可能对应多笔红包。</p>
      <div v-if="promotionData.settlements?.length" class="record-list compact-list">
        <article v-for="item in promotionData.settlements" :key="item.id || item.Id" class="record-list-item static-card">
          <div class="record-status-row">
            <span class="record-status-badge" :class="settlementStatusTone(item.status || item.Status)">
              {{ settlementStatusLabel(item.status || item.Status) }}
            </span>
            <small class="record-status-hint">结算完成后，对应红包会归档到本页。</small>
          </div>
          <div class="record-list-meta single-column">
            <span>结算单号：{{ item.id || item.Id }}</span>
            <span>结算状态：{{ settlementStatusLabel(item.status || item.Status) }}</span>
            <span>创建时间：{{ formatRecordDate(item.createdAt || item.CreatedAt) }}</span>
            <span>完成时间：{{ formatRecordDate(item.completedAt || item.CompletedAt) }}</span>
          </div>
          <div class="record-list-bottom">
            <span class="record-price-label">结算金额</span>
            <strong class="record-price">{{ formatCurrency(item.totalAmount || item.TotalAmount || 0) }}</strong>
          </div>
        </article>
      </div>
      <div v-else class="empty-box section-empty">暂无结算记录</div>
    </section>
  </section>
</div>
</template>
