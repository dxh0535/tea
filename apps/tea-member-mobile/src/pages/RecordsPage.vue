<script>
export default {
  name: "RecordsPage",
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
<div class="phone-shell records-page-shell">
  <section class="record-page-card records-page-card">
    <div class="page-head">
      <div>
        <div class="eyebrow">调理记录</div>
        <h1>我的调理档案</h1>
        <p>查看食疗方案、订单与周期记录</p>
      </div>
      <button class="ghost small" @click="navigate('/products')">返回四季养生</button>
    </div>

    <section v-if="historyRecords.length" class="info-card detail-card therapy-summary-card">
      <div class="section-head"><div class="eyebrow">调理概览</div></div>
      <div class="therapy-summary-grid">
        <article class="therapy-summary-item">
          <span>调理总次数</span>
          <strong>{{ historyRecordCount }}</strong>
          <em>已归档的调理记录总数</em>
        </article>
        <article class="therapy-summary-item">
          <span>调理总天数</span>
          <strong>{{ historyRecordTotalDays }}</strong>
          <em>累计调理周期天数</em>
        </article>
      </div>
    </section>

    <div v-if="historyRecords.length" class="record-list">
      <button v-for="record in historyRecords" :key="record.id" class="record-list-item" @click="navigate(`/records/${record.id}`)">
        <div class="record-list-top">
          <div class="record-list-title"><span class="record-type-chip">食疗调理</span></div>
          <span class="order-status" :class="{ ready: record.paymentStatus === 'pending', paid: record.paymentStatus === 'paid' }">
            {{ recordPaymentStatusLabel(record) }}
          </span>
        </div>
        <div class="record-list-meta">
          <span class="record-session-no">{{ record.sessionNo }}</span>
          <span class="record-date">调理日期：{{ formatRecordDate(record.queuedAt) }}</span>
          <span>调理周期：{{ record.days }} 天</span>
          <span>调理状态：{{ therapyStatusLabel(record) }}</span>
        </div>
        <div class="record-list-bottom">
          <span class="record-price-label">订单金额</span>
          <strong class="record-price">{{ formatCurrency(record.totalPrice) }}</strong>
        </div>
      </button>
    </div>

    <div v-else class="empty-box section-empty">暂无数据</div>
  </section>
</div>

</template>
