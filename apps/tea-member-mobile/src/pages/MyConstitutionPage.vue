<script>
import { computed, onMounted, ref, watch } from "vue";

const constitutionOrder = ["PH", "QX", "YX", "YIN", "TS", "SR", "XY", "QY", "TB"];

function unwrap(source) {
  return source && typeof source === "object" && "value" in source ? source.value : source;
}

function normalizeScoreMap(map) {
  const source = map || {};
  return constitutionOrder.reduce((result, code) => {
    result[code] = Number(source[code] ?? 0);
    return result;
  }, {});
}

function formatDate(value) {
  const date = new Date(value);
  if (!Number.isFinite(date.getTime())) return "--";
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

export default {
  name: "MyConstitutionPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const loading = ref(false);
    const detailLoading = ref(false);
    const currentSummary = ref(null);
    const records = ref([]);
    const totalCount = ref(0);
    const detail = ref(null);

    const currentPath = computed(() => unwrap(props.ctx.currentPath) || "");
    const detailId = computed(() => {
      const prefix = "/my-constitution/";
      return currentPath.value.startsWith(prefix) ? decodeURIComponent(currentPath.value.slice(prefix.length)) : "";
    });
    const isDetail = computed(() => Boolean(detailId.value));
    const hasRecords = computed(() => records.value.length > 0 || Boolean(currentSummary.value));
    const latest = computed(() => currentSummary.value || records.value[0] || null);
    const resultTexts = computed(() => detail.value?.resultTexts || {});
    const mainText = computed(() => {
      const main = detail.value?.mainConstitution || {};
      return main.resultText || resultTexts.value[main.code] || resultTexts.value.PH || {};
    });
    const scoreRows = computed(() => {
      const map = normalizeScoreMap(detail.value?.totalScoreMap);
      return constitutionOrder.map((code) => {
        const text = resultTexts.value[code] || {};
        return {
          code,
          name: text.name || code,
          score: map[code],
          percent: Math.min(100, Math.round((map[code] / 18) * 100))
        };
      }).sort((a, b) => b.score - a.score);
    });

    function tagItems(record) {
      const mixed = record?.mixedConstitutions || [];
      const tendency = record?.tendencyConstitutions || [];
      return [...mixed, ...tendency].slice(0, 3);
    }

    async function loadSummary() {
      loading.value = true;
      try {
        const history = await props.ctx.api("/api/constitution-test/records");
        currentSummary.value = history?.items?.[0] || null;
        records.value = history?.items || [];
        totalCount.value = Number(history?.totalCount ?? records.value.length);
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "体质记录加载失败");
      } finally {
        loading.value = false;
      }
    }

    async function loadDetail(id) {
      if (!id) {
        detail.value = null;
        return;
      }
      detailLoading.value = true;
      try {
        detail.value = await props.ctx.api(`/api/constitution-test/records/${encodeURIComponent(id)}`);
      } catch (error) {
        props.ctx.setFeedback?.(error.message || "体质详情加载失败");
        props.ctx.navigate?.("/my-constitution");
      } finally {
        detailLoading.value = false;
      }
    }

    function startTest() {
      props.ctx.navigate?.("/constitution-test");
    }

    function openRecord(record) {
      if (record?.id) {
        props.ctx.navigate?.(`/my-constitution/${record.id}`);
      }
    }

    function goBack() {
      if (isDetail.value) {
        props.ctx.navigate?.("/my-constitution");
        return;
      }
      props.ctx.navigate?.("/profile");
    }

    onMounted(async () => {
      await loadSummary();
      await loadDetail(detailId.value);
    });

    watch(detailId, (id) => {
      loadDetail(id);
    });

    return {
      detail,
      detailLoading,
      formatDate,
      goBack,
      hasRecords,
      isDetail,
      latest,
      loading,
      mainText,
      openRecord,
      records,
      scoreRows,
      startTest,
      tagItems,
      totalCount
    };
  }
};
</script>

