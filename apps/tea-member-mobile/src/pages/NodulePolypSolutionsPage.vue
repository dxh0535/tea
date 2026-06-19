<script>
import { computed, ref, unref, watch } from "vue";

function normalizeSolution(item) {
  const tags = item.tags || item.Tags || [];
  const days = Number(item.days || item.Days || 0);
  const price = Number(item.price || item.Price || 0);
  const productPrice = Number(item.productPrice || item.ProductPrice || 0);
  const originalPrice = productPrice > 0 && days > 0
    ? Number((productPrice * days).toFixed(2))
    : 0;

  return {
    id: item.id || item.Id || "",
    secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId || "",
    productId: item.productId || item.ProductId || "",
    imageUrl: item.imageUrl || item.ImageUrl || "",
    name: item.name || item.Name || "调理方案",
    description: item.description || item.Description || "",
    days,
    price,
    tags: Array.isArray(tags) ? tags.filter(Boolean) : [],
    sortOrder: Number(item.sortOrder || item.SortOrder || 0),
    productName: item.productName || item.ProductName || "",
    productPrice,
    originalPrice
  };
}

function normalizeCategoryBundle(result) {
  const secondary = result.secondaryCategory || result.SecondaryCategory || {};
  return {
    id: secondary.id || secondary.Id || "",
    name: secondary.name || secondary.Name || "结节息肉",
    plans: (result.plans || result.Plans || []).map((item) => ({
      id: item.id || item.Id || "",
      constitutionPatternName: item.constitutionPatternName || item.ConstitutionPatternName || "",
      teaTherapyPrinciple: item.teaTherapyPrinciple || item.TeaTherapyPrinciple || ""
    }))
  };
}

export default {
  name: "NodulePolypSolutionsPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const loading = ref(false);
    const solutions = ref([]);
    const selectedSolutionId = ref("");
    const categoryBundle = ref({ id: "", name: "结节息肉", plans: [] });

    const secondaryId = computed(() => {
      const path = unref(props.ctx.currentPath) || window.location.pathname;
      return String(path).split("/").filter(Boolean)[1] || "";
    });
    const planId = computed(() => new URLSearchParams(window.location.search).get("planId") || "");
    const selectedPattern = computed(() =>
      categoryBundle.value.plans.find((item) => item.id === planId.value)?.constitutionPatternName || "");

    const orderedSolutions = computed(() =>
      [...solutions.value].sort((left, right) => left.sortOrder - right.sortOrder || left.days - right.days));
    const selectedSolution = computed(() =>
      orderedSolutions.value.find((item) => item.id === selectedSolutionId.value) ||
      orderedSolutions.value[1] ||
      orderedSolutions.value[0] ||
      null);

    function featureLines(solution, index) {
      const base = solution.description
        ? solution.description.split(/[，、,]/).map((item) => item.trim()).filter(Boolean)
        : [];
      const fallback = index === 0
        ? ["统一调理方案", `${solution.days || 7}天柔化方案`, "基础调理服务"]
        : index === 1
          ? ["分体质调理方案", "专属温服茶饮", "专家健康服务"]
          : ["专家辨别细节", "一人一方定制", "全程调理跟踪"];
      return (base.length ? base : fallback).slice(0, 3);
    }

    function originalPrice(solution) {
      if (solution.originalPrice > solution.price) return solution.originalPrice;
      if (solution.price > 0) return Math.round(solution.price * 1.35);
      return solution.originalPrice || 0;
    }

    function priceLabel(value) {
      const price = Number(value || 0);
      return `¥ ${Number.isInteger(price) ? price : price.toFixed(2)}`;
    }

    function goBack() {
      const suffix = planId.value ? `?planId=${encodeURIComponent(planId.value)}` : "";
      props.ctx.navigate?.(`/nodule-polyp/${secondaryId.value}/result${suffix}`);
    }

    function chooseSolution(solution) {
      if (!solution?.productId || !solution?.id) {
        props.ctx.setFeedback?.("当前方案暂未绑定产品，请联系顾问。");
        return;
      }
      selectedSolutionId.value = solution.id;
    }

    function goPay() {
      const solution = selectedSolution.value;
      if (!solution?.productId || !solution?.id) {
        props.ctx.setFeedback?.("请先选择一个调理方案。");
        return;
      }
      props.ctx.navigate?.(`/tea-product-checkout/${solution.productId}?solutionId=${solution.id}`);
    }

    async function load() {
      if (!secondaryId.value) return;
      loading.value = true;
      try {
        const [solutionResult, categoryResult] = await Promise.all([
          props.ctx.api(`/api/member/tea-solutions?secondaryCategoryId=${encodeURIComponent(secondaryId.value)}`),
          props.ctx.api(`/api/member/nodule-polyp/${encodeURIComponent(secondaryId.value)}/constitution-plans`)
        ]);
        solutions.value = (solutionResult.solutions || solutionResult.Solutions || []).map(normalizeSolution);
        categoryBundle.value = normalizeCategoryBundle(categoryResult);
        selectedSolutionId.value = orderedSolutions.value[1]?.id || orderedSolutions.value[0]?.id || "";
      } catch (error) {
        solutions.value = [];
        selectedSolutionId.value = "";
        props.ctx.setFeedback?.(error.message || "调理方案加载失败，请稍后重试");
      } finally {
        loading.value = false;
      }
    }

    watch(secondaryId, load, { immediate: true });

    return {
      categoryBundle,
      chooseSolution,
      featureLines,
      goPay,
      goBack,
      loading,
      orderedSolutions,
      originalPrice,
      priceLabel,
      selectedSolution,
      selectedSolutionId,
      selectedPattern
    };
  }
};
</script>

