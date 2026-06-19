<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const savingId = ref("");
const editorSaving = ref(false);
const imageUploading = ref(false);
const feedback = ref("");
const data = ref({
  materials: [],
  categories: [],
  batches: [],
  tags: [],
  stats: { total: 0, active: 0, inactive: 0, filtered: 0 }
});
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
const qiniuAssetBaseUrl = (import.meta.env.VITE_QINIU_ASSET_BASE || "http://img.tonictea.ipdns.vip").replace(/\/$/, "");

const filters = reactive({
  query: "",
  category: "",
  batch: "",
  tag: "",
  active: ""
});

const editor = reactive({
  open: false,
  id: "",
  name: "",
  imageUrl: "",
  aliasNames: "",
  officialSourceBatch: "",
  category: "",
  natureFlavor: "",
  traditionalDirection: "",
  plainEffectSummary: "",
  suitableFor: "",
  usageSuggestion: "",
  cautions: "",
  notForMedicalClaim: "",
  sortOrder: 1,
  active: true,
  tagsText: ""
});

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const result = await response.json();
  if (!response.ok) {
    throw new Error(result.message || result.Message || "请求失败");
  }
  return result;
}

function normalizeMaterial(item) {
  return {
    id: item.id || item.Id,
    name: item.name || item.Name || "",
    aliasNames: item.aliasNames || item.AliasNames || "",
    officialSourceBatch: item.officialSourceBatch || item.OfficialSourceBatch || "",
    category: item.category || item.Category || "",
    imageUrl: item.imageUrl || item.ImageUrl || "",
    natureFlavor: item.natureFlavor || item.NatureFlavor || "",
    traditionalDirection: item.traditionalDirection || item.TraditionalDirection || "",
    plainEffectSummary: item.plainEffectSummary || item.PlainEffectSummary || "",
    suitableFor: item.suitableFor || item.SuitableFor || "",
    usageSuggestion: item.usageSuggestion || item.UsageSuggestion || "",
    cautions: item.cautions || item.Cautions || "",
    notForMedicalClaim: item.notForMedicalClaim || item.NotForMedicalClaim || "",
    sortOrder: Number(item.sortOrder ?? item.SortOrder ?? 0),
    active: item.active ?? item.Active ?? true,
    updatedAt: item.updatedAt || item.UpdatedAt || "",
    tags: item.tags || item.Tags || []
  };
}

