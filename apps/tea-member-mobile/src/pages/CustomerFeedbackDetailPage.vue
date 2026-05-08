<script>
export default {
  name: "CustomerFeedbackDetailPage",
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
<div class="phone-shell search-page-shell">
  <section class="record-page-card feedback-detail-page">
    <div class="page-head search-page-head">
      <div>
        <div class="eyebrow">精选反馈</div>
        <h2>客户调理感受</h2>
      </div>
      <button class="ghost small" @click="navigate(selectedCustomerFeedback?.secondaryCategoryId ? `/search-result/${selectedCustomerFeedback.secondaryCategoryId}` : '/search')">返回</button>
    </div>

    <div v-if="customerFeedbackLoading" class="empty-box section-empty">正在加载客户反馈...</div>

    <template v-else-if="selectedCustomerFeedback">
      <section class="feedback-detail-hero">
        <img v-if="selectedCustomerFeedback.coverImageUrl" :src="selectedCustomerFeedback.coverImageUrl" alt="客户反馈脱敏图片" />
        <div>
          <span>{{ selectedCustomerFeedback.secondaryCategoryName }}</span>
          <h3>{{ selectedCustomerFeedback.title }}</h3>
        </div>
      </section>

      <section class="search-detail-card feedback-detail-profile">
        <div>
          <span>匿名客户</span>
          <strong>{{ selectedCustomerFeedback.anonymousName }}</strong>
        </div>
        <div>
          <span>年龄段</span>
          <strong>{{ selectedCustomerFeedback.ageRange || "未公开" }}</strong>
        </div>
        <div>
          <span>调理周期</span>
          <strong>{{ selectedCustomerFeedback.cycleText || "未填写" }}</strong>
        </div>
      </section>

      <section v-if="selectedCustomerFeedback.commonSymptoms?.length || selectedCustomerFeedback.extraSymptoms?.length" class="search-detail-card">
        <div class="section-head"><div class="eyebrow">相关症状</div></div>
        <div class="search-chip-row detail">
          <span v-for="symptom in selectedCustomerFeedback.commonSymptoms" :key="`common-${symptom}`">{{ symptom }}</span>
          <span v-for="symptom in selectedCustomerFeedback.extraSymptoms" :key="`extra-${symptom}`">{{ symptom }}</span>
        </div>
      </section>

      <section v-if="selectedCustomerFeedback.videoUrl" class="search-detail-card">
        <div class="section-head"><div class="eyebrow">脱敏视频</div></div>
        <video :src="selectedCustomerFeedback.videoUrl" controls class="feedback-detail-video"></video>
      </section>

      <button class="primary wide search-consult-button" @click="startConsultationFromSearch(selectedCustomerFeedback)">我要食疗</button>
    </template>

    <div v-else class="empty-box section-empty">这条客户反馈暂时无法查看。</div>
  </section>
</div>
</template>
