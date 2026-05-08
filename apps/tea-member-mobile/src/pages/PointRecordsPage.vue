<script>
export default {
  name: "PointRecordsPage",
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

    <section class="info-card detail-card wallet-summary-card point-summary-card">
      <div class="section-head"><div class="eyebrow">积分概览</div></div>
      <div class="wallet-summary-head">
        <span>积分会根据订单和推广规则自动累计，生效后可用于后续权益兑换。</span>
      </div>
      <div class="promotion-summary-grid point-summary-grid">
        <article class="promotion-summary-item compact wallet-summary-item point-wallet-item">
          <span>累计积分</span>
          <strong>{{ pointTotalPoints }}</strong>
          <em>已生效和已入账积分累计展示</em>
        </article>
      </div>
    </section>

    <section class="info-card detail-card wallet-records-card">
      <div class="section-head"><div class="eyebrow">积分明细</div></div>
      <p class="wallet-page-tip">这里显示每一笔积分变化记录，便于查看来源、状态和累计情况。</p>
      <div v-if="pointData.records?.length" class="record-list compact-list">
        <article v-for="item in pointData.records" :key="item.id || item.Id" class="record-list-item static-card">
          <div class="record-status-row">
            <span class="record-status-badge" :class="pointStatusTone(item.status || item.Status)">
              {{ pointStatusLabel(item.status || item.Status) }}
            </span>
            <small class="record-status-hint">{{ pointStatusHint(item.status || item.Status) }}</small>
          </div>
          <div class="record-list-meta single-column">
            <span>积分编号：{{ item.id || item.Id }}</span>
            <span>积分状态：{{ pointStatusLabel(item.status || item.Status) }}</span>
            <span>记录时间：{{ formatRecordDate(item.createdAt || item.CreatedAt) }}</span>
            <span>关联订单：{{ item.paymentId || item.PaymentId || '--' }}</span>
          </div>
          <div class="record-list-bottom">
            <span class="record-price-label">积分数量</span>
            <strong class="record-price">{{ Number(item.points || item.Points || 0) }}</strong>
          </div>
        </article>
      </div>
      <div v-else class="empty-box section-empty">暂无积分记录</div>
    </section>
  </section>
</div>
</template>