<template>
<div class="my-constitution-shell">
  <header class="my-constitution-topbar">
    <button type="button" aria-label="返回" @click="goBack">‹</button>
    <strong>{{ isDetail ? "体质详情" : "我的体质" }}</strong>
    <i></i>
  </header>

  <main v-if="!isDetail" class="my-constitution-main">
    <section v-if="loading" class="my-constitution-empty">体质档案加载中...</section>

    <template v-else-if="hasRecords">
      <section class="my-current-card">
        <span>当前体质</span>
        <h1>{{ latest.mainConstitutionName }}</h1>
        <p>{{ latest.mainOneSentence }}</p>
        <div class="my-current-tags">
          <b>{{ latest.confidenceLevel }}可信度</b>
          <em v-for="item in tagItems(latest)" :key="item.code">{{ item.name }}</em>
        </div>
        <small v-if="latest.repeatedWithin30Days">
          体质变化通常需要一段时间观察，建议结合近一个月作息、饮食和调理情况参考。
        </small>
        <footer>
          <span>最近检测：{{ formatDate(latest.createdAt) }}</span>
          <button type="button" @click="openRecord(latest)">查看详情</button>
        </footer>
      </section>

      <section class="my-history-card">
        <div class="my-section-head">
          <h2>检测历史</h2>
          <span>共 {{ totalCount }} 次</span>
        </div>
        <div class="my-history-list">
          <button
            v-for="record in records"
            :key="record.id"
            type="button"
            @click="openRecord(record)"
          >
            <span class="my-history-mark">{{ record.mainConstitutionName?.slice(0, 1) || "体" }}</span>
            <span class="my-history-copy">
              <strong>{{ record.mainConstitutionName }}</strong>
              <small>{{ formatDate(record.createdAt) }} · {{ record.confidenceLevel }}</small>
              <em v-if="tagItems(record).length">
                {{ tagItems(record).map((item) => item.name).join(" / ") }}
              </em>
            </span>
            <i>›</i>
          </button>
        </div>
      </section>
    </template>

    <section v-else class="my-constitution-empty">
      <div aria-hidden="true"></div>
      <h1>还没有体质档案</h1>
      <p>完成一次 9 种体质检测后，这里会展示你的当前体质和每次历史结果。</p>
      <button type="button" @click="startTest">开始检测</button>
    </section>
  </main>

  <main v-else class="my-constitution-main detail">
    <section v-if="detailLoading" class="my-constitution-empty">体质详情加载中...</section>

    <template v-else-if="detail">
      <section class="ct-result-hero my-detail-hero">
        <p>你的主体质</p>
        <h1>{{ detail.mainConstitution?.name }}</h1>
        <span>{{ mainText.oneSentence }}</span>
        <div>
          <b v-for="item in mainText.keywords || []" :key="item">{{ item }}</b>
        </div>
      </section>

      <section v-if="detail.repeatedWithin30Days" class="ct-repeat-tip">
        体质变化通常需要一段时间观察，建议结合近一个月作息、饮食和调理情况参考。
      </section>

      <section class="ct-result-card compact">
        <h2>综合判断</h2>
        <div class="ct-tags-line">
          <span v-if="detail.mixedConstitutions?.length">兼夹体质</span>
          <b v-for="item in detail.mixedConstitutions" :key="item.code">{{ item.name }}</b>
          <span v-if="detail.tendencyConstitutions?.length">倾向体质</span>
          <b v-for="item in detail.tendencyConstitutions" :key="item.code">{{ item.name }}</b>
          <em>{{ detail.confidenceLevel }} · {{ detail.confidenceText }}</em>
        </div>
      </section>

      <section class="ct-result-card">
        <h2>9种体质得分</h2>
        <div class="ct-score-list">
          <article v-for="row in scoreRows" :key="row.code">
            <label>{{ row.name }}</label>
            <div><span :style="{ width: `${row.percent}%` }"></span></div>
            <em>{{ row.score }}</em>
          </article>
        </div>
      </section>

      <section class="ct-result-card">
        <h2>形成原因</h2>
        <p>{{ (mainText.possibleReasons || []).join("、") }}</p>
      </section>

      <section class="ct-result-card">
        <h2>调理方向</h2>
        <p>{{ mainText.adjustDirection }}</p>
      </section>

      <section class="ct-result-card">
        <h2>饮食建议</h2>
        <p>{{ mainText.dietAdvice }}</p>
      </section>

      <p class="ct-disclaimer">{{ detail.disclaimer }}</p>

      <button class="my-retest-button" type="button" @click="startTest">重新检测</button>
    </template>
  </main>
</div>
</template>

