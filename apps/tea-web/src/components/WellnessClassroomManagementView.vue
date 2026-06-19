<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import RichTextEditor from "./RichTextEditor.vue";

const tabs = [
  { key: "contents", label: "内容管理", icon: "▣", description: "视频 / 图文发布" },
  { key: "topics", label: "专题管理", icon: "◈", description: "系列课程配置" },
  { key: "comments", label: "评论管理", icon: "☵", description: "展示与隐藏" },
  { key: "learning", label: "学习记录", icon: "◷", description: "进度追踪" },
  { key: "orders", label: "购买记录", icon: "◉", description: "订单与状态" },
  { key: "marketing", label: "营销管理", icon: "◌", description: "优惠与弹窗" },
  { key: "statistics", label: "统计管理", icon: "◎", description: "流量转化" },
  { key: "settings", label: "课堂配置", icon: "⚙", description: "分类排序" }
];

const typeOptions = [
  { value: "video", label: "视频", hint: "以视频播放为主" },
  { value: "article", label: "图文", hint: "以图文内容为主" },
  { value: "mixed", label: "图文 + 视频", hint: "视频与正文组合展示" }
];

const props = defineProps({
  initialTab: {
    type: String,
    default: "contents"
  }
});
const emit = defineEmits(["tab-change"]);

const activeTab = ref(props.initialTab || "contents");
const feedback = ref("");
const categories = ref([]);
const contents = ref([]);
const topics = ref([]);
const comments = ref([]);
const learningRecords = ref([]);
const purchaseOrders = ref([]);
const dashboard = ref(null);
const marketingActivities = ref([]);
const statistics = ref({ contentStats: [], topicStats: [], behaviorStats: [] });
const productOptions = ref([]);
const solutionOptions = ref([]);
const loading = ref(false);
const selectedTopicId = ref("");

const contentFilters = reactive({ query: "", categoryId: "", type: "", isFree: "", status: "" });
const topicFilters = reactive({ query: "", categoryId: "", isFree: "", status: "" });
const contentForm = reactive(emptyContentForm());
const topicForm = reactive(emptyTopicForm());
const marketingForm = reactive(emptyMarketingForm());
const statisticsFilters = reactive({ categoryId: "", tag: "", from: "", to: "" });
const catalogForm = reactive({ items: [] });

const activeTabMeta = computed(() => tabs.find((tab) => tab.key === activeTab.value) || tabs[0]);
const selectedTopic = computed(() => topics.value.find((item) => item.id === selectedTopicId.value) || null);
const selectedType = computed(() => typeOptions.find((item) => item.value === contentForm.contentType) || typeOptions[0]);
const titleCount = computed(() => String(contentForm.title || "").length);
const subtitleCount = computed(() => String(contentForm.subtitle || "").length);
const richTextCount = computed(() => String(contentForm.richContent || "").replace(/<[^>]*>/g, "").length);
const selectedCategoryNames = computed(() => categoryName(contentForm.categoryIds));
const filteredSolutionOptions = computed(() => {
  const selected = new Set(contentForm.categoryIds || []);
  if (!selected.size) return solutionOptions.value;
  const hasCategoryMetadata = solutionOptions.value.some((item) => item.primaryCategoryId);
  if (!hasCategoryMetadata) return solutionOptions.value;
  return solutionOptions.value.filter((item) => selected.has(item.primaryCategoryId));
});
const solutionFilterHint = computed(() => {
  if (!contentForm.categoryIds.length) return `当前显示全部 ${solutionOptions.value.length} 个调理方案`;
  return `已按「${selectedCategoryNames.value}」筛选出 ${filteredSolutionOptions.value.length} 个调理方案`;
});
const coverPreview = computed(() => contentForm.coverUrl || "/assets/classroom/sleep-tea.svg");
const classroomStats = computed(() => [
  { label: "内容总数", value: dashboard.value?.stats?.totalContents ?? contents.value.length },
  { label: "视频总数", value: dashboard.value?.stats?.videoContents ?? contents.value.filter((item) => ["video", "mixed"].includes(item.contentType)).length },
  { label: "专题总数", value: dashboard.value?.stats?.totalTopics ?? topics.value.length },
  { label: "总播放量", value: dashboard.value?.stats?.totalPlays ?? contents.value.reduce((sum, item) => sum + Number(item.playCount || 0), 0) },
  { label: "总购买数", value: dashboard.value?.stats?.totalPurchases ?? 0 },
  { label: "咨询点击", value: dashboard.value?.stats?.consultClicks ?? 0 },
  { label: "方案点击", value: dashboard.value?.stats?.planClicks ?? 0 }
]);
const hotContents = computed(() => dashboard.value?.hotContents || []);

function emptyContentForm() {
  return {
    id: "",
    title: "",
    subtitle: "",
    contentType: "video",
    coverUrl: "",
    videoUrl: "",
    videoDurationSeconds: 0,
    richContent: "",
    previewContent: "",
    recommendationCopy: "",
    categoryIds: [],
    relatedProductIds: [],
    relatedSolutionIds: [],
    tagsText: "",
    isRecommended: false,
    isHot: false,
    isTop: false,
    isFree: true,
    price: 0,
    memberFree: false,
    sortOrder: 1,
    status: "draft"
  };
}

function emptyTopicForm() {
  return {
    id: "",
    title: "",
    subtitle: "",
    coverUrl: "",
    description: "",
    categoryIds: [],
    tagsText: "",
    isFree: true,
    price: 0,
    memberFree: false,
    isRecommended: false,
    isHot: false,
    sortOrder: 1,
    status: "draft"
  };
}

function emptyMarketingForm() {
  return {
    id: "",
    name: "",
    activityType: "limited_free",
    targetType: "all",
    targetId: "",
    couponCode: "",
    discountAmount: 0,
    discountPercent: 0,
    previewVideoSeconds: 30,
    previewArticleBlocks: 3,
    triggerSeconds: 30,
    popupTitle: "",
    popupCopy: "",
    recommendedSolutionId: "",
    sortOrder: 1,
    status: "active",
    startsAt: "",
    endsAt: ""
  };
}

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: options.body ? { "Content-Type": "application/json", ...(options.headers || {}) } : options.headers,
    ...options
  });
  const text = await response.text();
  const data = text ? JSON.parse(text) : {};
  if (!response.ok) throw new Error(data.message || data.Message || "请求失败");
  return data;
}

