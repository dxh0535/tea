<script>
import { computed } from "vue";

export default {
  name: "SearchResultPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const detail = computed(() => props.ctx.selectedSearchDetail?.value || props.ctx.selectedSearchDetail || null);
    const solutions = computed(() => props.ctx.selectedSearchProducts?.value || props.ctx.selectedSearchProducts || []);
    const selectedDays = computed(() => Number(props.ctx.selectedSearchCycleDays?.value || props.ctx.selectedSearchCycleDays || 20) || 20);

    const commonSymptoms = computed(() => detail.value?.matchedCommonSymptoms || []);
    const extraSymptoms = computed(() => detail.value?.matchedExtraSymptoms || []);
    const showcaseSymptoms = computed(() => {
      const merged = [
        ...commonSymptoms.value.map((item) => ({ ...item, group: "common" })),
        ...extraSymptoms.value.map((item) => ({ ...item, group: "extra" }))
      ];
      return merged.slice(0, 8);
    });

    const bannerTitle = computed(() => detail.value?.secondaryCategoryName || "调理方案");
    const bannerHeadline = computed(() => {
      const title = bannerTitle.value || "调理方案";
      return title.includes("方案") ? title : `${title}调理方案`;
    });
    const bannerPlanTitle = computed(() => `${selectedDays.value}天清调计划`);
    const bannerDescription = computed(() => {
      const symptomNames = showcaseSymptoms.value.slice(0, 4).map((item) => item.name).filter(Boolean);
      if (symptomNames.length) return `${symptomNames.join("、")}，从调理开始。`;
      return detail.value?.secondaryDescription || detail.value?.primaryDescription || "根据当前状态，为您匹配适合的调理方向。";
    });

    function solutionTags(solution) {
      const tags = solution.tags?.length ? solution.tags : [`${solution.days}天`];
      return tags.filter(Boolean).slice(0, 3);
    }

    function solutionBadge(solution, index) {
      if (solution.tags?.length) return solution.tags[0];
      return index === 0 ? "推荐方案" : "匹配方案";
    }

    function symptomIconClass(index, group) {
      const tones = group === "common"
        ? ["fire", "moon", "face", "mouth"]
        : ["leaf", "stomach", "sleep", "spark"];
      return tones[index % tones.length];
    }

    function startPlan() {
      props.ctx.startOnlineChatFromSearch?.(detail.value);
    }

    function openTeaProduct(solution) {
      const productId = solution?.productId || solution?.ProductId || "";
      const solutionId = solution?.id || solution?.Id || "";
      if (!productId || !solutionId) return;
      props.ctx.navigate?.(`/tea-products/${productId}?solutionId=${solutionId}`);
    }

    return {
      ...props.ctx,
      bannerDescription,
      bannerHeadline,
      bannerPlanTitle,
      bannerTitle,
      commonSymptoms,
      detail,
      extraSymptoms,
      openTeaProduct,
      solutionBadge,
      solutionTags,
      solutions,
      selectedDays,
      showcaseSymptoms,
      startPlan,
      symptomIconClass
    };
  }
};
</script>

<template>
<div class="phone-shell search-result-redesign-shell">
  <template v-if="detail">
    <section class="plan-banner-card">
      <div class="plan-banner-copy">
        <h1>{{ bannerHeadline }}</h1>
      </div>
      <div class="plan-banner-visual" aria-hidden="true">
        <img v-if="detail.secondaryLogoImageUrl" :src="detail.secondaryLogoImageUrl" :alt="bannerTitle" />
        <template v-else>
          <span class="plan-organ-symbol">{{ detail.primaryCategoryName?.slice(0, 1) || "养" }}</span>
          <strong>{{ detail.primaryCategoryName?.replace('调理', '').slice(0, 1) || "养" }}</strong>
        </template>
      </div>
    </section>

    <section class="plan-symptom-panel">
      <div v-if="commonSymptoms.length" class="plan-symptom-group">
        <strong>常见症状</strong>
        <div>
          <span v-for="symptom in commonSymptoms" :key="`common-${symptom.id || symptom.name}`">{{ symptom.name }}</span>
        </div>
      </div>
      <div v-if="extraSymptoms.length" class="plan-symptom-group extra">
        <strong>附加症状</strong>
        <div>
          <span v-for="symptom in extraSymptoms" :key="`extra-${symptom.id || symptom.name}`">{{ symptom.name }}</span>
        </div>
      </div>
    </section>

    <section class="plan-product-section">
      <div class="plan-section-head">
        <div>
          <h2>为你推荐</h2>
          <p>按{{ bannerTitle }}常见程度配置</p>
        </div>
        <button type="button" @click="startPlan">全部方案 ›</button>
      </div>

      <div v-if="searchDetailProductsLoading" class="empty-box section-empty">正在匹配茶饮方案...</div>
      <div v-else-if="solutions.length" class="plan-product-list">
        <article v-for="(solution, index) in solutions" :key="solution.id" class="plan-product-card">
          <div class="plan-product-image">
            <img v-if="solution.imageUrl" :src="solution.imageUrl" :alt="solution.name" />
            <span v-else>{{ solution.name?.slice(0, 1) || "茶" }}</span>
          </div>
          <div class="plan-product-copy">
            <div class="plan-product-title">
              <h3>{{ solution.name }}</h3>
              <em>{{ solutionBadge(solution, index) }}</em>
            </div>
            <p>{{ solution.description || `${bannerTitle}定制茶饮方案` }}</p>
            <div class="plan-product-tags">
              <span v-for="tag in solutionTags(solution)" :key="tag">{{ tag }}</span>
              <span>{{ solution.days }}天</span>
            </div>
            <div class="plan-product-bottom">
              <strong>{{ formatCurrency(solution.price) }}</strong>
              <button type="button" @click="openTeaProduct(solution)">立即购买</button>
            </div>
          </div>
        </article>
      </div>
      <div v-else class="empty-box section-empty">暂无匹配茶饮方案，可先发起在线咨询。</div>
    </section>

    <section class="plan-service-strip">
      <div><span>盾</span><strong>正品保证</strong><em>药食同源</em></div>
      <div><span>叶</span><strong>天然草本</strong><em>温和调理</em></div>
      <div><span>车</span><strong>快速发货</strong><em>及时配送</em></div>
      <div><span>服</span><strong>专业服务</strong><em>一对一指导</em></div>
    </section>
  </template>

  <section v-else class="record-page-card">
    <div class="empty-box section-empty">未找到该调理方向，建议返回搜索重新查看。</div>
  </section>
</div>
</template>
