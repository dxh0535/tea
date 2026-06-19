<script>
import { computed, ref, unref, watch } from "vue";
import MemberBrandHeader from "../components/MemberBrandHeader.vue";

function normalizeBundle(result) {
  const secondary = result.secondaryCategory || result.SecondaryCategory || {};
  const primary = result.primaryCategory || result.PrimaryCategory || {};
  const plans = (result.plans || result.Plans || []).map((item) => ({
    id: item.id || item.Id || "",
    secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
    constitutionTypeId: item.constitutionTypeId || item.ConstitutionTypeId || "",
    constitutionCode: item.constitutionCode || item.ConstitutionCode || "",
    constitutionName: item.constitutionName || item.ConstitutionName || "",
    constitutionNickName: item.constitutionNickName || item.ConstitutionNickName || "",
    constitutionSummary: item.constitutionSummary || item.ConstitutionSummary || "",
    constitutionPatternName: item.constitutionPatternName || item.ConstitutionPatternName || "",
    mainFeatures: item.mainFeatures || item.MainFeatures || "",
    teaTherapyPrinciple: item.teaTherapyPrinciple || item.TeaTherapyPrinciple || "",
    teaTreatmentSolutionId: item.teaTreatmentSolutionId || item.TeaTreatmentSolutionId || "",
    sortOrder: Number(item.sortOrder || item.SortOrder || 0)
  }));

  return {
    primaryCategory: {
      id: primary.id || primary.Id || "",
      name: primary.name || primary.Name || ""
    },
    secondaryCategory: {
      id: secondary.id || secondary.Id || "",
      name: secondary.name || secondary.Name || "结节息肉",
      description: secondary.description || secondary.Description || "",
      logoImageUrl: secondary.logoImageUrl || secondary.LogoImageUrl || ""
    },
    plans
  };
}

export default {
  name: "NodulePolypTypePage",
  components: {
    MemberBrandHeader
  },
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

    const fallbackSecondary = computed(() => {
      const categories = props.ctx.nodulePolypCategories?.value || props.ctx.nodulePolypCategories || [];
      return categories
        .flatMap((category) => category.children || [])
        .find((item) => item.id === secondaryId.value) || null;
    });

    const secondary = computed(() =>
      bundle.value?.secondaryCategory ||
      fallbackSecondary.value ||
      { id: secondaryId.value, name: "结节息肉", description: "", logoImageUrl: "" });

    const planCount = computed(() => bundle.value?.plans?.length || 0);
    const issueName = computed(() => (secondary.value.name || "").includes("息肉") ? "息肉" : "结节");

    async function load() {
      if (!secondaryId.value) return;
      loading.value = true;
      try {
        const result = await props.ctx.api(`/api/member/nodule-polyp/${encodeURIComponent(secondaryId.value)}/constitution-plans`);
        bundle.value = normalizeBundle(result);
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "调理类型加载失败，请稍后重试");
      } finally {
        loading.value = false;
      }
    }

    function nextStep() {
      if (!secondaryId.value) return;
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}/test`);
    }

    watch(secondaryId, load, { immediate: true });

    return {
      ...props.ctx,
      loading,
      issueName,
      nextStep,
      planCount,
      secondary
    };
  }
};
</script>

<template>
<div class="phone-shell np-flow-page np-flow-landing">
  <MemberBrandHeader :ctx="ctx" :show-share="false" />

  <section class="np-flow-hero">
    <div class="np-flow-hero-copy">
      <span class="np-flow-kicker">结节调理</span>
      <h1>
        <span>{{ secondary.name }}</span>
        <span>调理</span>
      </h1>
      <p>不手术 · 不切除 · 少复发<br />科学调理，标本兼顾</p>
    </div>
    <div class="np-flow-portrait" aria-hidden="true">
      <span></span>
      <i></i>
    </div>
  </section>

  <section class="np-flow-benefit-row" aria-label="调理优势">
    <div>
      <span class="np-benefit-icon shield"></span>
      <strong>安全温和</strong>
      <em>不伤身</em>
    </div>
    <div>
      <span class="np-benefit-icon leaf"></span>
      <strong>改善体质</strong>
      <em>减少复发</em>
    </div>
    <div>
      <span class="np-benefit-icon target"></span>
      <strong>针对根源</strong>
      <em>科学调理</em>
    </div>
    <div>
      <span class="np-benefit-icon user"></span>
      <strong>个性方案</strong>
      <em>精准调理</em>
    </div>
    <div>
      <span class="np-benefit-icon chart"></span>
      <strong>调理跟踪</strong>
      <em>效果可见</em>
    </div>
  </section>

  <section class="np-helped-strip">
    <span></span>
    <strong>已帮助 <b>362,158</b> 人调理{{ issueName }}问题</strong>
  </section>

  <section class="np-flow-steps">
    <h2>系统调理，四步改善</h2>
    <div class="np-four-step-grid">
      <article>
        <span class="step-no green">1</span>
        <i class="step-art leaf"></i>
        <strong>辨体质</strong>
        <em>找根源</em>
      </article>
      <article>
        <span class="step-no yellow">2</span>
        <i class="step-art form"></i>
        <strong>定方案</strong>
        <em>个性化</em>
      </article>
      <article>
        <span class="step-no red">3</span>
        <i class="step-art cup"></i>
        <strong>调习惯</strong>
        <em>促改善</em>
      </article>
      <article>
        <span class="step-no blue">4</span>
        <i class="step-art shield"></i>
        <strong>跟进度</strong>
        <em>防复发</em>
      </article>
    </div>
  </section>

  <section class="np-trouble-card">
    <h2>你可能正在经历这些困扰</h2>
    <div>
      <span>体检查出{{ secondary.name }}</span>
      <span>怕手术 想调理改善</span>
      <span>容易复发 反复困扰</span>
      <span>不想拖着 越来越大</span>
    </div>
  </section>

  <button class="np-flow-primary" type="button" :disabled="loading" @click="nextStep">
    <strong>{{ planCount ? "10秒领取定制方案" : "下一步" }}</strong>
    <span>根据体质+{{ secondary.name }}类型，定制专属调理方案</span>
  </button>
</div>
</template>
