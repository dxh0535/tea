<script>
export default {
  name: "TherapyDiaryPage",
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
  <section class="record-page-card featured-diary-page">
    <div class="page-head search-page-head">
      <div>
        <div class="eyebrow">客户反馈</div>
        <h2>调理反馈精选</h2>
      </div>
      <button class="ghost small" @click="navigate('/')">返回首页</button>
    </div>

    <div v-if="featuredDiaryLoading" class="empty-box section-empty">正在加载客户反馈...</div>

    <div v-else-if="featuredDiaryData.items.length" class="featured-diary-list">
      <article
        v-for="item in featuredDiaryData.items"
        :key="item.id"
        class="featured-diary-card"
        @click="openCustomerFeedbackDetail(item.id)"
      >
        <div class="featured-diary-meta">
          <span>{{ item.anonymousName || "匿名用户" }}</span>
          <span v-if="item.ageRange">{{ item.ageRange }}</span>
          <span v-if="item.cycleText">{{ item.cycleText }}</span>
        </div>

        <h3>{{ item.title || "调理反馈" }}</h3>
        <p class="featured-diary-direction">
          调理方向：{{ item.primaryCategoryName || "调理方向" }} / {{ item.secondaryCategoryName || "未设置" }}
        </p>
        <p v-if="item.summary || item.content" class="featured-diary-summary">
          {{ item.summary || item.content }}
        </p>

        <div v-if="item.commonSymptoms?.length || item.extraSymptoms?.length || item.effectTags?.length" class="search-chip-row detail featured-diary-tags">
          <span v-for="tag in item.effectTags" :key="`effect-${item.id}-${tag}`">{{ tag }}</span>
          <span v-for="symptom in item.commonSymptoms" :key="`common-${item.id}-${symptom}`">{{ symptom }}</span>
          <span v-for="symptom in item.extraSymptoms" :key="`extra-${item.id}-${symptom}`">{{ symptom }}</span>
        </div>

        <div v-if="item.coverImageUrl || item.videoUrl || item.hasVideo" class="featured-diary-media">
          <img v-if="item.coverImageUrl" :src="item.coverImageUrl" alt="精选日记脱敏图片" />
          <span v-if="item.videoUrl || item.hasVideo">含视频反馈</span>
        </div>

        <button class="ghost wide" type="button" @click.stop="openCustomerFeedbackDetail(item.id)">查看详情</button>
      </article>
    </div>

    <div v-else class="empty-box section-empty">
      暂无客户反馈，后台发布客户反馈精选后会显示在这里。
    </div>
  </section>
</div>
</template>
