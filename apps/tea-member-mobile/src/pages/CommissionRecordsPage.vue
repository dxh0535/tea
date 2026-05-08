<script>
export default {
  name: "CommissionRecordsPage",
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

    <section class="info-card detail-card wallet-summary-card">
      <div class="section-head">
        <div class="eyebrow">红包概览</div>
      </div>
      <div class="wallet-summary-head">
        <span>签收后自动转入待结算，结算完成后进入已结算。</span>
      </div>
      <div class="promotion-summary-grid commission-summary-grid wallet-summary-grid">
        <article class="promotion-summary-item frozen compact wallet-summary-item">
          <span>冻结红包</span>
          <strong>{{ formatCurrency(commissionFrozenAmount) }}</strong>
          <em>已支付，等待签收</em>
        </article>
        <article class="promotion-summary-item settleable compact wallet-summary-item">
          <span>待结算红包</span>
          <strong>{{ formatCurrency(commissionSettleableAmount) }}</strong>
          <em>已签收，可结算</em>
        </article>
        <article class="promotion-summary-item settled compact wallet-summary-item">
          <span>已结算红包</span>
          <strong>{{ formatCurrency(commissionSettledAmount) }}</strong>
          <em>结算完成入账</em>
        </article>
      </div>
    </section>

    <section class="info-card detail-card wallet-records-card">
      <div class="section-head"><div class="eyebrow">红包明细</div></div>
      <p class="wallet-page-tip">这里显示每一笔红包流水，按订单或推广收益逐条记录当前状态。</p>
      <div v-if="commissionData.records?.length" class="record-list compact-list">
        <article v-for="item in commissionData.records" :key="item.id || item.Id" class="record-list-item static-card">
          <div class="record-status-row">
            <span class="record-status-badge" :class="commissionStatusTone(item.status || item.Status)">
              {{ commissionStatusLabel(item.status || item.Status) }}
            </span>
            <small class="record-status-hint">{{ commissionStatusHint(item.status || item.Status) }}</small>
          </div>
          <div class="record-list-meta single-column">
            <span>红包编号：{{ item.id || item.Id }}</span>
            <span>红包状态：{{ commissionStatusLabel(item.status || item.Status) }}</span>
            <span>所属城市：{{ item.cityName || item.CityName || '未设置' }}</span>
            <span>关联会话：{{ item.sessionId || item.SessionId || '--' }}</span>
            <span>记录时间：{{ formatRecordDate(item.createdAt || item.CreatedAt) }}</span>
          </div>
          <div class="record-list-bottom">
            <span class="record-price-label">红包金额</span>
            <strong class="record-price">{{ formatCurrency(item.amount || item.Amount || 0) }}</strong>
          </div>
        </article>
      </div>
      <div v-else class="empty-box section-empty">暂无红包记录</div>
    </section>
  </section>
</div>
</template>
