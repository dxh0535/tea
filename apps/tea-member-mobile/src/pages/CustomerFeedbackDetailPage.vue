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
<div class="phone-shell feedback-detail-shell">
  <section class="feedback-detail-page">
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
        <img v-if="selectedCustomerFeedback.coverMediaUrl" :src="selectedCustomerFeedback.coverMediaUrl" alt="客户反馈脱敏图片" @error="$event.currentTarget.style.display = 'none'" />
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
        <div>
          <span>开始调理时间</span>
          <strong>{{ selectedCustomerFeedback.startTreatmentAt ? new Date(selectedCustomerFeedback.startTreatmentAt).toLocaleDateString("zh-CN") : "未填写" }}</strong>
        </div>
      </section>

      <section v-if="selectedCustomerFeedback.commonSymptoms?.length || selectedCustomerFeedback.extraSymptoms?.length" class="search-detail-card">
        <div class="section-head"><div class="eyebrow">相关症状</div></div>
        <div class="search-chip-row detail">
          <span v-for="symptom in selectedCustomerFeedback.commonSymptoms" :key="`common-${symptom}`">{{ symptom }}</span>
          <span v-for="symptom in selectedCustomerFeedback.extraSymptoms" :key="`extra-${symptom}`">{{ symptom }}</span>
        </div>
      </section>

      <section v-if="selectedCustomerFeedback.media?.length" class="search-detail-card">
        <div class="section-head"><div class="eyebrow">调理前后记录</div></div>
        <div class="feedback-stage-wall">
          <div>
            <strong>调理前</strong>
            <div class="feedback-detail-media-wall">
              <template v-for="media in selectedCustomerFeedback.beforeMedia" :key="media.id || media.storageUrl">
                <img v-if="media.mediaType === 'image'" :src="media.storageUrl" alt="调理前脱敏图片" />
                <video v-else :src="media.storageUrl" controls playsinline></video>
              </template>
            </div>
          </div>
          <div>
            <strong>调理后</strong>
            <div class="feedback-detail-media-wall">
              <template v-for="media in selectedCustomerFeedback.afterMedia" :key="media.id || media.storageUrl">
                <img v-if="media.mediaType === 'image'" :src="media.storageUrl" alt="调理后脱敏图片" />
                <video v-else :src="media.storageUrl" controls playsinline></video>
              </template>
            </div>
          </div>
        </div>
      </section>

      <button class="primary wide search-consult-button" @click="startConsultationFromSearch(selectedCustomerFeedback)">一人一方定制</button>
    </template>

    <div v-else class="empty-box section-empty">这条客户反馈暂时无法查看。</div>
  </section>
</div>
</template>