function normalizeItem(item) {
  const raw = item.content || item.Content || item.topic || item.Topic || item;
  return Object.fromEntries(Object.entries(raw).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

function tags(text) {
  return String(text || "").split(/[,，\n]/).map((item) => item.trim()).filter(Boolean);
}

function categoryName(ids) {
  const list = Array.isArray(ids) ? ids : [];
  return list.map((id) => categories.value.find((item) => item.id === id)?.name).filter(Boolean).join("、") || "未分类";
}

function solutionOptionLabel(item) {
  const categoryPath = [item.primaryCategoryName, item.secondaryCategoryName].filter(Boolean).join(" / ");
  return `${item.name}${categoryPath ? ` · ${categoryPath}` : ""} · ${item.days || 0}天 · ¥${Number(item.price || 0).toFixed(2)}`;
}

function statusLabel(status) {
  return { draft: "草稿", published: "已发布", offline: "已下架" }[status] || status || "草稿";
}

function typeLabel(type) {
  return { video: "视频", article: "图文", mixed: "图文 + 视频" }[type] || "视频";
}

function priceLabel(item) {
  if (item.isFree) return "免费";
  if (item.memberFree) return `会员免费 ¥${Number(item.price || 0).toFixed(2)}`;
  return `付费 ¥${Number(item.price || 0).toFixed(2)}`;
}

function formatDate(value) {
  if (!value) return "未发布";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "未发布";
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

function switchTab(key) {
  activeTab.value = key;
  emit("tab-change", key);
  refresh();
}

async function loadCategories() {
  const result = await api("/api/classroom/categories");
  categories.value = (result.categories || result.Categories || []).map(normalizeItem);
}

async function loadContents() {
  const params = new URLSearchParams({ page: "1", pageSize: "50" });
  Object.entries(contentFilters).forEach(([key, value]) => {
    if (value !== "") params.set(key, value);
  });
  const result = await api(`/api/admin/classroom/contents?${params}`);
  contents.value = (result.items || result.Items || []).map(normalizeItem);
}

async function loadTopics() {
  const params = new URLSearchParams({ page: "1", pageSize: "50" });
  Object.entries(topicFilters).forEach(([key, value]) => {
    if (value !== "") params.set(key, value);
  });
  const result = await api(`/api/admin/classroom/topics?${params}`);
  topics.value = (result.items || result.Items || []).map(normalizeItem);
  if (!selectedTopicId.value && topics.value[0]) selectedTopicId.value = topics.value[0].id;
}

async function loadComments() {
  const result = await api("/api/admin/classroom/comments?page=1&pageSize=50");
  comments.value = (result.items || result.Items || []).map(normalizeItem);
}

async function loadLearning() {
  const result = await api("/api/admin/classroom/learning-records?page=1&pageSize=50");
  learningRecords.value = (result.items || result.Items || []).map(normalizeItem);
}

async function loadOrders() {
  const result = await api("/api/admin/classroom/purchase-orders?page=1&pageSize=50");
  purchaseOrders.value = (result.items || result.Items || []).map(normalizeItem);
}

async function loadMarketing() {
  const result = await api("/api/admin/classroom/marketing-activities");
  marketingActivities.value = (result.items || result.Items || []).map(normalizeItem);
}

async function loadStatistics() {
  const params = new URLSearchParams();
  Object.entries(statisticsFilters).forEach(([key, value]) => {
    if (value) params.set(key, value);
  });
  const result = await api(`/api/admin/classroom/statistics?${params}`);
  statistics.value = {
    contentStats: (result.contentStats || result.ContentStats || []).map(normalizeItem),
    topicStats: (result.topicStats || result.TopicStats || []).map(normalizeItem),
    behaviorStats: (result.behaviorStats || result.BehaviorStats || []).map(normalizeItem)
  };
}

async function loadDashboard() {
  const result = await api("/api/admin/classroom/dashboard");
  dashboard.value = normalizeItem(result);
  dashboard.value.stats = normalizeItem(result.stats || result.Stats || {});
  dashboard.value.hotContents = (result.hotContents || result.HotContents || []).map(normalizeItem);
}

async function loadOptions() {
  const result = await api("/api/admin/classroom/options");
  productOptions.value = (result.products || result.Products || []).map(normalizeItem);
  solutionOptions.value = (result.solutions || result.Solutions || []).map(normalizeItem);
}

async function refresh() {
  loading.value = true;
  feedback.value = "";
  try {
    await Promise.all([loadCategories(), loadDashboard(), loadOptions()]);
    if (activeTab.value === "contents") await Promise.all([loadContents(), loadTopics(), loadComments()]);
    if (activeTab.value === "topics") await Promise.all([loadContents(), loadTopics()]);
    if (activeTab.value === "comments") await loadComments();
    if (activeTab.value === "learning") await loadLearning();
    if (activeTab.value === "orders") await loadOrders();
    if (activeTab.value === "marketing") await Promise.all([loadMarketing(), loadContents(), loadTopics()]);
    if (activeTab.value === "statistics") await loadStatistics();
  } catch (error) {
    feedback.value = error.message || "加载失败";
  } finally {
    loading.value = false;
  }
}

function editMarketing(item) {
  Object.assign(marketingForm, emptyMarketingForm(), {
    ...item,
    startsAt: toInputDateTime(item.startsAt),
    endsAt: toInputDateTime(item.endsAt)
  });
}

function resetMarketingForm() {
  Object.assign(marketingForm, emptyMarketingForm());
}

async function saveMarketing() {
  const payload = {
    ...marketingForm,
    discountAmount: Number(marketingForm.discountAmount || 0),
    discountPercent: Number(marketingForm.discountPercent || 0),
    previewVideoSeconds: Number(marketingForm.previewVideoSeconds || 30),
    previewArticleBlocks: Number(marketingForm.previewArticleBlocks || 3),
    triggerSeconds: Number(marketingForm.triggerSeconds || 30),
    sortOrder: Number(marketingForm.sortOrder || 1),
    startsAt: marketingForm.startsAt || null,
    endsAt: marketingForm.endsAt || null
  };
  try {
    if (marketingForm.id) {
      await api(`/api/admin/classroom/marketing-activities/${encodeURIComponent(marketingForm.id)}`, { method: "PUT", body: JSON.stringify(payload) });
    } else {
      await api("/api/admin/classroom/marketing-activities", { method: "POST", body: JSON.stringify(payload) });
    }
    feedback.value = "营销活动已保存";
    resetMarketingForm();
    await loadMarketing();
  } catch (error) {
    feedback.value = error.message || "保存营销活动失败";
  }
}

async function deleteMarketing(item) {
  if (!confirm(`确认删除「${item.name}」吗？`)) return;
  await api(`/api/admin/classroom/marketing-activities/${encodeURIComponent(item.id)}`, { method: "DELETE" });
  await loadMarketing();
}

function exportStatistics(format = "csv") {
  const params = new URLSearchParams();
  Object.entries(statisticsFilters).forEach(([key, value]) => {
    if (value) params.set(key, value);
  });
  params.set("format", format);
  window.open(apiUrl(`/api/admin/classroom/statistics/export?${params}`), "_blank");
}

function toInputDateTime(value) {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}T${String(date.getHours()).padStart(2, "0")}:${String(date.getMinutes()).padStart(2, "0")}`;
}

function resetContentForm() {
  Object.assign(contentForm, emptyContentForm());
}

function editContent(item) {
  Object.assign(contentForm, emptyContentForm(), {
    ...item,
    categoryIds: [...(item.categoryIds || [])],
    relatedProductIds: [...(item.relatedProductIds || [])],
    relatedSolutionIds: [...(item.relatedSolutionIds || [])],
    tagsText: (item.tags || []).join("，")
  });
  activeTab.value = "contents";
  window.scrollTo({ top: 0, behavior: "smooth" });
}

async function saveContent() {
  const payload = {
    ...contentForm,
    tags: tags(contentForm.tagsText),
    price: Number(contentForm.price || 0),
    videoDurationSeconds: Number(contentForm.videoDurationSeconds || 0),
    sortOrder: Number(contentForm.sortOrder || 1),
    relatedProductIds: [...contentForm.relatedProductIds],
    relatedSolutionIds: [...contentForm.relatedSolutionIds]
  };
  try {
    if (contentForm.id) {
      await api(`/api/admin/classroom/contents/${encodeURIComponent(contentForm.id)}`, { method: "PUT", body: JSON.stringify(payload) });
    } else {
      await api("/api/admin/classroom/contents", { method: "POST", body: JSON.stringify(payload) });
    }
    feedback.value = "课堂内容已保存";
    resetContentForm();
    await loadContents();
  } catch (error) {
    feedback.value = error.message || "保存失败";
  }
}

async function deleteContent(item) {
  if (!confirm(`确认删除「${item.title}」吗？`)) return;
  await api(`/api/admin/classroom/contents/${encodeURIComponent(item.id)}`, { method: "DELETE" });
  await loadContents();
}

function resetTopicForm() {
  Object.assign(topicForm, emptyTopicForm());
}

function editTopic(item) {
  Object.assign(topicForm, emptyTopicForm(), {
    ...item,
    categoryIds: [...(item.categoryIds || [])],
    tagsText: (item.tags || []).join("，")
  });
  selectedTopicId.value = item.id;
}

async function saveTopic() {
  const payload = {
    ...topicForm,
    tags: tags(topicForm.tagsText),
    price: Number(topicForm.price || 0),
    sortOrder: Number(topicForm.sortOrder || 1)
  };
  try {
    if (topicForm.id) {
      await api(`/api/admin/classroom/topics/${encodeURIComponent(topicForm.id)}`, { method: "PUT", body: JSON.stringify(payload) });
    } else {
      await api("/api/admin/classroom/topics", { method: "POST", body: JSON.stringify(payload) });
    }
    feedback.value = "专题已保存";
    resetTopicForm();
    await loadTopics();
  } catch (error) {
    feedback.value = error.message || "保存失败";
  }
}

async function deleteTopic(item) {
  if (!confirm(`确认删除专题「${item.title}」吗？`)) return;
  await api(`/api/admin/classroom/topics/${encodeURIComponent(item.id)}`, { method: "DELETE" });
  await loadTopics();
}

function toggleCatalogContent(content) {
  const existing = catalogForm.items.find((item) => item.contentId === content.id);
  if (existing) {
    catalogForm.items = catalogForm.items.filter((item) => item.contentId !== content.id);
    return;
  }
  catalogForm.items.push({ contentId: content.id, title: content.title, sortOrder: catalogForm.items.length + 1, isTrial: false });
}

async function saveCatalog() {
  if (!selectedTopicId.value) return;
  await api(`/api/admin/classroom/topics/${encodeURIComponent(selectedTopicId.value)}/contents`, {
    method: "POST",
    body: JSON.stringify({ items: catalogForm.items })
  });
  feedback.value = "专题目录已保存";
}

async function toggleComment(comment) {
  await api(`/api/admin/classroom/comments/${encodeURIComponent(comment.id)}/visibility`, {
    method: "POST",
    body: JSON.stringify({ isVisible: !comment.isVisible })
  });
  await loadComments();
}

async function deleteComment(comment) {
  await api(`/api/admin/classroom/comments/${encodeURIComponent(comment.id)}`, { method: "DELETE" });
  await loadComments();
}

async function updateOrderStatus(order, paymentStatus) {
  await api(`/api/admin/classroom/purchase-orders/${encodeURIComponent(order.id)}/status`, {
    method: "POST",
    body: JSON.stringify({ paymentStatus, paymentNo: paymentStatus === "Paid" ? `classroom-test-${Date.now()}` : "" })
  });
  feedback.value = "购买记录状态已更新";
  await Promise.all([loadOrders(), loadDashboard()]);
}

async function saveCategorySettings() {
  await api("/api/admin/classroom/category-settings", {
    method: "POST",
    body: JSON.stringify({
      items: categories.value.map((item, index) => ({
        categoryId: item.id,
        sortOrder: Number(item.sortOrder || index + 1)
      }))
    })
  });
  feedback.value = "课堂分类排序已保存";
  await loadCategories();
}

watch(
  () => props.initialTab,
  (value) => {
    if (value && value !== activeTab.value) {
      activeTab.value = value;
      refresh();
    }
  }
);

watch(
  () => [...contentForm.categoryIds],
  () => {
    if (!contentForm.relatedSolutionIds.length) return;
    const allowed = new Set(filteredSolutionOptions.value.map((item) => item.id));
    contentForm.relatedSolutionIds = contentForm.relatedSolutionIds.filter((id) => allowed.has(id));
  }
);

onMounted(refresh);
</script>

<template>
  <div class="classroom-workbench">
    <main class="classroom-main">
      <header class="classroom-breadcrumb">
        <div>
          <span>养生课堂</span>
          <em>/</em>
          <span>{{ activeTabMeta.label }}</span>
          <em>/</em>
          <strong>{{ activeTab === "contents" ? (contentForm.id ? "编辑内容" : "新增内容") : "管理工作台" }}</strong>
        </div>
        <button type="button" :disabled="loading" @click="refresh">{{ loading ? "刷新中..." : "刷新数据" }}</button>
      </header>

      <p v-if="feedback" class="feedback-line">{{ feedback }}</p>

      <section class="dashboard-strip">
        <article v-for="item in classroomStats" :key="item.label">
          <strong>{{ item.value }}</strong>
          <span>{{ item.label }}</span>
        </article>
        <div class="hot-rank">
          <b>热门内容</b>
          <span v-for="item in hotContents.slice(0, 3)" :key="item.id">{{ item.title }} · {{ item.playCount || 0 }}播放</span>
          <span v-if="!hotContents.length">暂无播放数据</span>
        </div>
      </section>

      <section v-if="activeTab === 'contents'" class="content-editor-grid">
        <form class="editor-card" @submit.prevent="saveContent">
          <div class="editor-heading">
            <div>
              <h2>{{ contentForm.id ? "编辑课堂内容" : "新增课堂内容" }}</h2>
              <p>以后台文章管理风格维护视频、图文和图文视频混合内容。</p>
            </div>
            <button type="button" class="soft-button" @click="resetContentForm">清空</button>
          </div>

          <label class="field-row required">
            <span>标题</span>
            <div class="field-control">
              <input v-model="contentForm.title" maxlength="60" placeholder="请输入内容标题（2-60字）" required />
              <em>{{ titleCount }}/60</em>
            </div>
          </label>

          <label class="field-row">
            <span>副标题</span>
            <div class="field-control">
              <input v-model="contentForm.subtitle" maxlength="100" placeholder="请输入副标题（2-100字）" />
              <em>{{ subtitleCount }}/100</em>
            </div>
          </label>

          <div class="field-row required">
            <span>类型</span>
            <div class="type-radio-group">
              <label v-for="option in typeOptions" :key="option.value" :class="{ active: contentForm.contentType === option.value }">
                <input v-model="contentForm.contentType" type="radio" :value="option.value" />
                <b>{{ option.label }}</b>
              </label>
            </div>
          </div>

          <section class="editor-section">
            <div class="section-title">
              <strong>视频设置</strong>
              <i></i>
            </div>
            <div class="media-layout">
              <label class="cover-uploader">
                <input v-model="contentForm.coverUrl" placeholder="粘贴封面图地址" />
                <img v-if="contentForm.coverUrl" :src="contentForm.coverUrl" alt="封面预览" />
                <div v-else>
                  <span>＋</span>
                  <strong>上传封面图</strong>
                  <small>建议尺寸 16:9，大小不超过 10MB</small>
                </div>
              </label>

              <div class="video-fields">
                <label class="stack-field required">
                  <span>视频地址</span>
                  <div class="inline-input">
                    <input v-model="contentForm.videoUrl" placeholder="请输入视频播放地址" />
                    <button type="button">选择视频</button>
                  </div>
                </label>
                <label class="stack-field">
                  <span>视频时长（秒）</span>
                  <div class="suffix-input">
                    <input v-model.number="contentForm.videoDurationSeconds" type="number" min="0" />
                    <em>秒</em>
                  </div>
                </label>
              </div>
            </div>
          </section>

          <section class="editor-section">
            <div class="section-title">
              <strong>试看内容</strong>
              <i></i>
            </div>
            <p class="section-hint">未购买付费内容时，移动端只展示这里的试看文案。</p>
            <textarea v-model="contentForm.previewContent" class="trial-textarea" rows="3" placeholder="请输入试看内容"></textarea>
          </section>

          <section class="editor-section">
            <div class="section-title required-title">
              <strong>图文内容</strong>
              <i></i>
            </div>
            <RichTextEditor
              v-model="contentForm.richContent"
              :height="360"
              placeholder="请输入正文内容，可插入标题、加粗、列表、图片和链接..."
            />
            <footer class="rich-footer">
              <span>保存为 HTML 富文本</span>
              <span>{{ richTextCount }} 字</span>
            </footer>
          </section>

          <section class="editor-section">
            <div class="section-title required-title">
              <strong>关联分类</strong>
              <small>可多选</small>
              <i></i>
            </div>
            <div class="category-checks">
              <label v-for="category in categories" :key="category.id">
                <input v-model="contentForm.categoryIds" type="checkbox" :value="category.id" />
                <span>{{ category.name }}</span>
              </label>
            </div>
          </section>

          <label class="stack-field">
            <span>标签</span>
            <div class="field-control">
              <input v-model="contentForm.tagsText" maxlength="100" placeholder="请输入标签，多个标签用逗号分隔，如：养生,睡眠,调理" />
              <em>{{ contentForm.tagsText.length }}/100</em>
            </div>
          </label>

          <section class="editor-section conversion-config">
            <div class="section-title">
              <strong>转化配置</strong>
              <small>用于移动端详情页底部推荐</small>
              <i></i>
            </div>
            <label class="stack-field">
              <span>关联推荐话术</span>
              <textarea v-model="contentForm.recommendationCopy" rows="3" maxlength="500" placeholder="例如：根据本节内容，为你推荐更适合当前体质的茶饮与调理方案。"></textarea>
            </label>
            <div class="two-columns">
              <label class="stack-field">
                <span>关联调理方案</span>
                <select v-model="contentForm.relatedSolutionIds" multiple size="6">
                  <option v-for="item in filteredSolutionOptions" :key="item.id" :value="item.id">
                    {{ solutionOptionLabel(item) }}
                  </option>
                </select>
                <small class="field-note neutral">{{ solutionFilterHint }}</small>
                <small v-if="contentForm.categoryIds.length && !filteredSolutionOptions.length" class="field-note">
                  当前所选大类暂无可用调理方案，请检查该大类下二级分类是否已配置解决方案。
                </small>
              </label>
              <label class="stack-field">
                <span>关联药膳茶饮商品</span>
                <select v-model="contentForm.relatedProductIds" multiple size="6">
                  <option v-for="item in productOptions" :key="item.id" :value="item.id">
                    {{ item.name }} · {{ item.line }} · ¥{{ Number(item.price || 0).toFixed(2) }}
                  </option>
                </select>
              </label>
            </div>
            <p class="section-hint">关联调理大类沿用上方“关联分类”，不会修改原病症大类排序。</p>
          </section>

          <footer class="editor-actions">
            <button type="button" class="soft-button large" @click="resetContentForm">清空</button>
            <button type="submit" class="save-button">保存内容</button>
          </footer>
        </form>

        <aside class="right-settings">
          <section class="side-card">
            <h3>发布设置</h3>
            <label class="stack-field">
              <span>状态</span>
              <select v-model="contentForm.status">
                <option value="draft">草稿</option>
                <option value="published">已发布</option>
                <option value="offline">已下架</option>
              </select>
            </label>
            <label class="stack-field">
              <span>排序</span>
              <input v-model.number="contentForm.sortOrder" type="number" min="1" />
            </label>
            <label class="stack-field">
              <span>价格（元）</span>
              <input v-model.number="contentForm.price" type="number" min="0" step="0.01" />
            </label>
          </section>

          <section class="side-card">
            <h3>更多设置</h3>
            <label class="switch-row"><span>免费</span><input v-model="contentForm.isFree" type="checkbox" /></label>
            <label class="switch-row"><span>会员免费</span><input v-model="contentForm.memberFree" type="checkbox" /></label>
            <label class="switch-row"><span>推荐</span><input v-model="contentForm.isRecommended" type="checkbox" /></label>
            <label class="switch-row"><span>热门</span><input v-model="contentForm.isHot" type="checkbox" /></label>
            <label class="switch-row"><span>置顶</span><input v-model="contentForm.isTop" type="checkbox" /></label>
          </section>

          <section class="side-card">
            <h3>封面预览</h3>
            <div class="preview-cover">
              <img :src="coverPreview" alt="封面预览" />
              <span>▶</span>
            </div>
            <p>{{ contentForm.coverUrl ? "封面图已设置" : "请上传封面图" }}</p>
          </section>

          <section class="side-card type-help">
            <h3>内容类型说明</h3>
            <p><b class="blue">视频：</b>以视频播放为主，展示视频内容</p>
            <p><b class="green">图文：</b>以图文内容为主，支持图片和文字</p>
            <p><b class="orange">图文 + 视频：</b>图文与视频综合展示</p>
          </section>

          <section class="side-card">
            <h3>内容列表</h3>
            <div class="mini-list">
              <button v-for="item in contents.slice(0, 5)" :key="item.id" type="button" @click="editContent(item)">
                <img v-if="item.coverUrl" :src="item.coverUrl" :alt="item.title" />
                <span>
                  <strong>{{ item.title }}</strong>
                  <small>{{ statusLabel(item.status) }} · {{ priceLabel(item) }}</small>
                </span>
              </button>
            </div>
          </section>
        </aside>
      </section>

      <section v-else-if="activeTab === 'topics'" class="topic-workspace">
        <form class="topic-form panel-card" @submit.prevent="saveTopic">
          <div class="editor-heading">
            <div>
              <h2>{{ topicForm.id ? "编辑专题" : "新增专题" }}</h2>
              <p>专题是多个课堂内容的集合，可配置试看章节和排序。</p>
            </div>
            <button type="button" class="soft-button" @click="resetTopicForm">清空</button>
          </div>

          <div class="two-columns">
            <label class="stack-field"><span>专题标题</span><input v-model="topicForm.title" required placeholder="请输入专题标题" /></label>
            <label class="stack-field"><span>副标题</span><input v-model="topicForm.subtitle" placeholder="请输入副标题" /></label>
          </div>
          <label class="stack-field"><span>封面</span><input v-model="topicForm.coverUrl" placeholder="请输入封面地址" /></label>
          <label class="stack-field"><span>简介</span><textarea v-model="topicForm.description" rows="5" placeholder="请输入专题简介"></textarea></label>
          <div class="category-checks">
            <label v-for="category in categories" :key="category.id">
              <input v-model="topicForm.categoryIds" type="checkbox" :value="category.id" />
              <span>{{ category.name }}</span>
            </label>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>价格</span><input v-model.number="topicForm.price" type="number" min="0" step="0.01" /></label>
            <label class="stack-field"><span>状态</span><select v-model="topicForm.status"><option value="draft">草稿</option><option value="published">已发布</option><option value="offline">已下架</option></select></label>
          </div>
          <div class="switch-grid">
            <label class="switch-row"><span>免费</span><input v-model="topicForm.isFree" type="checkbox" /></label>
            <label class="switch-row"><span>会员免费</span><input v-model="topicForm.memberFree" type="checkbox" /></label>
            <label class="switch-row"><span>推荐</span><input v-model="topicForm.isRecommended" type="checkbox" /></label>
            <label class="switch-row"><span>热门</span><input v-model="topicForm.isHot" type="checkbox" /></label>
          </div>
          <label class="stack-field"><span>标签</span><input v-model="topicForm.tagsText" placeholder="多个标签用逗号分隔" /></label>
          <button class="save-button" type="submit">保存专题</button>
        </form>

        <section class="panel-card">
          <div class="list-header">
            <h2>专题列表</h2>
            <button class="soft-button" @click="loadTopics">刷新专题</button>
          </div>
          <article v-for="item in topics" :key="item.id" class="content-row">
            <img v-if="item.coverUrl" :src="item.coverUrl" :alt="item.title" />
            <div>
              <strong>{{ item.title }}</strong>
              <p>{{ categoryName(item.categoryIds) }} · {{ statusLabel(item.status) }} · {{ priceLabel(item) }}</p>
            </div>
            <button @click="editTopic(item)">编辑</button>
            <button class="danger" @click="deleteTopic(item)">删除</button>
          </article>

          <div class="catalog-box">
            <h3>专题目录配置</h3>
            <select v-model="selectedTopicId"><option v-for="topic in topics" :key="topic.id" :value="topic.id">{{ topic.title }}</option></select>
            <p>当前专题：{{ selectedTopic?.title || "请选择专题" }}</p>
            <div class="catalog-picker">
              <label v-for="content in contents" :key="content.id">
                <input type="checkbox" :checked="catalogForm.items.some((item) => item.contentId === content.id)" @change="toggleCatalogContent(content)" />
                {{ content.title }}
              </label>
            </div>
            <article v-for="item in catalogForm.items" :key="item.contentId" class="catalog-row">
              <span>{{ item.title }}</span>
              <input v-model.number="item.sortOrder" type="number" min="1" />
              <label><input v-model="item.isTrial" type="checkbox" />试看</label>
            </article>
            <button class="save-button compact-save" @click="saveCatalog">保存专题目录</button>
          </div>
        </section>
      </section>

      <section v-else-if="activeTab === 'comments'" class="panel-card table-panel">
        <div class="list-header"><h2>评论管理</h2><button class="soft-button" @click="loadComments">刷新评论</button></div>
        <article v-for="item in comments" :key="item.id" class="table-row">
          <div><strong>{{ item.memberNickname || item.memberId }}</strong><p>{{ item.content }}</p><small>{{ item.contentId }}</small></div>
          <span :class="['status-pill', item.isVisible ? 'ok' : 'muted']">{{ item.isVisible ? "显示中" : "已隐藏" }}</span>
          <button @click="toggleComment(item)">{{ item.isVisible ? "隐藏" : "显示" }}</button>
          <button class="danger" @click="deleteComment(item)">删除</button>
        </article>
      </section>

      <section v-else-if="activeTab === 'learning'" class="panel-card table-panel">
        <div class="list-header"><h2>学习记录</h2><button class="soft-button" @click="loadLearning">刷新记录</button></div>
        <article v-for="item in learningRecords" :key="item.id" class="table-row">
          <div><strong>{{ item.contentTitle }}</strong><p>{{ item.memberId }} · 最近学习 {{ formatDate(item.lastLearnedAt) }}</p></div>
          <span class="status-pill ok">{{ item.progressPercent }}%</span>
          <span>{{ item.isFinished ? "已学完" : "学习中" }}</span>
        </article>
      </section>

      <section v-else-if="activeTab === 'orders'" class="panel-card table-panel">
        <div class="list-header"><h2>购买记录</h2><button class="soft-button" @click="loadOrders">刷新订单</button></div>
        <article v-for="item in purchaseOrders" :key="item.id" class="table-row">
          <div><strong>{{ item.contentTitle || item.topicTitle }}</strong><p>{{ item.memberId }} · {{ item.purchaseType }} · {{ formatDate(item.createdAt) }}</p></div>
          <span class="status-pill">{{ item.paymentStatus }}</span>
          <strong>¥{{ Number(item.payAmount || 0).toFixed(2) }}</strong>
          <button v-if="item.paymentStatus !== 'Paid'" @click="updateOrderStatus(item, 'Paid')">标记已支付</button>
          <button v-if="item.paymentStatus === 'Paid'" @click="updateOrderStatus(item, 'Refunded')">标记退款</button>
        </article>
      </section>

      <section v-else-if="activeTab === 'marketing'" class="marketing-grid">
        <form class="panel-card" @submit.prevent="saveMarketing">
          <div class="editor-heading">
            <div>
              <h2>{{ marketingForm.id ? "编辑营销活动" : "新增营销活动" }}</h2>
              <p>配置限时免费、优惠券、会员优惠、首购优惠和试看弹窗方案推荐。</p>
            </div>
            <button type="button" class="soft-button" @click="resetMarketingForm">清空</button>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>活动名称</span><input v-model="marketingForm.name" required placeholder="例如：睡眠专题首购立减" /></label>
            <label class="stack-field">
              <span>活动类型</span>
              <select v-model="marketingForm.activityType">
                <option value="limited_free">限时免费</option>
                <option value="coupon">优惠券抵扣</option>
                <option value="member_discount">会员优惠</option>
                <option value="new_user">新用户首购</option>
                <option value="popup_solution">弹窗推荐方案</option>
              </select>
            </label>
          </div>
          <div class="two-columns">
            <label class="stack-field">
              <span>适用对象</span>
              <select v-model="marketingForm.targetType">
                <option value="all">全部课堂</option>
                <option value="content">指定内容</option>
                <option value="topic">指定专题</option>
              </select>
            </label>
            <label v-if="marketingForm.targetType === 'content'" class="stack-field"><span>指定内容</span><select v-model="marketingForm.targetId"><option value="">请选择</option><option v-for="item in contents" :key="item.id" :value="item.id">{{ item.title }}</option></select></label>
            <label v-else-if="marketingForm.targetType === 'topic'" class="stack-field"><span>指定专题</span><select v-model="marketingForm.targetId"><option value="">请选择</option><option v-for="item in topics" :key="item.id" :value="item.id">{{ item.title }}</option></select></label>
            <label v-else class="stack-field"><span>优惠券码</span><input v-model="marketingForm.couponCode" placeholder="可选，例如 CLASS10" /></label>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>抵扣金额</span><input v-model.number="marketingForm.discountAmount" type="number" min="0" step="0.01" /></label>
            <label class="stack-field"><span>折扣比例</span><input v-model.number="marketingForm.discountPercent" type="number" min="0" max="1" step="0.01" placeholder="0.8 表示 8 折" /></label>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>视频试看秒数</span><input v-model.number="marketingForm.previewVideoSeconds" type="number" min="1" /></label>
            <label class="stack-field"><span>图文试看条数</span><input v-model.number="marketingForm.previewArticleBlocks" type="number" min="1" /></label>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>弹窗触发秒数</span><input v-model.number="marketingForm.triggerSeconds" type="number" min="1" /></label>
            <label class="stack-field"><span>推荐方案</span><select v-model="marketingForm.recommendedSolutionId"><option value="">不指定</option><option v-for="item in solutionOptions" :key="item.id" :value="item.id">{{ solutionOptionLabel(item) }}</option></select></label>
          </div>
          <label class="stack-field"><span>弹窗标题</span><input v-model="marketingForm.popupTitle" maxlength="100" /></label>
          <label class="stack-field"><span>弹窗文案</span><textarea v-model="marketingForm.popupCopy" rows="3" maxlength="500"></textarea></label>
          <div class="two-columns">
            <label class="stack-field"><span>开始时间</span><input v-model="marketingForm.startsAt" type="datetime-local" /></label>
            <label class="stack-field"><span>结束时间</span><input v-model="marketingForm.endsAt" type="datetime-local" /></label>
          </div>
          <div class="two-columns">
            <label class="stack-field"><span>排序</span><input v-model.number="marketingForm.sortOrder" type="number" min="1" /></label>
            <label class="stack-field"><span>状态</span><select v-model="marketingForm.status"><option value="active">启用</option><option value="paused">暂停</option></select></label>
          </div>
          <button class="save-button" type="submit">保存营销活动</button>
        </form>

        <section class="panel-card table-panel">
          <div class="list-header"><h2>营销活动列表</h2><button class="soft-button" @click="loadMarketing">刷新活动</button></div>
          <article v-for="item in marketingActivities" :key="item.id" class="table-row">
            <div><strong>{{ item.name }}</strong><p>{{ item.activityType }} · {{ item.targetType }} · {{ item.status }}</p></div>
            <span class="status-pill ok">减 ¥{{ Number(item.discountAmount || 0).toFixed(2) }}</span>
            <button @click="editMarketing(item)">编辑</button>
            <button class="danger" @click="deleteMarketing(item)">删除</button>
          </article>
        </section>
      </section>

      <section v-else-if="activeTab === 'statistics'" class="panel-card table-panel">
        <div class="list-header"><h2>课堂流量转化统计</h2><div class="export-actions"><button class="soft-button" @click="exportStatistics('csv')">导出 CSV</button><button class="save-button compact-save" @click="exportStatistics('excel')">导出 Excel</button></div></div>
        <div class="filter-grid">
          <select v-model="statisticsFilters.categoryId"><option value="">全部分类</option><option v-for="item in categories" :key="item.id" :value="item.id">{{ item.name }}</option></select>
          <input v-model="statisticsFilters.tag" placeholder="标签筛选" />
          <input v-model="statisticsFilters.from" type="date" />
          <input v-model="statisticsFilters.to" type="date" />
          <button class="soft-button" @click="loadStatistics">查询</button>
        </div>
        <h3>内容统计</h3>
        <article v-for="item in statistics.contentStats" :key="item.id" class="table-row">
          <div><strong>{{ item.title }}</strong><p>浏览 {{ item.viewCount }} · 播放 {{ item.playCount }} · 收藏 {{ item.favoriteCount }} · 评论 {{ item.commentCount }}</p></div>
          <span>购买点击 {{ item.buyClicks }}</span>
          <strong>{{ Number(item.conversionRate || 0).toFixed(2) }}%</strong>
        </article>
        <h3>专题统计</h3>
        <article v-for="item in statistics.topicStats" :key="item.id" class="table-row">
          <div><strong>{{ item.title }}</strong><p>学习人数 {{ item.learnCount }} · 购买人数 {{ item.purchaseCount }}</p></div>
          <span>购买点击 {{ item.buyClicks }}</span>
          <strong>{{ Number(item.conversionRate || 0).toFixed(2) }}%</strong>
        </article>
        <h3>用户行为</h3>
        <article v-for="item in statistics.behaviorStats" :key="item.eventType" class="table-row">
          <div><strong>{{ item.eventType }}</strong><p>行为事件累计</p></div>
          <strong>{{ item.totalCount }}</strong>
        </article>
      </section>

      <section v-else class="settings-grid">
        <div class="panel-card">
          <div class="list-header"><h2>课堂分类排序</h2><button class="save-button compact-save" @click="saveCategorySettings">保存排序</button></div>
          <article v-for="(category, index) in categories" :key="category.id" class="setting-row">
            <span>{{ category.name }}</span>
            <input v-model.number="category.sortOrder" type="number" :placeholder="String(index + 1)" />
          </article>
        </div>
        <div class="stat-column">
          <section v-for="item in classroomStats" :key="item.label" class="stat-card">
            <strong>{{ item.value }}</strong>
            <span>{{ item.label }}</span>
          </section>
        </div>
      </section>
    </main>
  </div>
</template>

<style scoped>
.classroom-workbench {
  min-height: 760px;
  display: block;
  border-radius: 26px;
  background:
    linear-gradient(90deg, rgba(255, 246, 237, 0.94), rgba(255, 255, 255, 0.96) 22%, #fff),
    #fff;
  border: 1px solid rgba(226, 205, 191, 0.8);
  box-shadow: 0 24px 60px rgba(88, 58, 33, 0.08);
  overflow: hidden;
  color: #211814;
}

.classroom-main {
  min-width: 0;
  padding: 22px 24px 28px;
}

.classroom-breadcrumb {
  height: 42px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
  color: #9a897d;
}

.classroom-breadcrumb div {
  display: flex;
  gap: 10px;
  align-items: center;
}

.classroom-breadcrumb strong {
  color: #211814;
}

.classroom-breadcrumb button,
.soft-button,
.content-row button,
.table-row button {
  border: 1px solid #ead8cb;
  background: #fff;
  color: #5a4639;
  border-radius: 10px;
  padding: 9px 14px;
  font-weight: 700;
  cursor: pointer;
}

.feedback-line {
  margin: 0 0 12px;
  border: 1px solid #ffd1b4;
  background: #fff5ec;
  color: #b84a12;
  border-radius: 12px;
  padding: 12px 14px;
}

.dashboard-strip {
  display: grid;
  grid-template-columns: repeat(7, minmax(92px, 1fr)) minmax(220px, 1.4fr);
  gap: 12px;
  margin: 0 0 18px;
}

.dashboard-strip article,
.hot-rank {
  border: 1px solid #f0ded0;
  border-radius: 14px;
  background: rgba(255,255,255,.9);
  padding: 14px;
  box-shadow: 0 14px 34px rgba(58, 36, 22, 0.05);
}

.dashboard-strip article strong {
  display: block;
  color: #ff5a16;
  font-size: 22px;
  line-height: 1.1;
}

.dashboard-strip article span,
.hot-rank span {
  display: block;
  margin-top: 7px;
  color: #8f7f73;
  font-size: 12px;
}

.hot-rank b {
  color: #33231a;
}

.content-editor-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 292px;
  gap: 24px;
  align-items: start;
}

.marketing-grid {
  display: grid;
  grid-template-columns: minmax(0, .95fr) minmax(420px, 1.05fr);
  gap: 18px;
  align-items: start;
}

.filter-grid {
  display: grid;
  grid-template-columns: 1.2fr 1fr 1fr 1fr auto;
  gap: 10px;
  margin-bottom: 18px;
}

.filter-grid input,
.filter-grid select {
  border: 1px solid #ead7c8;
  border-radius: 12px;
  padding: 11px 12px;
  background: #fff;
  color: #3c2b20;
}

.export-actions {
  display: flex;
  gap: 10px;
  align-items: center;
}

.editor-card,
.panel-card,
.side-card {
  background: rgba(255, 255, 255, 0.96);
  border: 1px solid #f0ded0;
  border-radius: 14px;
  box-shadow: 0 20px 50px rgba(58, 36, 22, 0.06);
}

.editor-card {
  padding: 24px;
}

.editor-heading,
.list-header {
  display: flex;
  justify-content: space-between;
  gap: 16px;
  align-items: flex-start;
  margin-bottom: 22px;
}

.editor-heading h2,
.list-header h2 {
  margin: 0;
  font-size: 21px;
  color: #211814;
}

.editor-heading p {
  margin: 8px 0 0;
  color: #9a897d;
}

.field-row {
  display: grid;
  grid-template-columns: 86px minmax(0, 1fr);
  gap: 18px;
  align-items: center;
  margin-bottom: 18px;
}

.field-row > span,
.stack-field > span {
  color: #3b2c24;
  font-weight: 800;
}

.required > span::before,
.required-title strong::before {
  content: "* ";
  color: #ff4b1a;
}

.field-control,
.suffix-input,
.inline-input {
  position: relative;
  display: flex;
  align-items: center;
}

input,
select,
textarea {
  width: 100%;
  border: 1px solid #ddd7d2;
  border-radius: 8px;
  background: #fff;
  color: #211814;
  padding: 12px 14px;
  font: inherit;
  outline: none;
  transition: border-color .18s ease, box-shadow .18s ease;
}

select[multiple] {
  min-height: 148px;
}

input:focus,
select:focus,
textarea:focus {
  border-color: #ff6a1a;
  box-shadow: 0 0 0 3px rgba(255, 106, 26, .08);
}

.field-control em,
.suffix-input em {
  position: absolute;
  right: 12px;
  color: #9b918b;
  font-style: normal;
}

.type-radio-group {
  display: flex;
  gap: 22px;
  align-items: center;
}

.type-radio-group label {
  display: flex;
  align-items: center;
  gap: 8px;
  color: #4a3a31;
  cursor: pointer;
}

.type-radio-group input,
.category-checks input,
.catalog-picker input {
  width: auto;
  accent-color: #ff5a16;
}

.type-radio-group label.active {
  color: #ff5a16;
}

.editor-section {
  margin-top: 26px;
}

.conversion-config {
  border: 1px dashed #f1c5a7;
  background: linear-gradient(135deg, rgba(255,246,237,.75), rgba(255,255,255,.95));
  border-radius: 14px;
  padding: 16px;
}

.section-title {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: 14px;
}

.section-title strong {
  font-size: 17px;
}

.section-title small,
.section-hint {
  color: #95867d;
}

.section-title i {
  flex: 1;
  height: 1px;
  background: #eee0d6;
}

.media-layout {
  display: grid;
  grid-template-columns: 312px 1fr;
  gap: 28px;
}

.cover-uploader {
  height: 184px;
  border-radius: 10px;
  border: 1px solid #e5dfda;
  background: linear-gradient(135deg, #fafafa, #f1f1f1);
  overflow: hidden;
  position: relative;
  display: grid;
  place-items: center;
  text-align: center;
  color: #806f63;
}

.cover-uploader input {
  position: absolute;
  inset: auto 12px 12px;
  width: calc(100% - 24px);
  background: rgba(255,255,255,.9);
  z-index: 2;
}

.cover-uploader img {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.cover-uploader div {
  display: grid;
  gap: 8px;
}

.cover-uploader div span {
  font-size: 38px;
  color: #6f5b4d;
}

.video-fields {
  display: grid;
  gap: 20px;
  align-content: start;
}

.stack-field {
  display: grid;
  gap: 9px;
}

.field-note {
  color: #b25a22;
  line-height: 1.5;
}

.field-note.neutral {
  color: #8f7f73;
}

.inline-input {
  gap: 10px;
}

.inline-input button {
  flex: 0 0 auto;
  border: 0;
  border-radius: 8px;
  background: #ff5a16;
  color: #fff;
  padding: 12px 18px;
  font-weight: 800;
}

.trial-textarea {
  min-height: 86px;
}

.rich-footer {
  display: flex;
  gap: 16px;
  align-items: center;
  justify-content: space-between;
  padding: 8px 12px;
  color: #8f8178;
}

.category-checks {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 14px 18px;
}

.category-checks label {
  display: flex;
  gap: 8px;
  align-items: center;
  color: #514239;
}

.editor-actions {
  position: sticky;
  bottom: 0;
  margin: 28px -24px -24px;
  padding: 18px 24px;
  display: flex;
  gap: 22px;
  justify-content: center;
  background: rgba(255,255,255,.92);
  backdrop-filter: blur(10px);
  border-top: 1px solid #f1e1d6;
}

.large {
  min-width: 176px;
}

.save-button {
  min-width: 190px;
  border: 0;
  border-radius: 10px;
  background: linear-gradient(135deg, #ff7a1c, #ff4b12);
  color: #fff;
  padding: 12px 24px;
  font-weight: 900;
  box-shadow: 0 16px 28px rgba(255, 91, 22, .22);
  cursor: pointer;
}

.right-settings {
  display: grid;
  gap: 18px;
  position: sticky;
  top: 20px;
}

.side-card {
  padding: 18px;
}

.side-card h3 {
  margin: 0 0 16px;
  font-size: 16px;
}

.side-card .stack-field + .stack-field {
  margin-top: 16px;
}

.switch-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  color: #4a3a31;
  font-weight: 700;
}

.switch-row + .switch-row {
  margin-top: 16px;
}

.switch-row input {
  width: 34px;
  height: 20px;
  accent-color: #ff5a16;
}

.preview-cover {
  position: relative;
  height: 132px;
  border-radius: 9px;
  overflow: hidden;
  background: #f3f3f3;
}

.preview-cover img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  opacity: .82;
}

.preview-cover span {
  position: absolute;
  inset: 0;
  display: grid;
  place-items: center;
  color: #fff;
  font-size: 30px;
  text-shadow: 0 8px 18px rgba(0,0,0,.22);
}

.side-card p {
  margin: 10px 0 0;
  color: #8d7b70;
  font-size: 13px;
  line-height: 1.7;
}

.type-help b {
  display: inline-block;
  border-radius: 6px;
  padding: 2px 6px;
}

.blue { color: #2587d8; background: #eef7ff; }
.green { color: #3f9d52; background: #effaf0; }
.orange { color: #e26a21; background: #fff1e7; }

.mini-list {
  display: grid;
  gap: 10px;
}

.mini-list button {
  border: 0;
  background: #fff8f1;
  border-radius: 10px;
  padding: 8px;
  display: grid;
  grid-template-columns: 50px 1fr;
  gap: 10px;
  text-align: left;
}

.mini-list img {
  width: 50px;
  height: 38px;
  border-radius: 8px;
  object-fit: cover;
}

.mini-list strong,
.mini-list small {
  display: block;
}

.mini-list small {
  color: #9b8271;
  margin-top: 4px;
}

.topic-workspace,
.settings-grid {
  display: grid;
  grid-template-columns: minmax(360px, .85fr) minmax(0, 1.15fr);
  gap: 20px;
  align-items: start;
}

.panel-card {
  padding: 22px;
}

.two-columns,
.switch-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 14px;
  margin-bottom: 14px;
}

.switch-grid {
  grid-template-columns: repeat(4, 1fr);
  padding: 12px;
  background: #fff8f2;
  border-radius: 12px;
}

.content-row {
  display: grid;
  grid-template-columns: 76px 1fr auto auto;
  gap: 14px;
  align-items: center;
  padding: 14px 0;
  border-bottom: 1px solid #f0e1d7;
}

.content-row img {
  width: 76px;
  height: 54px;
  object-fit: cover;
  border-radius: 10px;
}

.content-row strong,
.table-row strong {
  color: #241915;
}

.content-row p,
.table-row p,
.table-row small,
.catalog-box p {
  margin: 5px 0 0;
  color: #8d7c70;
}

.danger {
  color: #d0471d !important;
}

.catalog-box {
  margin-top: 22px;
  border-top: 1px solid #f0e1d7;
  padding-top: 18px;
}

.catalog-picker {
  display: grid;
  gap: 9px;
  max-height: 220px;
  overflow: auto;
  padding: 12px;
  margin: 12px 0;
  background: #fff8f2;
  border-radius: 12px;
}

.catalog-picker label {
  display: flex;
  gap: 8px;
  align-items: center;
}

.catalog-row,
.setting-row {
  display: grid;
  grid-template-columns: 1fr 90px auto;
  gap: 12px;
  align-items: center;
  padding: 10px 0;
}

.compact-save {
  min-width: auto;
  padding: 10px 16px;
}

.table-panel {
  display: grid;
  gap: 0;
}

.table-row {
  display: grid;
  grid-template-columns: 1fr auto auto auto;
  gap: 16px;
  align-items: center;
  padding: 16px 0;
  border-bottom: 1px solid #f0e1d7;
}

.status-pill {
  border-radius: 999px;
  padding: 6px 10px;
  background: #fff3e9;
  color: #d75a1c;
  font-weight: 800;
}

.status-pill.ok {
  background: #effaf0;
  color: #3f9d52;
}

.status-pill.muted {
  background: #f3f3f3;
  color: #8b8b8b;
}

.stat-column {
  display: grid;
  gap: 14px;
}

.stat-card {
  border-radius: 14px;
  background: #fff;
  border: 1px solid #f0ded0;
  padding: 22px;
  display: grid;
  gap: 6px;
}

.stat-card strong {
  color: #ff5a16;
  font-size: 30px;
}

.stat-card span {
  color: #846c5c;
}

@media (max-width: 1280px) {
  .classroom-main {
    padding: 18px;
  }
  .content-editor-grid,
  .topic-workspace,
  .settings-grid {
    grid-template-columns: 1fr;
  }
  .right-settings {
    position: static;
  }
}

@media (max-width: 860px) {
  .field-row,
  .media-layout,
  .two-columns,
  .switch-grid {
    grid-template-columns: 1fr;
  }
  .category-checks {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
  .content-row,
  .table-row {
    grid-template-columns: 1fr;
  }
}
</style>