<template>
<div class="phone-shell np-solutions-page">
  <header class="np-simple-top np-solutions-top">
    <button type="button" aria-label="返回" @click="goBack">‹</button>
    <div>
      <strong>请选择适合你的调理方案</strong>
      <span>{{ selectedPattern ? `${categoryBundle.name} · ${selectedPattern}` : "不同方案，服务与效果不同" }}</span>
    </div>
    <span></span>
  </header>

  <section v-if="loading" class="np-test-empty">调理方案加载中...</section>

  <section v-else-if="orderedSolutions.length" class="np-solution-list">
    <article
      v-for="(solution, index) in orderedSolutions"
      :key="solution.id"
      class="np-solution-card"
      :class="{ recommended: index === 1, selected: selectedSolutionId === solution.id }"
      @click="chooseSolution(solution)"
    >
      <div class="np-solution-copy">
        <div class="np-solution-title-row">
          <h2>{{ solution.name }}</h2>
          <span v-if="index === 1">推荐</span>
        </div>
        <p v-for="line in featureLines(solution, index)" :key="line">{{ line }}</p>
      </div>
      <div class="np-solution-action">
        <em v-if="index === 1">🔥 最多人选择</em>
        <strong>{{ priceLabel(solution.price) }} <del v-if="originalPrice(solution) > solution.price">{{ priceLabel(originalPrice(solution)) }}</del></strong>
        <button type="button" @click.stop="chooseSolution(solution)">{{ selectedSolutionId === solution.id ? "已选" : "选择" }}</button>
      </div>
    </article>
  </section>

  <section v-else class="np-test-empty">当前类型暂无可选择的调理方案。</section>

  <footer class="np-solution-service">
    <span>7天无理由退款</span>
    <i></i>
    <span>隐私保护</span>
    <i></i>
    <span>专业安全</span>
  </footer>

  <div class="np-solution-paybar">
    <div>
      <span>已选方案</span>
      <strong>{{ selectedSolution?.name || "请选择方案" }}</strong>
    </div>
    <button type="button" :disabled="loading || !selectedSolution" @click="goPay">去支付</button>
  </div>
</div>
</template>
