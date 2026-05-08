<script>
export default {
  name: "PromotionApplyPage",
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
        <div class="eyebrow">申请推广身份</div>
        <h2 class="profile-title">申请成为健康管家</h2>
      </div>
      <button class="ghost small" @click="navigate('/profile')">返回个人中心</button>
    </div>

    <section class="info-card detail-card promotion-status-card" :class="`status-${promotionStatusKey}`">
      <div class="section-head">
        <div class="eyebrow">申请状态</div>
      </div>
      <div class="promotion-status-main">
        <strong>{{ promotionStatusLabel }}</strong>
        <p>{{ promotionStatusHelp }}</p>
      </div>
      <div class="promotion-status-meta">
        <span>当前身份：{{ promotionRoleLabel }}</span>
        <span>所属地区：{{ profileCityName || "未填写" }}</span>
        <span v-if="promotionSubmittedAt">最近提交：{{ formatRecordDate(promotionSubmittedAt) }}</span>
      </div>
      <div v-if="promotionRejectReason" class="promotion-reject-note">
        <span>驳回意见</span>
        <p>{{ promotionRejectReason }}</p>
      </div>
    </section>

    <section v-if="promotionStatusKey !== 'pending'" class="upload-section">
      <div class="upload-section-head">
        <div class="eyebrow">申请资料</div>
      </div>
      <div class="region-select-grid">
        <select v-model="promotionForm.provinceCode" class="promotion-input">
          <option value="">请选择省份</option>
          <option v-for="item in regionOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
        <select v-model="promotionForm.cityCode" class="promotion-input" :disabled="!promotionForm.provinceCode">
          <option value="">请选择城市</option>
          <option v-for="item in regionOptions.promotionCities" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
        <select v-model="promotionForm.districtCode" class="promotion-input" :disabled="!promotionForm.cityCode">
          <option value="">请选择区县（可选）</option>
          <option v-for="item in regionOptions.promotionDistricts" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
      </div>
      <textarea
        v-model="promotionForm.reason"
        class="upload-textarea"
        placeholder="请填写申请原因、团队情况或推广计划。"
      ></textarea>
      <button class="primary wide" :disabled="busy" @click="submitPromotionApplication()">{{ promotionApplicationButtonLabel() }}</button>
    </section>

    <section v-else class="info-card detail-card">
      <div class="section-head">
        <div class="eyebrow">审核说明</div>
      </div>
      <p class="invite-tip">当前申请正在审核中，暂时无需重复提交。审核通过后，你会自动进入推广中心查看佣金、积分与健康邀请码。</p>
    </section>
  </section>
</div>
</template>
