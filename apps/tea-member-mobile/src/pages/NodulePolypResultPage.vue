<script>
import { computed, ref, unref, watch } from "vue";

function normalizeBundle(result) {
  const secondary = result.secondaryCategory || result.SecondaryCategory || {};
  const plans = (result.plans || result.Plans || []).map((item) => ({
    id: item.id || item.Id || "",
    constitutionName: item.constitutionName || item.ConstitutionName || "",
    constitutionNickName: item.constitutionNickName || item.ConstitutionNickName || "",
    constitutionSummary: item.constitutionSummary || item.ConstitutionSummary || "",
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

function splitTags(text, limit = 3) {
  return String(text || "")
    .split(/[，、,+]/)
    .map((item) => item.trim())
    .filter(Boolean)
    .slice(0, limit);
}

export default {
  name: "NodulePolypResultPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const bundle = ref(null);
    const loading = ref(false);

    const secondaryId = computed(() => {
      const path = unref(props.ctx.currentPath) || window.location.pathname;
      return String(path).split("/").filter(Boolean)[1] || "";
    });

    const planId = computed(() => new URLSearchParams(window.location.search).get("planId") || "");
    const secondary = computed(() => bundle.value?.secondaryCategory || { id: secondaryId.value, name: "结节息肉" });
    const plans = computed(() => bundle.value?.plans || []);
    const selectedPlan = computed(() =>
      plans.value.find((item) => item.id === planId.value) ||
      plans.value[0] ||
      null);

    const featureSteps = computed(() => {
      const parts = splitTags(selectedPlan.value?.mainFeatures, 6);
      return [
        {
          title: "长期状态积累",
          text: parts.slice(0, 2).join("、") || `${secondary.value.name}体质基础`
        },
        {
          title: "痰湿气血失衡",
          text: parts.slice(2, 4).join("、") || selectedPlan.value?.constitutionPatternName || "体质偏颇"
        },
        {
          title: `形成${secondary.value.name}`,
          text: selectedPlan.value?.teaTherapyPrinciple || "需要循序调理"
        }
      ];
    });

    const topTags = computed(() => {
      const tags = [
        selectedPlan.value?.constitutionPatternName?.replace(/型$/u, ""),
        ...splitTags(selectedPlan.value?.teaTherapyPrinciple, 2)
      ].filter(Boolean);
      return tags.length ? tags : ["辨体质", "定方案", "调根源"];
    });

    async function load() {
      if (!secondaryId.value) return;
      loading.value = true;
      try {
        const result = await props.ctx.api(`/api/member/nodule-polyp/${encodeURIComponent(secondaryId.value)}/constitution-plans`);
        bundle.value = normalizeBundle(result);
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "判断结果加载失败，请稍后重试");
      } finally {
        loading.value = false;
      }
    }

    function goBack() {
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}/test`);
    }

    function startPlan() {
      const suffix = selectedPlan.value?.id ? `?planId=${encodeURIComponent(selectedPlan.value.id)}` : "";
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}/solutions${suffix}`);
    }

    watch(secondaryId, load, { immediate: true });

    return {
      featureSteps,
      goBack,
      loading,
      secondary,
      selectedPlan,
      startPlan,
      topTags
    };
  }
};
</script>

<template>
<div class="phone-shell np-result-page">
  <header class="np-simple-top">
    <button type="button" aria-label="返回" @click="goBack">‹</button>
    <strong>你的结节类型</strong>
    <span></span>
  </header>

  <section v-if="loading" class="np-test-empty">判断结果加载中...</section>
  <template v-else-if="selectedPlan">
    <section class="np-result-hero">
      <p>你的{{ secondary.name }}类型</p>
      <h1>{{ selectedPlan.constitutionPatternName }}</h1>
      <em>典型{{ selectedPlan.constitutionName || "体质" }}表现</em>
      <div>
        <span v-for="tag in topTags" :key="tag">{{ tag }}</span>
      </div>
    </section>

    <section class="np-result-card">
      <h2>形成原因</h2>
      <div class="np-cause-chain">
        <article v-for="(step, index) in featureSteps" :key="step.title">
          <strong>{{ step.title }}</strong>
          <p>{{ step.text }}</p>
          <i v-if="index < featureSteps.length - 1"></i>
        </article>
      </div>
    </section>

    <section class="np-result-card np-result-warning">
      <h2>如果不调理，可能出现</h2>
      <div>
        <span>结节增大</span>
        <span>反复困扰</span>
        <span>体质更偏</span>
      </div>
    </section>

    <section class="np-plan-summary">
      <h2>为你定制：30天散结调理计划</h2>
      <p>{{ selectedPlan.teaTherapyPrinciple }} · 体质调理</p>
    </section>

    <button class="np-flow-primary compact" type="button" @click="startPlan">
      <strong>立即开通调理方案</strong>
    </button>
  </template>
  <section v-else class="np-test-empty">暂无可展示的判断结果。</section>
</div>
</template>
