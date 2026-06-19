<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../services/api";

const props = defineProps({ ctx: { type: Object, required: true } });
const loading = ref(false);
const data = ref({ categories: [], featuredVideos: [], recommendedTopics: [], latestContents: [] });

const banner = computed(() => data.value.banner || data.value.Banner || data.value.featuredVideos?.[0] || null);

async function load() {
  loading.value = true;
  try {
    const response = await fetch(apiUrl("/api/classroom/home"));
    const result = await readJson(response);
    if (!response.ok) throw new Error(result.message || result.Message || "养生课堂暂时无法加载");
    data.value = {
      banner: normalize(result.banner || result.Banner),
      categories: (result.categories || result.Categories || []).map(normalize),
      featuredVideos: (result.featuredVideos || result.FeaturedVideos || []).map(normalize),
      recommendedTopics: (result.recommendedTopics || result.RecommendedTopics || []).map(normalize),
      latestContents: (result.latestContents || result.LatestContents || []).map(normalize)
    };
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "养生课堂暂时无法加载");
  } finally {
    loading.value = false;
  }
}

async function readJson(response) {
  const text = await response.text();
  return text ? JSON.parse(text) : {};
}

function normalize(raw = {}) {
  return Object.fromEntries(Object.entries(raw || {}).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

function openContent(item) {
  if (item?.id) props.ctx.navigate(`/classroom/contents/${item.id}`);
}

function openTopic(item) {
  if (item?.id) props.ctx.navigate(`/classroom/topics/${item.id}`);
}

function openCategory(item) {
  if (item?.id) props.ctx.navigate(`/classroom/category/${item.id}`);
}

function duration(seconds) {
  const value = Math.max(0, Number(seconds || 0));
  const m = Math.floor(value / 60);
  const s = String(value % 60).padStart(2, "0");
  return `${m}:${s}`;
}

function views(count) {
  const value = Number(count || 0);
  return value >= 10000 ? `${(value / 10000).toFixed(1)}万人观看` : `${value}人观看`;
}

function price(item) {
  if (item.isFree) return "免费";
  if (item.memberFree) return "会员免费";
  return `¥${Number(item.price || 0).toFixed(2)}`;
}

onMounted(load);
</script>

<template>
  <main class="classroom-page phone-shell">
    <header class="classroom-top">
      <strong>养生课堂</strong>
      <button type="button" aria-label="搜索" @click="ctx.navigate('/search')">⌕</button>
    </header>

    <div v-if="loading" class="classroom-empty">正在加载养生课堂...</div>

    <section v-if="banner" class="classroom-banner" @click="openContent(banner)">
      <img v-if="banner.coverUrl" :src="banner.coverUrl" :alt="banner.title" />
      <div>
        <h1>{{ banner.title }}</h1>
        <p>{{ banner.subtitle || banner.previewContent || "跟着食养师系统学习日常调理知识" }}</p>
        <button type="button">▶ 立即观看</button>
      </div>
    </section>

    <section class="classroom-card">
      <div class="classroom-section-title">
        <h2>课程分类</h2>
        <span>全部分类 ›</span>
      </div>
      <div class="classroom-category-grid">
        <button v-for="category in data.categories" :key="category.id" type="button" @click="openCategory(category)">
          <img v-if="category.logoImageUrl" :src="category.logoImageUrl" :alt="category.name" />
          <span v-else>{{ category.name?.slice(0, 1) || "养" }}</span>
          <b>{{ category.name }}</b>
        </button>
      </div>
    </section>

    <section class="classroom-card">
      <div class="classroom-section-title"><h2>精选视频</h2></div>
      <article v-for="item in data.featuredVideos" :key="item.id" class="classroom-video-row" @click="openContent(item)">
        <div class="classroom-thumb">
          <img v-if="item.coverUrl" :src="item.coverUrl" :alt="item.title" />
          <span>▶</span>
          <em>{{ duration(item.videoDurationSeconds) }}</em>
        </div>
        <div>
          <h3>{{ item.title }}</h3>
          <p>{{ item.categoryName || item.categoryNames?.[0] || "养生课堂" }} · {{ views(item.playCount || item.viewCount) }}</p>
          <small>{{ price(item) }}</small>
        </div>
      </article>
    </section>

    <section class="classroom-card">
      <div class="classroom-section-title"><h2>热门专题</h2></div>
      <button v-for="topic in data.recommendedTopics" :key="topic.id" type="button" class="classroom-topic-row" @click="openTopic(topic)">
        <img v-if="topic.coverUrl" :src="topic.coverUrl" :alt="topic.title" />
        <div><strong>{{ topic.title }}</strong><small>{{ topic.contentCount || 0 }}节内容 · {{ price(topic) }}</small></div>
      </button>
    </section>

    <section class="classroom-card">
      <div class="classroom-section-title"><h2>最新内容</h2></div>
      <article v-for="item in data.latestContents" :key="item.id" class="classroom-latest-row" @click="openContent(item)">
        <strong>{{ item.title }}</strong>
        <p>{{ item.contentType === 'article' ? '图文' : '视频' }} · {{ item.categoryName || "养生课堂" }} · {{ price(item) }}</p>
      </article>
    </section>
  </main>
</template>