function resolveImageUrl(value) {
  if (!value) return "";
  if (/^(https?:|data:)/i.test(value)) return value;
  const normalizedPath = value.startsWith("/") ? value : `/${value}`;
  return `${qiniuAssetBaseUrl}${normalizedPath}`;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

async function refresh(page = pagination.value.page || 1) {
  loading.value = true;
  try {
    const params = new URLSearchParams();
    params.set("page", String(page));
    params.set("pageSize", String(pagination.value.pageSize || 20));
    if (filters.query.trim()) params.set("query", filters.query.trim());
    if (filters.category) params.set("category", filters.category);
    if (filters.batch) params.set("batch", filters.batch);
    if (filters.tag) params.set("tag", filters.tag);
    if (filters.active !== "") params.set("active", filters.active);

    const result = await api(`/api/admin/food-medicine-materials?${params.toString()}`);
    data.value = {
      materials: (result.materials || result.Materials || []).map(normalizeMaterial),
      categories: result.categories || result.Categories || [],
      batches: result.batches || result.Batches || [],
      tags: result.tags || result.Tags || [],
      stats: result.stats || result.Stats || { total: 0, active: 0, inactive: 0, filtered: 0 }
    };
    const rawPagination = result.pagination || result.Pagination || pagination.value;
    pagination.value = {
      page: Number(rawPagination.page ?? rawPagination.Page ?? 1),
      pageSize: Number(rawPagination.pageSize ?? rawPagination.PageSize ?? 20),
      totalCount: Number(rawPagination.totalCount ?? rawPagination.TotalCount ?? 0),
      totalPages: Number(rawPagination.totalPages ?? rawPagination.TotalPages ?? 0)
    };
  } finally {
    loading.value = false;
  }
}

async function toggleMaterial(material) {
  savingId.value = material.id;
  try {
    await api(`/api/admin/food-medicine-materials/${encodeURIComponent(material.id)}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !material.active })
    });
    setFeedback(!material.active ? "材料已启用" : "材料已停用");
    await refresh();
  } catch (error) {
    setFeedback(error.message || "操作失败");
  } finally {
    savingId.value = "";
  }
}

function openEditor(material) {
  editor.open = true;
  editor.id = material.id;
  editor.name = material.name;
  editor.imageUrl = material.imageUrl || "";
  editor.aliasNames = material.aliasNames || "";
  editor.officialSourceBatch = material.officialSourceBatch || "";
  editor.category = material.category || "";
  editor.natureFlavor = material.natureFlavor || "";
  editor.traditionalDirection = material.traditionalDirection || "";
  editor.plainEffectSummary = material.plainEffectSummary || "";
  editor.suitableFor = material.suitableFor || "";
  editor.usageSuggestion = material.usageSuggestion || "";
  editor.cautions = material.cautions || "";
  editor.notForMedicalClaim = material.notForMedicalClaim || "";
  editor.sortOrder = material.sortOrder || 1;
  editor.active = material.active;
  editor.tagsText = (material.tags || []).join("、");
}

function closeEditor() {
  if (editorSaving.value || imageUploading.value) return;
  editor.open = false;
}

async function saveEditor() {
  if (!editor.id) return;
  editorSaving.value = true;
  try {
    const tags = editor.tagsText
      .split(/[、,，\n]/)
      .map((item) => item.trim())
      .filter(Boolean);
    await api(`/api/admin/food-medicine-materials/${encodeURIComponent(editor.id)}`, {
      method: "PUT",
      body: JSON.stringify({
        name: editor.name,
        imageUrl: editor.imageUrl,
        aliasNames: editor.aliasNames,
        officialSourceBatch: editor.officialSourceBatch,
        category: editor.category,
        natureFlavor: editor.natureFlavor,
        traditionalDirection: editor.traditionalDirection,
        plainEffectSummary: editor.plainEffectSummary,
        suitableFor: editor.suitableFor,
        usageSuggestion: editor.usageSuggestion,
        cautions: editor.cautions,
        notForMedicalClaim: editor.notForMedicalClaim,
        sortOrder: Number(editor.sortOrder || 1),
        active: editor.active,
        tags
      })
    });
    setFeedback("材料资料已保存");
    editor.open = false;
    await refresh();
  } catch (error) {
    setFeedback(error.message || "保存失败");
  } finally {
    editorSaving.value = false;
  }
}

async function uploadMaterialImage(event) {
  const file = event.target.files?.[0];
  event.target.value = "";
  if (!file) return;
  imageUploading.value = true;
  try {
    const formData = new FormData();
    formData.append("file", file);
    formData.append("type", "food-medicine-material");
    const response = await fetch(apiUrl("/api/storage/admin/image"), {
      method: "POST",
      body: formData
    });
    const result = await response.json();
    if (!response.ok) {
      throw new Error(result.message || result.Message || "上传失败");
    }
    editor.imageUrl = result.url || result.Url || "";
    setFeedback("图片已上传");
  } catch (error) {
    setFeedback(error.message || "图片上传失败");
  } finally {
    imageUploading.value = false;
  }
}

function resetFilters() {
  filters.query = "";
  filters.category = "";
  filters.batch = "";
  filters.tag = "";
  filters.active = "";
  refresh(1);
}

const stats = computed(() => data.value.stats || {});

let filterTimer = 0;
watch(
  () => ({ ...filters }),
  () => {
    window.clearTimeout(filterTimer);
    filterTimer = window.setTimeout(() => refresh(1), 280);
  },
  { deep: true }
);

onMounted(() => refresh(1));
</script>

<template>
  <div class="materials-page">
    <CenterToast :message="feedback" />

    <section class="stat-grid">
      <article class="stat-card">
        <span>官方目录</span>
        <strong>{{ stats.total || 0 }}</strong>
        <small>材料总数</small>
      </article>
      <article class="stat-card">
        <span>启用中</span>
        <strong>{{ stats.active || 0 }}</strong>
        <small>可用于前端展示</small>
      </article>
      <article class="stat-card">
        <span>当前筛选</span>
        <strong>{{ stats.filtered || 0 }}</strong>
        <small>命中材料</small>
      </article>
    </section>

    <section class="panel">
      <div class="toolbar">
        <input v-model="filters.query" type="search" placeholder="搜索名称、别名、标签或调理方向" />
        <select v-model="filters.category">
          <option value="">全部分类</option>
          <option v-for="category in data.categories" :key="category" :value="category">{{ category }}</option>
        </select>
        <select v-model="filters.batch">
          <option value="">全部批次</option>
          <option v-for="batch in data.batches" :key="batch" :value="batch">{{ batch }}</option>
        </select>
        <select v-model="filters.tag">
          <option value="">全部标签</option>
          <option v-for="tag in data.tags" :key="tag" :value="tag">{{ tag }}</option>
        </select>
        <select v-model="filters.active">
          <option value="">全部状态</option>
          <option value="true">启用</option>
          <option value="false">停用</option>
        </select>
        <button type="button" class="ghost-button" @click="resetFilters">重置</button>
      </div>

      <div v-if="loading" class="empty">正在加载药食同源材料...</div>
      <div v-else-if="!data.materials.length" class="empty">暂无匹配材料</div>

      <div v-else class="materials-table">
        <div class="table-head">
          <span>材料</span>
          <span>图片</span>
          <span>分类/批次</span>
          <span>食疗说明</span>
          <span>注意事项</span>
          <span>操作</span>
        </div>
        <article v-for="material in data.materials" :key="material.id" class="table-row">
          <div>
            <div class="name-line">
              <strong>{{ material.name }}</strong>
              <em>{{ material.id }}</em>
            </div>
            <p v-if="material.aliasNames" class="muted">别名：{{ material.aliasNames }}</p>
            <p class="muted">性味：{{ material.natureFlavor || "未填写" }}</p>
            <div class="tag-list">
              <span v-for="tag in material.tags" :key="`${material.id}-${tag}`">{{ tag }}</span>
            </div>
          </div>
          <div>
            <div class="material-thumb" :class="{ empty: !material.imageUrl }">
              <img v-if="material.imageUrl" :src="resolveImageUrl(material.imageUrl)" :alt="material.name" />
              <span v-else>{{ material.name.slice(0, 1) }}</span>
            </div>
          </div>
          <div>
            <strong>{{ material.category }}</strong>
            <p class="muted">{{ material.officialSourceBatch }}</p>
            <p class="muted">排序 {{ material.sortOrder }}</p>
          </div>
          <div>
            <p class="direction">{{ material.traditionalDirection }}</p>
            <p>{{ material.plainEffectSummary }}</p>
            <p class="muted">建议：{{ material.usageSuggestion }}</p>
          </div>
          <div>
            <p>{{ material.cautions }}</p>
            <p class="muted">{{ material.notForMedicalClaim }}</p>
          </div>
          <div class="status-cell">
            <span :class="['status-pill', material.active ? 'active' : 'inactive']">
              {{ material.active ? "启用" : "停用" }}
            </span>
            <button type="button" class="ghost-button" @click="openEditor(material)">编辑</button>
            <button
              type="button"
              class="ghost-button"
              :disabled="savingId === material.id"
              @click="toggleMaterial(material)"
            >
              {{ material.active ? "停用" : "启用" }}
            </button>
          </div>
        </article>
      </div>

      <PaginationBar
        v-if="pagination.totalPages > 1"
        :page="pagination.page"
        :page-size="pagination.pageSize"
        :total-count="pagination.totalCount"
        :total-pages="pagination.totalPages"
        @change-page="refresh"
        @change-page-size="(size) => { pagination.pageSize = size; refresh(1); }"
      />
    </section>

    <div v-if="editor.open" class="modal-mask" @click.self="closeEditor">
      <section class="editor-modal">
        <div class="editor-head">
          <div>
            <span>药食同源材料</span>
            <h2>编辑 {{ editor.name }}</h2>
          </div>
          <button type="button" class="ghost-button" @click="closeEditor">关闭</button>
        </div>

        <div class="editor-grid">
          <label>
            <span>材料名称</span>
            <input v-model="editor.name" />
          </label>
          <label>
            <span>来源批次</span>
            <input v-model="editor.officialSourceBatch" />
          </label>
          <label>
            <span>分类</span>
            <input v-model="editor.category" />
          </label>
          <label>
            <span>排序</span>
            <input v-model.number="editor.sortOrder" type="number" min="1" />
          </label>
          <label>
            <span>别名</span>
            <input v-model="editor.aliasNames" placeholder="多个别名可用顿号分隔" />
          </label>
          <label>
            <span>性味</span>
            <input v-model="editor.natureFlavor" />
          </label>

          <div class="image-editor-field wide">
            <span>图片</span>
            <div class="image-editor-row">
              <div class="material-thumb large" :class="{ empty: !editor.imageUrl }">
                <img v-if="editor.imageUrl" :src="resolveImageUrl(editor.imageUrl)" :alt="editor.name" />
                <span v-else>{{ editor.name.slice(0, 1) }}</span>
              </div>
              <div>
                <input v-model="editor.imageUrl" placeholder="/assets/food-medicine-materials/fm-001.png" />
                <label class="ghost-button upload-button">
                  {{ imageUploading ? "上传中..." : "上传图片" }}
                  <input type="file" accept="image/*" :disabled="imageUploading" @change="uploadMaterialImage" />
                </label>
              </div>
            </div>
          </div>

          <label class="wide">
            <span>传统调理方向</span>
            <input v-model="editor.traditionalDirection" />
          </label>
          <label class="wide">
            <span>标签</span>
            <input v-model="editor.tagsText" placeholder="健脾、祛湿、安神" />
          </label>
          <label class="wide">
            <span>功效说明</span>
            <textarea v-model="editor.plainEffectSummary"></textarea>
          </label>
          <label class="wide">
            <span>适合场景</span>
            <textarea v-model="editor.suitableFor"></textarea>
          </label>
          <label class="wide">
            <span>食用建议</span>
            <textarea v-model="editor.usageSuggestion"></textarea>
          </label>
          <label class="wide">
            <span>注意事项</span>
            <textarea v-model="editor.cautions"></textarea>
          </label>
          <label class="wide">
            <span>免责声明</span>
            <input v-model="editor.notForMedicalClaim" />
          </label>
          <label class="check-line wide">
            <input v-model="editor.active" type="checkbox" />
            <span>启用材料</span>
          </label>
        </div>

        <div class="editor-actions">
          <button type="button" class="ghost-button" @click="closeEditor">取消</button>
          <button type="button" class="primary-button" :disabled="editorSaving || imageUploading" @click="saveEditor">
            {{ editorSaving ? "保存中..." : "保存材料" }}
          </button>
        </div>
      </section>
    </div>
  </div>
</template>

<style scoped>
.materials-page {
  display: grid;
  gap: 18px;
}

.stat-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 14px;
}

.stat-card,
.panel {
  border: 1px solid #d9e5eb;
  border-radius: 22px;
  background: rgba(255, 255, 255, 0.9);
  box-shadow: 0 18px 40px rgba(32, 63, 82, 0.08);
}

.stat-card {
  padding: 18px 20px;
}

.stat-card span,
.muted {
  color: #66788a;
  font-size: 13px;
}

.stat-card strong {
  display: block;
  margin-top: 8px;
  color: #08304f;
  font-size: 30px;
  line-height: 1;
}

.stat-card small {
  display: block;
  margin-top: 8px;
  color: #16a085;
  font-weight: 800;
}

.panel {
  padding: 18px;
}

.toolbar {
  display: grid;
  grid-template-columns: minmax(220px, 1.4fr) repeat(4, minmax(120px, 0.7fr)) auto;
  gap: 10px;
  margin-bottom: 16px;
}

input,
select,
textarea,
button {
  border-radius: 14px;
  border: 1px solid #d7e7ec;
  background: #f8fbfc;
  color: #16324f;
  font: inherit;
  font-weight: 700;
}

input,
select,
button {
  height: 42px;
}

input,
select,
textarea {
  padding: 0 12px;
}

textarea {
  min-height: 88px;
  padding-top: 10px;
  line-height: 1.5;
  resize: vertical;
}

button {
  padding: 0 16px;
  cursor: pointer;
}

button:disabled {
  cursor: not-allowed;
  opacity: 0.55;
}

.ghost-button {
  background: #fff;
}

.empty {
  display: grid;
  min-height: 180px;
  place-items: center;
  color: #6d8192;
  font-weight: 800;
}

.materials-table {
  display: grid;
  overflow: hidden;
  border: 1px solid #e2edf2;
  border-radius: 18px;
}

.table-head,
.table-row {
  display: grid;
  grid-template-columns: 1.02fr 112px 0.72fr 1.32fr 1.16fr 118px;
  gap: 14px;
  align-items: start;
}

.table-head {
  padding: 12px 16px;
  background: #edf7f5;
  color: #0f766e;
  font-size: 13px;
  font-weight: 900;
}

.table-row {
  padding: 16px;
  border-top: 1px solid #edf2f5;
}

.name-line {
  display: flex;
  align-items: center;
  gap: 8px;
}

.name-line strong {
  color: #082f49;
  font-size: 18px;
}

.name-line em {
  border-radius: 999px;
  background: #e8f7f4;
  color: #0f766e;
  padding: 3px 8px;
  font-style: normal;
  font-size: 12px;
  font-weight: 900;
}

p {
  margin: 6px 0 0;
  line-height: 1.65;
}

.direction {
  color: #0f766e;
  font-weight: 900;
}

.tag-list {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 10px;
}

.tag-list span {
  border-radius: 999px;
  background: #fff7ed;
  color: #c05621;
  padding: 4px 8px;
  font-size: 12px;
  font-weight: 800;
}

.material-thumb {
  width: 96px;
  height: 68px;
  overflow: hidden;
  border-radius: 14px;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #fff3df, #d8a15f);
  color: #7c3f12;
  font-size: 24px;
  font-weight: 950;
  box-shadow: inset 0 0 0 1px rgba(180, 116, 54, 0.16);
}

.material-thumb.large {
  width: 156px;
  height: 104px;
  border-radius: 18px;
}

.material-thumb img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.status-cell {
  display: grid;
  gap: 10px;
}

.status-pill {
  width: fit-content;
  border-radius: 999px;
  padding: 7px 12px;
  font-weight: 900;
}

.status-pill.active {
  background: #dcfce7;
  color: #15803d;
}

.status-pill.inactive {
  background: #eef2f7;
  color: #64748b;
}

.modal-mask {
  position: fixed;
  inset: 0;
  z-index: 60;
  display: grid;
  place-items: center;
  padding: 28px;
  background: rgba(8, 30, 49, 0.34);
  backdrop-filter: blur(6px);
}

.editor-modal {
  width: min(980px, calc(100vw - 48px));
  max-height: calc(100vh - 56px);
  overflow: auto;
  border: 1px solid #d8e7ec;
  border-radius: 24px;
  background: #fff;
  box-shadow: 0 28px 80px rgba(15, 50, 72, 0.22);
  padding: 22px;
}

.editor-head,
.editor-actions,
.image-editor-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
}

.editor-head {
  margin-bottom: 18px;
}

.editor-head span,
.editor-grid label span,
.image-editor-field > span {
  color: #0f766e;
  font-size: 13px;
  font-weight: 900;
}

.editor-head h2 {
  margin: 4px 0 0;
  color: #082f49;
}

.editor-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 14px;
}

.editor-grid label,
.image-editor-field {
  display: grid;
  gap: 8px;
}

.editor-grid .wide {
  grid-column: 1 / -1;
}

.image-editor-row {
  justify-content: flex-start;
  align-items: flex-start;
}

.image-editor-row > div:last-child {
  flex: 1;
  display: grid;
  gap: 10px;
}

.upload-button {
  width: fit-content;
  display: inline-grid;
  place-items: center;
  position: relative;
  cursor: pointer;
}

.upload-button input {
  position: absolute;
  inset: 0;
  opacity: 0;
  cursor: pointer;
}

.check-line {
  display: flex !important;
  align-items: center;
  gap: 10px;
}

.check-line input {
  width: 18px;
  height: 18px;
}

.editor-actions {
  justify-content: flex-end;
  margin-top: 18px;
}

.primary-button {
  border-color: #0f766e;
  background: #0f766e;
  color: #fff;
}

@media (max-width: 1280px) {
  .toolbar {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .table-head {
    display: none;
  }

  .table-row {
    grid-template-columns: 1fr;
  }
}
</style>
