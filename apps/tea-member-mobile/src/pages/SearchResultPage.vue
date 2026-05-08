<script>
export default {
  name: "SearchResultPage",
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
  <section class="record-page-card search-page-card">
    <div class="page-head search-page-head">
      <div>
        <div class="eyebrow">调理方向详情</div>
        <h2>{{ selectedSearchDetail?.secondaryCategoryName || "暂无详情" }}</h2>
      </div>
      <button class="ghost small" @click="navigate('/search')">返回搜索</button>
    </div>

    <template v-if="selectedSearchDetail">
      <section class="search-detail-hero">
        <span>{{ selectedSearchDetail.primaryCategoryName }}</span>
        <h3>{{ selectedSearchDetail.secondaryCategoryName }}</h3>
        <p>{{ selectedSearchDetail.secondaryDescription || selectedSearchDetail.primaryDescription || "暂无一句话描述。" }}</p>
      </section>

      <section v-if="selectedSearchDetail.tongueImageUrl || selectedSearchDetail.tongueDescription" class="search-detail-card">
        <div class="section-head"><div class="eyebrow">舌象提醒</div></div>
        <img v-if="selectedSearchDetail.tongueImageUrl" :src="selectedSearchDetail.tongueImageUrl" alt="舌象参考" class="search-tongue-image" />
        <p>{{ selectedSearchDetail.tongueDescription || "暂无舌象描述。" }}</p>
      </section>

      <section class="search-detail-card">
        <div class="section-head"><div class="eyebrow">常见症状</div></div>
        <div v-if="selectedSearchDetail.matchedCommonSymptoms.length" class="search-chip-row detail">
          <span v-for="symptom in selectedSearchDetail.matchedCommonSymptoms" :key="symptom.id">{{ symptom.name }}</span>
        </div>
        <p v-else>暂无常见症状提醒。</p>
      </section>

      <section class="search-detail-card">
        <div class="section-head"><div class="eyebrow">附加症状</div></div>
        <div v-if="selectedSearchDetail.matchedExtraSymptoms.length" class="search-chip-row detail extra">
          <span v-for="symptom in selectedSearchDetail.matchedExtraSymptoms" :key="symptom.id">{{ symptom.name }}</span>
        </div>
        <p v-else>暂无附加症状配置。</p>
      </section>

      <section v-if="false && selectedSearchDetail.customerFeedbacks?.length" class="search-detail-card customer-feedback-section">
        <div class="section-head">
          <div>
            <div class="eyebrow">同类调理反馈</div>
            <h3>这些用户也在调理这个方向</h3>
            <p>精选内容已做隐私脱敏，仅展示调理方向和反馈感受。</p>
          </div>
        </div>
        <div class="customer-feedback-list">
          <article
            v-for="item in selectedSearchDetail.customerFeedbacks"
            :key="item.id"
            class="customer-feedback-card"
            @click="openCustomerFeedbackDetail(item.id)"
          >
            <div class="customer-feedback-copy">
              <div class="feedback-user-line">
                <span class="feedback-user">{{ item.anonymousName }}</span>
                <span v-if="item.ageRange" class="feedback-meta-pill">{{ item.ageRange }}</span>
                <span class="feedback-meta-pill">{{ item.cycleText || "周期未填" }}</span>
                <span v-if="item.hasVideo" class="feedback-meta-pill video">含视频反馈</span>
              </div>
              <h4>{{ item.title }}</h4>
              <p class="feedback-direction">调理方向：{{ item.primaryCategoryName }} / {{ item.secondaryCategoryName }}</p>
            </div>

            <div
              v-if="item.commonSymptoms?.length || item.extraSymptoms?.length"
              class="feedback-symptom-groups"
            >
              <div v-if="item.commonSymptoms?.length" class="feedback-symptom-group">
                <strong>常见症状</strong>
                <div class="feedback-tags">
                  <span v-for="symptom in item.commonSymptoms.slice(0, 6)" :key="`feedback-common-${item.id}-${symptom}`">{{ symptom }}</span>
                  <span v-if="item.commonSymptoms.length > 6">+{{ item.commonSymptoms.length - 6 }}</span>
                </div>
              </div>
              <div v-if="item.extraSymptoms?.length" class="feedback-symptom-group">
                <strong>附加症状</strong>
                <div class="feedback-tags extra">
                  <span v-for="symptom in item.extraSymptoms.slice(0, 6)" :key="`feedback-extra-${item.id}-${symptom}`">{{ symptom }}</span>
                  <span v-if="item.extraSymptoms.length > 6">+{{ item.extraSymptoms.length - 6 }}</span>
                </div>
              </div>
            </div>

            <div v-if="item.coverImageUrl" class="customer-feedback-media-grid">
              <img :src="item.coverImageUrl" alt="客户反馈脱敏图片" />
            </div>

            <div class="feedback-card-actions">
              <button class="ghost small" @click.stop="openCustomerFeedbackDetail(item.id)">查看详情</button>
              <button class="primary small" @click.stop="startConsultationFromSearch(selectedSearchDetail)">我也想咨询</button>
            </div>
          </article>
        </div>
      </section>

      <section class="search-detail-card">
        <div class="section-head"><div class="eyebrow">相关茶饮方案</div></div>
        <div v-if="selectedSearchDetail.relatedProducts.length" class="search-detail-product-list">
          <article v-for="product in selectedSearchDetail.relatedProducts" :key="product.id" class="tea-plan-card">
            <div class="tea-plan-main">
              <div class="tea-plan-name">
                <strong>{{ product.name }}</strong>
              </div>
              <div class="tea-plan-meta">
                <span>调理周期：默认 {{ product.defaultDays || 15 }} 天</span>
                <span>累计售出 {{ Number(product.salesCount || 0) }} 包</span>
              </div>
              <div class="tea-plan-price">{{ formatCurrency(product.dailyPrice ?? product.price) }}/天</div>
            </div>
            <div class="tea-plan-sales">总价：{{ formatCurrency(product.totalPrice || Number(product.dailyPrice || product.price || 0) * Number(product.defaultDays || 15)) }}</div>
          </article>
        </div>
        <p v-else>暂无匹配茶饮方案，可先发起在线咨询。</p>
      </section>

      <div class="search-action-stack">
        <button
          v-if="selectedSearchDetail.relatedProducts.length"
          class="primary wide search-buy-button"
          :disabled="busy"
          @click="startTeaProductPurchaseFromSearch(selectedSearchDetail)"
        >
          {{ busy ? "正在创建订单..." : "去购买" }}
        </button>
        <button class="primary wide search-consult-button" @click="startOnlineChatFromSearch(selectedSearchDetail)">
          一人一方 茶饮定制
        </button>
      </div>
    </template>

    <div v-else class="empty-box section-empty">未找到该调理方向，建议返回搜索重新查看。</div>
  </section>
</div>
</template>
