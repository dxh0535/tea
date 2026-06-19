<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../services/api";

const props = defineProps({ ctx: { type: Object, required: true } });
const loading = ref(false);
const categories = ref([]);
const items = ref([]);
const type = ref("");
const price = ref("");
const sort = ref("latest");

const categoryId = computed(() => String(props.ctx.currentPath?.value || props.ctx.currentPath || "").split("/").pop() || "");
const category = computed(() => categories.value.find((item) => item.id === categoryId.value) || null);

function normalize(raw = {}) {
  return Object.fromEntries(Object.entries(raw || {}).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

async function loadCategories() {
  const response = await fetch(apiUrl("/api/classroom/categories"));
  const result = await readJson(response);
  categories.value = (result.categories || result.Categories || []).map(normalize);
}

async function loadItems() {
  loading.value = true;
  try {
    const params = new URLSearchParams({ categoryId: categoryId.value, page: "1", pageSize: "30", sort: sort.value });
    if (type.value && type.value !== "topic") params.set("type", type.value);
    if (price.value) params.set("isFree", price.value === "free" ? "true" : "false");
    const contentResponse = await fetch(apiUrl(type.value === "topic" ? `/api/classroom/topics?${params}` : `/api/classroom/contents?${params}`));
    const result = await readJson(contentResponse);
    if (!contentResponse.ok) throw new Error(result.message || result.Message || "内容暂时无法加载");
    items.value = (result.items || result.Items || []).map(normalize);
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "内容暂时无法加载");
  } finally {
    loading.value = false;
  }
}

async function readJson(response) {
  const text = await response.text();
  return text ? JSON.parse(text) : {};
}

function open(item) {
  if (!item?.id) return;
  props.ctx.navigate(type.value === "topic" ? `/classroom/topics/${item.id}` : `/classroom/contents/${item.id}`);
}

onMounted(async () => {
  await loadCategories();
  await loadItems();
});
</script>

<template>
  <main class="classroom-page phone-shell">
    <header class="classroom-subtop">
      <button type="button" @click="ctx.navigate('/classroom')">‹</button>
      <strong>{{ category?.name || "课堂分类" }}</strong>
    </header>

    <section class="classroom-filter-card">
      <div>
        <button :class="{ active: type === '' }" @click="type = ''; loadItems()">全部</button>
        <button :class="{ active: type === 'video' }" @click="type = 'video'; loadItems()">视频</button>
        <button :class="{ active: type === 'article' }" @click="type = 'article'; loadItems()">图文</button>
        <button :class="{ active: type === 'topic' }" @click="type = 'topic'; loadItems()">专题</button>
      </div>
      <div>
        <button :class="{ active: price === 'free' }" @click="price = price === 'free' ? '' : 'free'; loadItems()">免费</button>
        <button :class="{ active: price === 'paid' }" @click="price = price === 'paid' ? '' : 'paid'; loadItems()">付费</button>
        <button :class="{ active: sort === 'latest' }" @click="sort = 'latest'; loadItems()">最新</button>
        <button :class="{ active: sort === 'hot' }" @click="sort = 'hot'; loadItems()">最热</button>
      </div>
    </section>

    <div v-if="loading" class="classroom-empty">正在加载...</div>
    <section class="classroom-card">
      <article v-for="item in items" :key="item.id" class="classroom-list-row" @click="open(item)">
        <img v-if="item.coverUrl" :src="item.coverUrl" :alt="item.title" />
        <div>
          <h3>{{ item.title }}</h3>
          <p>{{ item.subtitle || item.description || item.previewContent }}</p>
          <small>{{ item.isFree ? "免费" : `¥${Number(item.price || 0).toFixed(2)}` }}</small>
        </div>
      </article>
      <div v-if="!loading && !items.length" class="classroom-empty">该分类暂无课堂内容</div>
    </section>
  </main>
</template>
