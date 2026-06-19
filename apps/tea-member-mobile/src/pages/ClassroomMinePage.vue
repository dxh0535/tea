<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../services/api";

const props = defineProps({ ctx: { type: Object, required: true } });
const loading = ref(false);
const activeTab = ref("learning");
const data = ref({ learningRecords: [], purchasedContents: [], purchasedTopics: [], favorites: [], continueLearning: null });

const tabs = [
  { key: "learning", label: "学习记录" },
  { key: "contents", label: "已购课堂" },
  { key: "topics", label: "已购专题" },
  { key: "favorites", label: "我的收藏" }
];

const currentList = computed(() => {
  if (activeTab.value === "contents") return data.value.purchasedContents || [];
  if (activeTab.value === "topics") return data.value.purchasedTopics || [];
  if (activeTab.value === "favorites") return data.value.favorites || [];
  return data.value.learningRecords || [];
});

function normalize(raw = {}) {
  return Object.fromEntries(Object.entries(raw || {}).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

async function readJson(response) {
  const text = await response.text();
  return text ? JSON.parse(text) : {};
}

async function load() {
  loading.value = true;
  try {
    const response = await fetch(apiUrl("/api/classroom/my"));
    const result = await readJson(response);
    if (!response.ok) throw new Error(result.message || result.Message || "我的课堂暂时无法加载");
    data.value = {
      learningRecords: (result.learningRecords || result.LearningRecords || []).map(normalize),
      purchasedContents: (result.purchasedContents || result.PurchasedContents || []).map(normalize),
      purchasedTopics: (result.purchasedTopics || result.PurchasedTopics || []).map(normalize),
      favorites: (result.favorites || result.Favorites || []).map(normalize),
      continueLearning: normalize(result.continueLearning || result.ContinueLearning || null)
    };
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "我的课堂暂时无法加载");
  } finally {
    loading.value = false;
  }
}

function openItem(item) {
  if (activeTab.value === "topics" || item.targetType === "topic") {
    const topicId = item.topicId || item.id;
    if (topicId) props.ctx.navigate(`/classroom/topics/${topicId}`);
    return;
  }
  const contentId = item.contentId || item.id;
  if (contentId) props.ctx.navigate(`/classroom/contents/${contentId}`);
}

function titleOf(item) {
  return item.contentTitle || item.topicTitle || item.title || "课堂内容";
}

function coverOf(item) {
  return item.coverUrl || item.contentCoverUrl || item.topicCoverUrl || "";
}

function metaOf(item) {
  if (activeTab.value === "contents") return `已购买 · ¥${Number(item.payAmount || 0).toFixed(2)}`;
  if (activeTab.value === "topics") return `已购买 · ¥${Number(item.payAmount || 0).toFixed(2)}`;
  if (activeTab.value === "favorites") return item.targetType === "topic" ? "专题收藏" : "内容收藏";
  return `${Number(item.progressPercent || 0).toFixed(0)}% · ${item.isFinished ? "已学完" : "学习中"}`;
}

onMounted(load);
</script>

<template>
  <main class="classroom-mine-page phone-shell">
    <header class="mine-top">
      <button type="button" @click="ctx.navigate('/profile')">‹</button>
      <strong>我的课堂</strong>
      <button type="button" @click="ctx.navigate('/classroom')">课堂</button>
    </header>

    <section v-if="data.continueLearning?.contentId" class="continue-card" @click="openItem(data.continueLearning)">
      <span>继续学习</span>
      <h1>{{ data.continueLearning.contentTitle }}</h1>
      <p>{{ Number(data.continueLearning.progressPercent || 0).toFixed(0) }}% · {{ data.continueLearning.topicTitle || "养生课堂" }}</p>
    </section>

    <nav class="mine-tabs">
      <button v-for="tab in tabs" :key="tab.key" type="button" :class="{ active: activeTab === tab.key }" @click="activeTab = tab.key">
        {{ tab.label }}
      </button>
    </nav>

    <div v-if="loading" class="classroom-empty">正在加载...</div>
    <section v-else class="mine-list">
      <article v-for="item in currentList" :key="item.id || item.orderId" @click="openItem(item)">
        <img v-if="coverOf(item)" :src="coverOf(item)" :alt="titleOf(item)" />
        <span v-else>课</span>
        <div>
          <strong>{{ titleOf(item) }}</strong>
          <p>{{ metaOf(item) }}</p>
        </div>
        <em>›</em>
      </article>
      <div v-if="!currentList.length" class="classroom-empty">暂无记录</div>
    </section>
  </main>
</template>

<style scoped>
.classroom-mine-page {
  position: relative;
  isolation: isolate;
  align-content: start;
  align-items: start;
  min-height: 100vh;
  width: var(--member-shell-width);
  max-width: var(--member-page-max-width);
  margin: 0 auto;
  padding: 0 12px calc(var(--member-bottom-space) + 24px);
  background:
    radial-gradient(circle at 84px 88px, rgba(255, 206, 174, 0.42), transparent 150px),
    radial-gradient(circle at calc(50% + 160px) 54px, rgba(255, 158, 101, 0.34), transparent 172px),
    linear-gradient(180deg, #fff4ed 0%, #f7f9fb 30%, #f3f6f8 100%);
  color: #171412;
}

.classroom-mine-page::before {
  content: "";
  position: fixed;
  inset: 0;
  z-index: -1;
  pointer-events: none;
  background:
    radial-gradient(circle at 50% 0, rgba(255, 255, 255, 0.82), transparent 230px),
    linear-gradient(180deg, rgba(255, 255, 255, 0.44), rgba(255, 255, 255, 0));
}

:global(body:has(.classroom-mine-page)),
:global(#app:has(.classroom-mine-page)),
:global(.mobile-page:has(.classroom-mine-page)) {
  background:
    radial-gradient(circle at 84px 88px, rgba(255, 206, 174, 0.42), transparent 150px),
    radial-gradient(circle at calc(50% + 160px) 54px, rgba(255, 158, 101, 0.34), transparent 172px),
    linear-gradient(180deg, #fff4ed 0%, #f7f9fb 30%, #f3f6f8 100%);
}

:global(.mobile-page:has(.classroom-mine-page) .floating-online-chat) {
  display: none;
}

.mine-top {
  position: sticky;
  top: 0;
  z-index: 20;
  display: grid;
  grid-template-columns: 44px minmax(0, 1fr) 58px;
  align-items: center;
  align-self: start;
  width: calc(100% + 24px);
  height: 58px;
  min-height: 58px;
  margin: 0 -12px 12px;
  padding: 0 14px;
  border-bottom: 1px solid rgba(255, 222, 200, 0.56);
  background: rgba(255, 246, 239, 0.78);
  backdrop-filter: blur(12px);
  box-shadow: 0 12px 28px rgba(172, 100, 46, 0.06);
}

.mine-top button {
  min-width: 38px;
  height: 38px;
  padding: 0 10px;
  border: 1px solid rgba(240, 207, 181, 0.56);
  border-radius: 50%;
  background: rgba(255, 255, 255, 0.82);
  color: #15110f;
  font: inherit;
  font-weight: 900;
  box-shadow: 0 8px 20px rgba(140, 86, 44, 0.08);
}

.mine-top button:first-child {
  width: 38px;
  padding: 0;
  font-size: 30px;
  line-height: 1;
}

.mine-top button:last-child {
  justify-self: end;
  min-width: 54px;
  border-radius: 12px;
  background: #fff7ef;
  color: #a4531f;
  font-size: 12px;
}

.mine-top strong {
  color: #171412;
  font-size: 19px;
  font-weight: 900;
  text-align: center;
}

.continue-card {
  position: relative;
  overflow: hidden;
  display: grid;
  gap: 8px;
  margin: 0 0 12px;
  padding: 17px 16px;
  border: 1px solid rgba(231, 191, 145, 0.5);
  border-radius: 14px;
  background:
    radial-gradient(circle at right center, rgba(255, 188, 126, 0.36), transparent 48%),
    linear-gradient(135deg, rgba(255, 253, 248, 0.98), rgba(255, 238, 222, 0.94));
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.08);
  cursor: pointer;
}

.continue-card::after {
  content: "";
  position: absolute;
  right: 18px;
  top: 50%;
  width: 54px;
  height: 54px;
  border-radius: 18px;
  background:
    linear-gradient(135deg, transparent 42%, rgba(255, 104, 31, 0.32) 43% 50%, transparent 51%),
    #fff2e8;
  transform: translateY(-50%) rotate(-6deg);
}

.continue-card span {
  position: relative;
  z-index: 1;
  color: #8d4f22;
  font-size: 13px;
  font-weight: 900;
}

.continue-card h1 {
  position: relative;
  z-index: 1;
  max-width: 78%;
  margin: 0;
  color: #171412;
  font-size: 22px;
  line-height: 1.28;
  font-weight: 950;
}

.continue-card p {
  position: relative;
  z-index: 1;
  margin: 0;
  color: #74645a;
  font-size: 13px;
  font-weight: 800;
}

.mine-tabs {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 6px;
  margin: 0 0 12px;
  padding: 6px;
  border: 1px solid rgba(231, 191, 145, 0.5);
  border-radius: 14px;
  background: rgba(255, 253, 248, 0.94);
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.08);
}

.mine-tabs button {
  min-width: 0;
  min-height: 38px;
  padding: 0 6px;
  border: 1px solid transparent;
  border-radius: 10px;
  background: transparent;
  color: #78675d;
  font-size: 12px;
  font-weight: 900;
  white-space: nowrap;
}

.mine-tabs .active {
  border-color: rgba(255, 154, 69, 0.42);
  background: linear-gradient(135deg, #ff9a45, #ff681f);
  color: #fff;
  box-shadow: 0 10px 20px rgba(255, 104, 31, 0.18);
}

.mine-list {
  display: grid;
  align-self: start;
  width: 100%;
  gap: 10px;
}

.mine-list article {
  display: grid;
  grid-template-columns: 84px minmax(0, 1fr) 18px;
  align-items: center;
  gap: 12px;
  min-height: 90px;
  padding: 11px;
  border: 1px solid rgba(231, 191, 145, 0.5);
  border-radius: 14px;
  background: rgba(255, 253, 248, 0.94);
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.08);
  cursor: pointer;
}

.mine-list img,
.mine-list article > span {
  width: 84px;
  height: 64px;
  border-radius: 12px;
  object-fit: cover;
  display: grid;
  place-items: center;
  border: 1px solid rgba(240, 202, 170, 0.56);
  background: linear-gradient(135deg, #fff7ef, #ffe6d6);
  color: #c96524;
  font-size: 24px;
  font-weight: 950;
}

.mine-list div {
  min-width: 0;
}

.mine-list strong {
  display: block;
  overflow: hidden;
  color: #171412;
  font-size: 15px;
  font-weight: 900;
  line-height: 1.4;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.mine-list p {
  margin: 6px 0 0;
  color: #7c716b;
  font-size: 13px;
  font-weight: 800;
  line-height: 1.4;
}

.mine-list em {
  color: #ff681f;
  font-style: normal;
  font-weight: 900;
  text-align: right;
}

.classroom-empty {
  align-self: start;
  width: 100%;
  min-height: 108px;
  display: grid;
  place-items: center;
  margin: 0;
  padding: 20px 14px;
  border: 1px dashed rgba(231, 191, 145, 0.74);
  border-radius: 14px;
  background: rgba(255, 253, 248, 0.86);
  color: #9a7a63;
  font-size: 13px;
  font-weight: 800;
  text-align: center;
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.06);
}
</style>
  align-self: start;
  width: 100%;
  min-height: 50px;
