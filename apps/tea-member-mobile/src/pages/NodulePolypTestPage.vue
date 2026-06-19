<script>
import { computed, ref, unref, watch } from "vue";

function normalizeBundle(result) {
  const secondary = result.secondaryCategory || result.SecondaryCategory || {};
  const plans = (result.plans || result.Plans || []).map((item) => ({
    id: item.id || item.Id || "",
    constitutionName: item.constitutionName || item.ConstitutionName || "",
    constitutionNickName: item.constitutionNickName || item.ConstitutionNickName || "",
    constitutionPatternName: item.constitutionPatternName || item.ConstitutionPatternName || "",
    mainFeatures: item.mainFeatures || item.MainFeatures || "",
    teaTherapyPrinciple: item.teaTherapyPrinciple || item.TeaTherapyPrinciple || "",
    teaTreatmentSolutionId: item.teaTreatmentSolutionId || item.TeaTreatmentSolutionId || ""
  }));

  return {
    secondaryCategory: {
      id: secondary.id || secondary.Id || "",
      name: secondary.name || secondary.Name || "结节息肉"
    },
    plans
  };
}

function featureTitle(text) {
  return String(text || "").split(/[，、,]/).slice(0, 2).join("、") || "体质表现";
}

function featureHint(text) {
  const parts = String(text || "").split(/[，、,]/).map((item) => item.trim()).filter(Boolean);
  return parts.slice(2).join("、") || parts[0] || "根据日常表现判断调理方向";
}

export default {
  name: "NodulePolypTestPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const bundle = ref(null);
    const loading = ref(false);
    const selectedPlanId = ref("");

    const secondaryId = computed(() => {
      const path = unref(props.ctx.currentPath) || window.location.pathname;
      return String(path).split("/").filter(Boolean)[1] || "";
    });

    const secondary = computed(() => bundle.value?.secondaryCategory || { id: secondaryId.value, name: "结节息肉" });
    const plans = computed(() => bundle.value?.plans || []);
    const selectedPlan = computed(() => plans.value.find((item) => item.id === selectedPlanId.value) || null);

    async function load() {
      if (!secondaryId.value) return;
      loading.value = true;
      try {
        const result = await props.ctx.api(`/api/member/nodule-polyp/${encodeURIComponent(secondaryId.value)}/constitution-plans`);
        bundle.value = normalizeBundle(result);
        if (!selectedPlanId.value && bundle.value.plans[0]) {
          selectedPlanId.value = bundle.value.plans[0].id;
        }
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "体质选项加载失败，请稍后重试");
      } finally {
        loading.value = false;
      }
    }

    function goBack() {
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}`);
    }

    function nextStep() {
      if (!selectedPlan.value) {
        props.ctx.setFeedback?.("请先选择一条最符合你的表现");
        return;
      }
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}/result?planId=${encodeURIComponent(selectedPlan.value.id)}`);
    }

    watch(secondaryId, () => {
      selectedPlanId.value = "";
      void load();
    }, { immediate: true });

    return {
      loading,
      featureHint,
      featureTitle,
      goBack,
      nextStep,
      plans,
      secondary,
      selectedPlanId
    };
  }
};
</script>

<template>
<div class="phone-shell np-test-page">
  <header class="np-simple-top">
    <button type="button" aria-label="返回" @click="goBack">‹</button>
    <strong>体质测试</strong>
    <span></span>
  </header>

  <div class="np-progress">
    <span></span>
  </div>

  <section class="np-question-head">
    <h1>你平时的身体状态更接近哪一种？</h1>
    <p>请选择最符合你最近状态的一项，用于判断{{ secondary.name }}调理类型</p>
  </section>

  <section v-if="loading" class="np-test-empty">体质选项加载中...</section>
  <section v-else-if="plans.length" class="np-option-list">
    <button
      v-for="(plan, index) in plans"
      :key="plan.id"
      type="button"
      class="np-option-card"
      :class="[{ active: selectedPlanId === plan.id }, `tone-${index % 4}`]"
      @click="selectedPlanId = plan.id"
    >
      <span class="np-option-face"></span>
      <span class="np-option-copy">
        <strong>{{ featureTitle(plan.mainFeatures) }}</strong>
        <em>{{ featureHint(plan.mainFeatures) }}</em>
      </span>
      <i></i>
    </button>
  </section>
  <section v-else class="np-test-empty">当前类型暂无体质判断选项。</section>

  <button class="np-test-next" type="button" :disabled="loading || !plans.length" @click="nextStep">下一步</button>
</div>
</template>
