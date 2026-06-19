<script>
import { computed, ref, watch } from "vue";

export default {
  name: "VisceraDiagnosisPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const selectedSecondaryId = ref("");
    const selectedCommonIds = ref([]);
    const selectedExtraIds = ref([]);

    const primaryId = computed(() => {
      const path = props.ctx.currentPath?.value || props.ctx.currentPath || "";
      return String(path).startsWith("/viscera-diagnosis/") ? String(path).slice("/viscera-diagnosis/".length) : "";
    });

    const routeSecondaryId = computed(() => {
      const path = props.ctx.currentPath?.value || props.ctx.currentPath || "";
      if (!String(path).startsWith("/viscera-diagnosis/")) return "";
      return new URLSearchParams(window.location.search).get("secondaryId") || "";
    });

    function normalizeSymptom(item) {
      return {
        id: item.id || item.Id || item.name || item.Name || "",
        name: item.name || item.Name || "",
        remark: item.remark || item.Remark || "",
        isUniqueDiagnosis: Boolean(item.isUniqueDiagnosis ?? item.IsUniqueDiagnosis),
        active: (item.active ?? item.Active) !== false
      };
    }

    const primaryCategory = computed(() => {
      const categories = props.ctx.categories?.value || props.ctx.categories || [];
      return categories.find((item) => String(item.id || item.Id) === primaryId.value) || null;
    });

    const secondaryCategories = computed(() => {
      const children = primaryCategory.value?.children || primaryCategory.value?.Children || [];
      return children
        .filter((item) => (item.active ?? item.Active) !== false)
        .sort((left, right) => Number(left.sortOrder || left.SortOrder || 0) - Number(right.sortOrder || right.SortOrder || 0))
        .map((item) => ({
          id: item.id || item.Id || "",
          name: item.name || item.Name || "",
          description: item.description || item.Description || "",
          tongueImageUrl: item.tongueImageUrl || item.TongueImageUrl || "",
          tongueDescription: item.tongueDescription || item.TongueDescription || "",
          commonSymptoms: (item.commonSymptoms || item.CommonSymptoms || []).filter((symptom) => (symptom.active ?? symptom.Active) !== false).map(normalizeSymptom),
          extraSymptoms: (item.extraSymptoms || item.ExtraSymptoms || []).filter((symptom) => (symptom.active ?? symptom.Active) !== false).map(normalizeSymptom)
        }));
    });

    const selectedSecondary = computed(() =>
      secondaryCategories.value.find((item) => item.id === selectedSecondaryId.value) || secondaryCategories.value[0] || null
    );

    const primaryName = computed(() => String(primaryCategory.value?.name || primaryCategory.value?.Name || "脏腑").replace(/调理/g, "").trim());
    const commonSymptoms = computed(() => selectedSecondary.value?.commonSymptoms || []);
    const extraSymptoms = computed(() => selectedSecondary.value?.extraSymptoms || []);
    const totalSymptomCount = computed(() => commonSymptoms.value.length + extraSymptoms.value.length);
    const selectedCount = computed(() => selectedCommonIds.value.length + selectedExtraIds.value.length);
    const requiredMinimum = computed(() => {
      if (!commonSymptoms.value.length) return 0;
      return commonSymptoms.value.some((item) => item.isUniqueDiagnosis) ? 1 : Math.min(2, commonSymptoms.value.length);
    });
    const hasUniqueSelected = computed(() =>
      commonSymptoms.value.some((item) => item.isUniqueDiagnosis && selectedCommonIds.value.includes(item.id))
    );
    const canViewPlan = computed(() =>
      commonSymptoms.value.length ? hasUniqueSelected.value || selectedCommonIds.value.length >= requiredMinimum.value : selectedCount.value > 0
    );
    const matchPercent = computed(() => {
      if (!selectedCount.value) return 0;
      const base = hasUniqueSelected.value ? 82 : 62;
      return Math.min(96, base + selectedCommonIds.value.length * 9 + selectedExtraIds.value.length * 4);
    });

    function organClass() {
      const name = primaryName.value;
      if (name.includes("心")) return "heart";
      if (name.includes("肝")) return "liver";
      if (name.includes("脾")) return "spleen";
      if (name.includes("肺")) return "lung";
      if (name.includes("胃")) return "stomach";
      if (name.includes("肾")) return "kidney";
      if (name.includes("大肠")) return "colon";
      if (name.includes("小肠")) return "intestine";
      return "default";
    }

    function organSymbolClass() {
      const tone = organClass();
      if (tone === "heart") return "symbol-heart";
      if (tone === "liver" || tone === "colon") return "symbol-liver";
      if (tone === "lung") return "symbol-cloud";
      if (tone === "spleen") return "symbol-grain";
      if (tone === "kidney") return "symbol-drop";
      if (tone === "stomach" || tone === "intestine") return "symbol-bowl";
      return "symbol-leaf";
    }

    function resetSelections() {
      selectedCommonIds.value = [];
      selectedExtraIds.value = [];
    }

    function toggleCommon(symptom) {
      const id = symptom?.id || "";
      if (!id) return;
      selectedCommonIds.value = selectedCommonIds.value.includes(id)
        ? selectedCommonIds.value.filter((item) => item !== id)
        : [...selectedCommonIds.value, id];
    }

    function toggleExtra(symptom) {
      const id = symptom?.id || "";
      if (!id) return;
      selectedExtraIds.value = selectedExtraIds.value.includes(id)
        ? selectedExtraIds.value.filter((item) => item !== id)
        : [...selectedExtraIds.value, id];
    }

    function symptomSelected(symptom, type) {
      const id = symptom?.id || "";
      return type === "common" ? selectedCommonIds.value.includes(id) : selectedExtraIds.value.includes(id);
    }

    function viewPlan() {
      if (!selectedSecondary.value) return;
      if (!canViewPlan.value) {
        props.ctx.setFeedback?.(`请至少选择 ${requiredMinimum.value || 1} 项必选症状。`);
        return;
      }
      props.ctx.navigate(`/search-result/${selectedSecondary.value.id}`);
    }

    watch(
      () => [secondaryCategories.value, routeSecondaryId.value],
      ([items, requestedId]) => {
        if (!items.length) {
          selectedSecondaryId.value = "";
          resetSelections();
          return;
        }
        const nextId = items.some((item) => item.id === requestedId) ? requestedId : items[0].id;
        if (selectedSecondaryId.value !== nextId) {
          selectedSecondaryId.value = nextId;
          resetSelections();
        }
      },
      { immediate: true }
    );

    return {
      ...props.ctx,
      canViewPlan,
      commonSymptoms,
      extraSymptoms,
      hasUniqueSelected,
      matchPercent,
      organClass,
      organSymbolClass,
      primaryCategory,
      primaryName,
      requiredMinimum,
      resetSelections,
      secondaryCategories,
      selectedCommonIds,
      selectedCount,
      selectedExtraIds,
      selectedSecondary,
      selectedSecondaryId,
      symptomSelected,
      toggleCommon,
      toggleExtra,
      totalSymptomCount,
      viewPlan
    };
  }
};
</script>