<style scoped>
.my-constitution-shell {
  min-height: 100vh;
  background:
    radial-gradient(circle at 50% 0, rgba(255, 238, 207, 0.92), transparent 36%),
    linear-gradient(180deg, #fff9ee 0%, #fffdfa 44%, #fff4e4 100%);
  color: #2f2118;
}

.my-constitution-topbar {
  position: sticky;
  top: 0;
  z-index: 20;
  display: grid;
  grid-template-columns: 42px 1fr 42px;
  align-items: center;
  min-height: 50px;
  padding: env(safe-area-inset-top, 0) 14px 0;
  background: rgba(255, 249, 238, 0.88);
  backdrop-filter: blur(14px);
}

.my-constitution-topbar button {
  width: 36px;
  height: 36px;
  border: 0;
  border-radius: 50%;
  background: rgba(255, 255, 255, 0.72);
  color: #8c4517;
  font-size: 30px;
  line-height: 1;
}

.my-constitution-topbar strong {
  text-align: center;
  font-size: 17px;
  font-weight: 950;
}

.my-constitution-main {
  display: grid;
  gap: 12px;
  width: min(100%, var(--member-page-max-width));
  margin: 0 auto;
  padding: 14px 14px calc(88px + env(safe-area-inset-bottom, 0));
}

.my-current-card {
  position: relative;
  display: grid;
  gap: 10px;
  overflow: hidden;
  padding: 20px 18px 16px;
  border-radius: 18px;
  background: linear-gradient(135deg, #ff9229 0%, #ef5f16 58%, #db4710 100%);
  color: #fff;
  box-shadow: 0 18px 36px rgba(222, 88, 16, 0.24);
}

.my-current-card::after {
  content: "";
  position: absolute;
  right: -26px;
  top: -22px;
  width: 126px;
  height: 126px;
  border-radius: 50%;
  background: rgba(255, 255, 255, 0.16);
}

.my-current-card > * {
  position: relative;
  z-index: 1;
}

.my-current-card span {
  font-size: 13px;
  font-weight: 900;
}

.my-current-card h1 {
  margin: 0;
  font-size: 34px;
  font-weight: 950;
  letter-spacing: 0;
}

.my-current-card p {
  max-width: 290px;
  margin: 0;
  font-size: 14px;
  font-weight: 820;
  line-height: 1.55;
}

.my-current-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 7px;
}

.my-current-tags b,
.my-current-tags em {
  display: inline-flex;
  align-items: center;
  min-height: 28px;
  padding: 0 10px;
  border-radius: 999px;
  background: rgba(255, 255, 255, 0.9);
  color: #c14d10;
  font-size: 12px;
  font-style: normal;
  font-weight: 950;
}

.my-current-card small {
  border-radius: 10px;
  background: rgba(255, 255, 255, 0.14);
  padding: 9px 10px;
  font-size: 12px;
  font-weight: 800;
  line-height: 1.5;
}

.my-current-card footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding-top: 4px;
}

.my-current-card footer button,
.my-constitution-empty button,
.my-retest-button {
  border: 0;
  border-radius: 12px;
  background: #fff;
  color: #db5311;
  font-size: 14px;
  font-weight: 950;
}

.my-current-card footer button {
  min-height: 36px;
  padding: 0 14px;
}

.my-history-card,
.my-constitution-empty {
  border: 1px solid rgba(231, 191, 145, 0.55);
  border-radius: 16px;
  background: rgba(255, 253, 248, 0.94);
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.08);
}

.my-history-card {
  display: grid;
  gap: 8px;
  padding: 15px;
}

.my-section-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.my-section-head h2 {
  margin: 0;
  font-size: 18px;
  font-weight: 950;
}

.my-section-head span {
  color: #9d7257;
  font-size: 12px;
  font-weight: 850;
}

.my-history-list {
  display: grid;
  gap: 8px;
}

.my-history-list button {
  display: grid;
  grid-template-columns: 44px minmax(0, 1fr) 18px;
  align-items: center;
  gap: 10px;
  min-height: 72px;
  border: 1px solid rgba(237, 202, 162, 0.62);
  border-radius: 12px;
  background: linear-gradient(180deg, #fffdf8, #fff8ed);
  text-align: left;
}

.my-history-mark {
  display: grid;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: 12px;
  background: #fff0dc;
  color: #e85b13;
  font-weight: 950;
}

.my-history-copy {
  display: grid;
  gap: 3px;
  min-width: 0;
}

.my-history-copy strong {
  font-size: 15px;
  font-weight: 950;
}

.my-history-copy small,
.my-history-copy em {
  overflow: hidden;
  color: #8f6c55;
  font-size: 12px;
  font-style: normal;
  font-weight: 800;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.my-history-list i {
  color: #d95a14;
  font-size: 22px;
  font-style: normal;
}

.my-constitution-empty {
  display: grid;
  justify-items: center;
  gap: 12px;
  padding: 34px 22px;
  text-align: center;
}

.my-constitution-empty div {
  width: 78px;
  height: 78px;
  border-radius: 50%;
  background:
    radial-gradient(circle at 50% 34%, #dda05d 0 10px, transparent 11px),
    radial-gradient(circle at 50% 60%, #dda05d 0 25px, transparent 26px),
    #fff0dc;
}

.my-constitution-empty h1 {
  margin: 0;
  font-size: 22px;
  font-weight: 950;
}

.my-constitution-empty p {
  margin: 0;
  color: #7b604e;
  font-size: 14px;
  font-weight: 780;
  line-height: 1.65;
}

.my-constitution-empty button,
.my-retest-button {
  min-height: 46px;
  padding: 0 22px;
  background: linear-gradient(135deg, #ff8720, #e94b0d);
  color: #fff;
  box-shadow: 0 14px 26px rgba(229, 85, 13, 0.2);
}

.my-constitution-main.detail {
  padding-bottom: calc(104px + env(safe-area-inset-bottom, 0));
}

.my-detail-hero {
  margin-top: 2px;
}

.my-retest-button {
  width: 100%;
}
</style>
