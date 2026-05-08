<script>
export default {
  name: "PromotionPage",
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
        <div class="eyebrow">我的推广</div>
      </div>
      <button class="ghost small" @click="navigate('/profile')">返回个人中心</button>
    </div>

    <section class="info-card detail-card promotion-overview-card">
      <div class="section-head"><div class="eyebrow">推广概览</div></div>
      <div class="promotion-identity-card">
        <div class="promotion-identity-row">
          <span>当前身份</span>
          <strong>{{ promotionRoleLabel }}</strong>
        </div>
        <div class="promotion-identity-row">
          <span>审核状态</span>
          <strong>{{ promotionStatusLabel }}</strong>
        </div>
        <div class="promotion-identity-row">
          <span>所属城市</span>
          <strong>{{ promotionData.member?.cityName || promotionData.member?.CityName || "未设置" }}</strong>
        </div>
      </div>
      <div class="promotion-summary-grid">
        <article class="promotion-summary-item">
          <span>邀请人数</span>
          <strong>{{ promotionDirectMembers }}</strong>
        </article>
      </div>
    </section>
  </section>
</div>

</template>
