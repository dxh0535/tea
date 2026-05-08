<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const saving = ref(false);
const feedbackMessage = ref("");
const managementData = ref({
  categories: [],
  items: [],
  stats: { totalCount: 0, activeCount: 0, featuredCount: 0 }
});
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const filters = reactive({
  query: "",
  primaryCategoryId: "",
  secondaryCategoryId: "",
  active: "",
  featured: ""
});

const dialog = reactive({
  open: false,
  error: ""
});

const form = reactive({
  id: "",
  primaryCategoryId: "",
  secondaryCategoryId: "",
  commonSymptomIds: [],
  extraSymptomIds: [],
  anonymousName: "",
  ageRange: "",
  cycleText: "",
  title: "",
  coverImageUrl: "",
  videoUrl: "",
  sortOrder: "",
  featured: true,
  active: true
});

const categories = computed(() => managementData.value.categories || []);
const selectedPrimary = computed(() => categories.value.find((item) => item.id === form.primaryCategoryId) || null);
const selectedSecondary = computed(
  () => selectedPrimary.value?.children?.find((item) => item.id === form.secondaryCategoryId) || null
);
const filterSecondaryOptions = computed(() => {
  if (!filters.primaryCategoryId) {
    return categories.value.flatMap((item) => item.children || []);
  }
  return categories.value.find((item) => item.id === filters.primaryCategoryId)?.children || [];
});

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = response.status === 204 ? null : await response.json();
  if (!response.ok) {
    throw new Error(data?.message || data?.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedbackMessage.value = message;
  window.setTimeout(() => {
    if (feedbackMessage.value === message) feedbackMessage.value = "";
  }, 1800);
}

function buildQuery() {
  const params = new URLSearchParams({
    page: String(pagination.value.page || 1),
    pageSize: String(pagination.value.pageSize || 20)
  });
  Object.entries(filters).forEach(([key, value]) => {
    if (value !== "" && value !== null && value !== undefined) {
      params.set(key, value);
    }
  });
  return params.toString();
}

async function loadData(page = pagination.value.page) {
  loading.value = true;
  pagination.value.page = page;
  try {
    const result = await api(`/api/admin/customer-feedbacks?${buildQuery()}`);
    managementData.value = {
      categories: result.categories || result.Categories || [],
      items: result.items || result.Items || [],
      stats: result.stats || result.Stats || { totalCount: 0, activeCount: 0, featuredCount: 0 }
    };
    pagination.value = result.pagination || result.Pagination || pagination.value;
  } catch (error) {
    setFeedback(error.message || "加载失败");
  } finally {
    loading.value = false;
  }
}

function resetForm() {
  Object.assign(form, {
    id: "",
    primaryCategoryId: categories.value[0]?.id || "",
    secondaryCategoryId: categories.value[0]?.children?.[0]?.id || "",
    commonSymptomIds: [],
    extraSymptomIds: [],
    anonymousName: "",
    ageRange: "",
    cycleText: "",
    title: "",
    coverImageUrl: "",
    videoUrl: "",
    sortOrder: "",
    featured: true,
    active: true
  });
  dialog.error = "";
}

function openCreateDialog() {
  resetForm();
  dialog.open = true;
}

function openEditDialog(item) {
  resetForm();
  Object.assign(form, {
    id: item.id,
    primaryCategoryId: item.primaryCategoryId || "",
    secondaryCategoryId: item.secondaryCategoryId || "",
    commonSymptomIds: [...(item.commonSymptomIds || [])],
    extraSymptomIds: [...(item.extraSymptomIds || [])],
    anonymousName: item.anonymousName || "",
    ageRange: item.ageRange || "",
    cycleText: item.cycleText || "",
    title: item.title || "",
    coverImageUrl: item.coverImageUrl || "",
    videoUrl: item.videoUrl || "",
    sortOrder: item.sortOrder || "",
    featured: Boolean(item.featured),
    active: Boolean(item.active)
  });
  dialog.open = true;
}

function closeDialog() {
  dialog.open = false;
  dialog.error = "";
}

function updatePrimaryCategory() {
  const firstSecondary = selectedPrimary.value?.children?.[0]?.id || "";
  form.secondaryCategoryId = firstSecondary;
  form.commonSymptomIds = [];
  form.extraSymptomIds = [];
}

function updateSecondaryCategory() {
  form.commonSymptomIds = [];
  form.extraSymptomIds = [];
}

function buildPayload() {
  return {
    primaryCategoryId: form.primaryCategoryId,
    secondaryCategoryId: form.secondaryCategoryId,
    commonSymptomIds: form.commonSymptomIds,
    extraSymptomIds: form.extraSymptomIds,
    anonymousName: form.anonymousName,
    ageRange: form.ageRange,
    directionText: "",
    cycleText: form.cycleText,
    title: form.title,
    summary: "",
    content: "",
    effectTags: "",
    coverImageUrl: form.coverImageUrl,
    videoUrl: form.videoUrl,
    sortOrder: form.sortOrder ? Number(form.sortOrder) : null,
    featured: form.featured,
    active: form.active
  };
}

async function saveFeedback() {
  saving.value = true;
  dialog.error = "";
  try {
    if (form.id) {
      await api(`/api/admin/customer-feedbacks/${encodeURIComponent(form.id)}`, {
        method: "PUT",
        body: JSON.stringify(buildPayload())
      });
      setFeedback("反馈精选已更新");
    } else {
      await api("/api/admin/customer-feedbacks", {
        method: "POST",
        body: JSON.stringify(buildPayload())
      });
      setFeedback("反馈精选已新增");
    }
    closeDialog();
    await loadData();
  } catch (error) {
    dialog.error = error.message || "保存失败";
  } finally {
    saving.value = false;
  }
}

async function toggleFeedback(item) {
  try {
    await api(`/api/admin/customer-feedbacks/${encodeURIComponent(item.id)}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !item.active })
    });
    setFeedback(item.active ? "已停用" : "已启用");
    await loadData();
  } catch (error) {
    setFeedback(error.message || "操作失败");
  }
}

async function deleteFeedback(item) {
  if (!window.confirm(`确定删除「${item.title}」吗？`)) return;
  try {
    await api(`/api/admin/customer-feedbacks/${encodeURIComponent(item.id)}`, { method: "DELETE" });
    setFeedback("已删除");
    await loadData();
  } catch (error) {
    setFeedback(error.message || "删除失败");
  }
}

function resetFilters() {
  Object.assign(filters, { query: "", primaryCategoryId: "", secondaryCategoryId: "", active: "", featured: "" });
  loadData(1);
}

function formatDate(value) {
  if (!value) return "--";
  return new Date(value).toLocaleString("zh-CN", { hour12: false });
}

watch(
  () => filters.primaryCategoryId,
  () => {
    filters.secondaryCategoryId = "";
  }
);

onMounted(() => loadData(1));
</script>

<template>
  <div class="feedback-page">
    <CenterToast :message="feedbackMessage" />

    <section class="feedback-hero">
      <div>
        <div class="section-kicker">运营案例</div>
        <h2>客户反馈精选</h2>
        <p>手工录入已脱敏案例，关联病症方向后可展示到会员端搜索详情页。</p>
      </div>
      <button class="primary-btn" @click="openCreateDialog">新增反馈</button>
    </section>

    <section class="stats-grid">
      <article>
        <span>反馈总数</span>
        <strong>{{ managementData.stats.totalCount || 0 }}</strong>
      </article>
      <article>
        <span>已启用</span>
        <strong>{{ managementData.stats.activeCount || 0 }}</strong>
      </article>
      <article>
        <span>精选展示</span>
        <strong>{{ managementData.stats.featuredCount || 0 }}</strong>
      </article>
    </section>

    <section class="filter-panel">
      <input v-model="filters.query" placeholder="搜索标题、匿名标签、效果标签、症状" @keyup.enter="loadData(1)" />
      <select v-model="filters.primaryCategoryId">
        <option value="">全部调理大类</option>
        <option v-for="category in categories" :key="category.id" :value="category.id">{{ category.name }}</option>
      </select>
      <select v-model="filters.secondaryCategoryId">
        <option value="">全部二级分类</option>
        <option v-for="child in filterSecondaryOptions" :key="child.id" :value="child.id">{{ child.name }}</option>
      </select>
      <select v-model="filters.active">
        <option value="">全部状态</option>
        <option value="true">已启用</option>
        <option value="false">已停用</option>
      </select>
      <select v-model="filters.featured">
        <option value="">全部精选</option>
        <option value="true">精选</option>
        <option value="false">非精选</option>
      </select>
      <button class="ghost-btn" @click="loadData(1)">筛选</button>
      <button class="ghost-btn" @click="resetFilters">重置</button>
    </section>

    <section class="feedback-list">
      <article v-for="item in managementData.items" :key="item.id" class="feedback-row">
        <div class="feedback-main">
          <div class="feedback-title-line">
            <h3>{{ item.title }}</h3>
            <span :class="['status-pill', item.active ? 'on' : 'off']">{{ item.active ? "已启用" : "已停用" }}</span>
            <span v-if="item.featured" class="status-pill featured">精选</span>
          </div>
          <div class="feedback-meta">
            <span>{{ item.anonymousName }}</span>
            <span>{{ item.ageRange || "年龄未填" }}</span>
            <span>{{ item.primaryCategoryName }} / {{ item.secondaryCategoryName }}</span>
            <span>{{ item.cycleText || "周期未填" }}</span>
          </div>
          <div class="tag-line">
            <span v-for="symptom in item.commonSymptomNames" :key="`common-${symptom}`">常见：{{ symptom }}</span>
            <span v-for="symptom in item.extraSymptomNames" :key="`extra-${symptom}`">附加：{{ symptom }}</span>
          </div>
        </div>
        <div class="feedback-side">
          <strong>排序 {{ item.sortOrder || "--" }}</strong>
          <small>更新 {{ formatDate(item.updatedAt) }}</small>
          <button class="ghost-btn" @click="openEditDialog(item)">编辑</button>
          <button class="ghost-btn" @click="toggleFeedback(item)">{{ item.active ? "停用" : "启用" }}</button>
          <button class="danger-btn" @click="deleteFeedback(item)">删除</button>
        </div>
      </article>
      <div v-if="!loading && managementData.items.length === 0" class="empty-card">暂无客户反馈精选。</div>
    </section>

    <PaginationBar
      :page="pagination.page"
      :page-size="pagination.pageSize"
      :total-count="pagination.totalCount"
      :total-pages="pagination.totalPages"
      @page-change="loadData"
      @page-size-change="(size) => { pagination.pageSize = size; loadData(1); }"
    />

    <div v-if="dialog.open" class="modal-mask">
      <section class="modal-card">
        <div class="modal-head">
          <div>
            <div class="section-kicker">客户反馈精选</div>
            <h2>{{ form.id ? "编辑反馈" : "新增反馈" }}</h2>
          </div>
          <button class="ghost-btn" @click="closeDialog">关闭</button>
        </div>

        <div class="form-grid">
          <label>
            调理大类
            <select v-model="form.primaryCategoryId" @change="updatePrimaryCategory">
              <option v-for="category in categories" :key="category.id" :value="category.id">{{ category.name }}</option>
            </select>
          </label>
          <label>
            二级分类
            <select v-model="form.secondaryCategoryId" @change="updateSecondaryCategory">
              <option v-for="child in selectedPrimary?.children || []" :key="child.id" :value="child.id">{{ child.name }}</option>
            </select>
          </label>
          <label>
            匿名客户标签
            <input v-model="form.anonymousName" placeholder="例如：32岁女士 / 睡眠调理用户" />
          </label>
          <label>
            年龄段
            <input v-model="form.ageRange" placeholder="例如：30-35岁" />
          </label>
          <label>
            调理周期
            <input v-model="form.cycleText" placeholder="例如：14天 / 1个月" />
          </label>
          <label>
            排序
            <input v-model="form.sortOrder" type="number" placeholder="不填自动排到最后" />
          </label>
          <label class="wide">
            反馈标题
            <input v-model="form.title" placeholder="例如：从夜间易醒到睡眠更踏实" />
          </label>
          <label>
            展示图片地址
            <input v-model="form.coverImageUrl" placeholder="脱敏图片 URL，可为空" />
          </label>
          <label>
            展示视频地址
            <input v-model="form.videoUrl" placeholder="脱敏视频 URL，可为空" />
          </label>
        </div>

        <div class="symptom-picker" v-if="selectedSecondary">
          <div>
            <h3>关联常见症状</h3>
            <label v-for="symptom in selectedSecondary.commonSymptoms || []" :key="symptom.id">
              <input v-model="form.commonSymptomIds" type="checkbox" :value="symptom.id" />
              {{ symptom.name }}
            </label>
          </div>
          <div>
            <h3>关联附加症状</h3>
            <label v-for="symptom in selectedSecondary.extraSymptoms || []" :key="symptom.id">
              <input v-model="form.extraSymptomIds" type="checkbox" :value="symptom.id" />
              {{ symptom.name }}
            </label>
          </div>
        </div>

        <div class="switch-line">
          <label><input v-model="form.featured" type="checkbox" /> 标记为精选</label>
          <label><input v-model="form.active" type="checkbox" /> 启用展示</label>
        </div>

        <p v-if="dialog.error" class="dialog-error">{{ dialog.error }}</p>
        <div class="modal-actions">
          <button class="ghost-btn" @click="closeDialog">取消</button>
          <button class="primary-btn" :disabled="saving" @click="saveFeedback">{{ saving ? "保存中..." : "保存反馈" }}</button>
        </div>
      </section>
    </div>
  </div>
</template>

<style scoped>
.feedback-page {
  display: grid;
  gap: 20px;
}

.feedback-hero,
.filter-panel,
.feedback-list,
.modal-card,
.empty-card {
  border: 1px solid #dce8ec;
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  box-shadow: 0 18px 42px rgba(23, 67, 78, 0.08);
}

.feedback-hero {
  display: flex;
  justify-content: space-between;
  gap: 20px;
  align-items: center;
  padding: 26px 30px;
}

.section-kicker {
  color: #087c68;
  font-weight: 800;
}

h2,
h3,
p {
  margin: 0;
}

.feedback-hero h2 {
  margin: 8px 0;
  color: #061733;
  font-size: 34px;
}

.feedback-hero p,
.feedback-row p,
.feedback-meta,
.feedback-side small {
  color: #5f7086;
}

.stats-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 16px;
}

.stats-grid article {
  padding: 20px 24px;
  border-radius: 24px;
  background: linear-gradient(135deg, #f5fbf8, #fff);
  border: 1px solid #dcefe7;
}

.stats-grid span,
.feedback-side small {
  display: block;
  font-size: 14px;
}

.stats-grid strong {
  display: block;
  margin-top: 8px;
  color: #06203f;
  font-size: 30px;
}

.filter-panel {
  display: grid;
  grid-template-columns: minmax(220px, 1.5fr) repeat(4, minmax(150px, 1fr)) auto auto;
  gap: 12px;
  padding: 20px;
}

input,
select,
textarea {
  width: 100%;
  box-sizing: border-box;
  border: 1px solid #d7e2e8;
  border-radius: 16px;
  background: #f8fafc;
  color: #061733;
  font: inherit;
  padding: 13px 15px;
}

input[type="checkbox"] {
  width: auto;
  padding: 0;
}

textarea {
  resize: vertical;
}

.primary-btn,
.ghost-btn,
.danger-btn {
  border: 0;
  border-radius: 16px;
  padding: 13px 18px;
  font-weight: 800;
  cursor: pointer;
}

.primary-btn {
  background: linear-gradient(135deg, #16b98d, #0b7d72);
  color: #fff;
  box-shadow: 0 14px 30px rgba(16, 137, 118, 0.22);
}

.ghost-btn {
  border: 1px solid #d7e2e8;
  background: #f8fafc;
  color: #19324f;
}

.danger-btn {
  background: #fff1f0;
  color: #c82020;
}

.feedback-list {
  display: grid;
  gap: 14px;
  padding: 18px;
}

.feedback-row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 180px;
  gap: 18px;
  padding: 20px;
  border: 1px solid #e5edf1;
  border-radius: 24px;
  background: #fff;
}

.feedback-title-line {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  align-items: center;
  margin-bottom: 8px;
}

.feedback-title-line h3 {
  color: #061733;
  font-size: 24px;
}

.status-pill {
  padding: 6px 10px;
  border-radius: 999px;
  background: #edf4f7;
  color: #496278;
  font-size: 13px;
  font-weight: 800;
}

.status-pill.on,
.status-pill.featured {
  background: #dcfce9;
  color: #087c68;
}

.status-pill.off {
  background: #fff1f0;
  color: #c82020;
}

.feedback-meta,
.tag-line {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 12px;
}

.feedback-meta span,
.tag-line span {
  padding: 6px 10px;
  border-radius: 999px;
  background: #f3f7f9;
  font-weight: 700;
}

.tag-line span {
  background: #ecfbf3;
  color: #087c68;
}

.feedback-side {
  display: grid;
  gap: 10px;
  align-content: start;
}

.empty-card {
  padding: 42px;
  text-align: center;
  color: #6b7c8f;
}

.modal-mask {
  position: fixed;
  inset: 0;
  z-index: 40;
  display: grid;
  place-items: center;
  padding: 28px;
  background: rgba(6, 23, 51, 0.42);
}

.modal-card {
  width: min(1040px, 96vw);
  max-height: 88vh;
  overflow: auto;
  padding: 28px;
}

.modal-head,
.modal-actions,
.switch-line {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
}

.modal-head h2 {
  margin-top: 6px;
  color: #061733;
  font-size: 30px;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
  margin-top: 22px;
}

.form-grid label {
  display: grid;
  gap: 8px;
  color: #233a56;
  font-weight: 800;
}

.form-grid .wide {
  grid-column: 1 / -1;
}

.symptom-picker {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 18px;
  margin-top: 18px;
}

.symptom-picker > div {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  align-content: flex-start;
  padding: 16px;
  border: 1px solid #e1edf2;
  border-radius: 20px;
  background: #fbfefd;
}

.symptom-picker h3 {
  width: 100%;
  color: #087c68;
}

.symptom-picker label,
.switch-line label {
  display: inline-flex;
  gap: 8px;
  align-items: center;
  font-weight: 800;
}

.switch-line {
  justify-content: flex-start;
  margin-top: 18px;
}

.dialog-error {
  margin-top: 14px;
  color: #c82020;
  font-weight: 800;
}

.modal-actions {
  justify-content: flex-end;
  margin-top: 20px;
}

@media (max-width: 980px) {
  .filter-panel,
  .feedback-row,
  .form-grid,
  .symptom-picker {
    grid-template-columns: 1fr;
  }

  .stats-grid {
    grid-template-columns: 1fr;
  }
}
</style>