<template>
<div class="phone-shell viscera-judge-shell">
  <header class="viscera-judge-top">
    <button type="button" class="viscera-back-button" @click="navigate('/')">‹</button>
    <h1>{{ primaryName }} · 症状判断</h1>
    <button type="button" class="viscera-history-button" @click="navigate('/records')">历史记录</button>
  </header>

  <template v-if="primaryCategory && selectedSecondary">
    <section :class="['viscera-judge-hero', `tone-${organClass()}`]">
      <div>
        <h2>{{ selectedSecondary.name }}</h2>
        <em>{{ selectedSecondary.description || selectedSecondary.tongueDescription || "根据症状选择，初步判断调理方向。" }}</em>
      </div>
      <img v-if="selectedSecondary.tongueImageUrl" :src="selectedSecondary.tongueImageUrl" :alt="`${selectedSecondary.name}参考图`" />
      <span v-else class="viscera-hero-symbol" aria-hidden="true">
        <span class="home-symbol" :class="organSymbolClass()"></span>
      </span>
    </section>

    <section class="viscera-judge-tip">
      <span aria-hidden="true">?</span>
      <p>请选择符合的症状，至少选择 {{ requiredMinimum || 1 }} 项必选症状，即可初步判断为“{{ selectedSecondary.name }}”</p>
      <strong>已选 {{ selectedCount }}/{{ totalSymptomCount }}</strong>
    </section>

    <section class="viscera-symptom-section">
      <h3>必选症状 <span>（至少选择 {{ requiredMinimum || 1 }} 项）</span></h3>
      <div class="viscera-common-list">
        <button
          v-for="symptom in commonSymptoms"
          :key="symptom.id"
          type="button"
          :class="{ active: symptomSelected(symptom, 'common') }"
          @click="toggleCommon(symptom)"
        >
          <span class="symptom-round-icon" aria-hidden="true"></span>
          <span>
            <strong>{{ symptom.name }}</strong>
            <em>{{ symptom.remark || "点击选择符合当前状态的表现" }}</em>
          </span>
          <i>{{ symptomSelected(symptom, 'common') ? "✓" : "" }}</i>
        </button>
        <div v-if="!commonSymptoms.length" class="empty-box section-empty">当前分类暂无必选症状配置。</div>
      </div>
    </section>

    <section class="viscera-symptom-section">
      <h3>相关症状 <span>（可多选）</span></h3>
      <div class="viscera-extra-grid">
        <button
          v-for="symptom in extraSymptoms"
          :key="symptom.id"
          type="button"
          :class="{ active: symptomSelected(symptom, 'extra') }"
          @click="toggleExtra(symptom)"
        >
          <span class="symptom-round-icon" aria-hidden="true"></span>
          <span>
            <strong>{{ symptom.name }}</strong>
            <em>{{ symptom.remark || "可作为辅助判断信息" }}</em>
          </span>
          <i>{{ symptomSelected(symptom, 'extra') ? "✓" : "" }}</i>
        </button>
        <div v-if="!extraSymptoms.length" class="empty-box section-empty">当前分类暂无相关症状配置。</div>
      </div>
    </section>

    <section class="viscera-result-card">
      <span class="viscera-result-icon" aria-hidden="true">
        <span class="home-symbol" :class="organSymbolClass()"></span>
      </span>
      <div>
        <small>初步判断结果</small>
        <strong>{{ canViewPlan ? selectedSecondary.name : "待选择症状" }}</strong>
        <em>{{ canViewPlan ? `匹配度：${matchPercent}%` : "请选择上方症状后查看结果" }}</em>
      </div>
      <button type="button" @click="resetSelections">重新选择</button>
    </section>

    <button type="button" class="viscera-plan-button" :disabled="!canViewPlan" @click="viewPlan">
      查看调理方案 <span>→</span>
    </button>
    <p class="viscera-disclaimer">本次判断仅供参考，不作为诊断依据</p>
  </template>

  <section v-else class="record-page-card">
    <div class="empty-box section-empty">暂无该脏腑分类数据，请返回首页重新选择。</div>
  </section>
</div>
</template>
