<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../lib/api";

const loading = ref(false);
const saving = ref(false);
const savingSearchKeywords = ref(false);
const feedback = ref("");
const settingsData = ref({
  membershipLevels: [],
  searchHotKeywords: []
});

const categoryOptions = [
  { key: "tea", label: "药膳茶饮" },
  { key: "tonic", label: "药膳滋补" },
  { key: "food", label: "药膳美食" }
];

const levelCards = computed(() =>
  [...(settingsData.value.membershipLevels || [])].sort(
    (left, right) => Number(left.sortOrder || 0) - Number(right.sortOrder || 0)
  )
);
async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

function findDiscount(level, categoryKey) {
  const discounts = level?.discounts || level?.Discounts || [];
  return discounts.find((item) => (item.categoryKey || item.CategoryKey) === categoryKey);
}

function normalizeLevels(levels) {
  return [...levels]
    .map((level, index) => ({
      key: level.key || level.Key,
      label: level.label || level.Label,
      benefits: level.benefits || level.Benefits || "",
      sortOrder: Number(level.sortOrder || level.SortOrder || index + 1),
      discounts: categoryOptions.map((category) => {
        const discount = findDiscount(level, category.key);
        return {
          categoryKey: category.key,
          categoryLabel: category.label,
          discountRate: Number(discount?.discountRate || discount?.DiscountRate || 100)
        };
      })
    }))
    .sort((left, right) => left.sortOrder - right.sortOrder);
}

function normalizeSearchHotKeywords(keywords) {
  return [...(keywords || [])]
    .map((item, index) => ({
      id: item.id || item.Id || "",
      keyword: item.keyword || item.Keyword || "",
      sortOrder: Number(item.sortOrder || item.SortOrder || index + 1),
      active: item.active ?? item.Active ?? true,
      updatedAt: item.updatedAt || item.UpdatedAt || ""
    }))
    .sort((left, right) => left.sortOrder - right.sortOrder);
}

function discountText(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "无折扣";
  return `${(rate / 10).toFixed(rate % 10 === 0 ? 0 : 1)}折`;
}

function discountHint(value) {
  const rate = Number(value || 100);
  if (rate === 100) return "按原价结算";
  return `按原价的 ${rate}% 结算`;
}

function updateDiscount(levelKey, categoryKey, value) {
  const numeric = Math.max(1, Math.min(100, Number(value || 0)));
  settingsData.value = {
    ...settingsData.value,
    membershipLevels: settingsData.value.membershipLevels.map((level) => {
      if (level.key !== levelKey) return level;
      return {
        ...level,
        discounts: level.discounts.map((discount) =>
          discount.categoryKey === categoryKey ? { ...discount, discountRate: numeric } : discount
        )
      };
    })
  };
}

async function refresh() {
  loading.value = true;
  try {
    const [levelsResult, searchResult] = await Promise.all([
      api("/api/admin/membership-levels"),
      api("/api/admin/search-hot-keywords")
    ]);
    settingsData.value = {
      membershipLevels: normalizeLevels(levelsResult.membershipLevels || levelsResult.MembershipLevels || []),
      searchHotKeywords: normalizeSearchHotKeywords(searchResult.keywords || searchResult.Keywords || [])
    };
  } finally {
    loading.value = false;
  }
}

async function saveDiscounts() {
  saving.value = true;
  try {
    const payload = {
      levels: settingsData.value.membershipLevels.map((level) => ({
        key: level.key,
        label: level.label,
        benefits: level.benefits,
        sortOrder: level.sortOrder,
        discounts: level.discounts.map((discount) => ({
          categoryKey: discount.categoryKey,
          categoryLabel: discount.categoryLabel,
          discountRate: discount.discountRate
        }))
      }))
    };

    const result = await api("/api/admin/membership-levels", {
      method: "POST",
      body: JSON.stringify(payload)
    });

    settingsData.value = {
      ...settingsData.value,
      membershipLevels: normalizeLevels(result.membershipLevels || result.MembershipLevels || [])
    };

    setFeedback("等级折扣配置已保存");
  } finally {
    saving.value = false;
  }
}

function addSearchKeyword() {
  const nextSortOrder = Math.max(0, ...settingsData.value.searchHotKeywords.map((item) => Number(item.sortOrder || 0))) + 1;
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: [
      ...settingsData.value.searchHotKeywords,
      {
        id: "",
        keyword: "",
        sortOrder: nextSortOrder,
        active: true
      }
    ]
  };
}

function updateSearchKeyword(index, patch) {
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: settingsData.value.searchHotKeywords.map((item, itemIndex) =>
      itemIndex === index ? { ...item, ...patch } : item
    )
  };
}

function removeSearchKeyword(index) {
  settingsData.value = {
    ...settingsData.value,
    searchHotKeywords: settingsData.value.searchHotKeywords.filter((_, itemIndex) => itemIndex !== index)
  };
}

async function saveSearchKeywords() {
  savingSearchKeywords.value = true;
  try {
    const result = await api("/api/admin/search-hot-keywords", {
      method: "POST",
      body: JSON.stringify({
        keywords: settingsData.value.searchHotKeywords.map((item, index) => ({
          id: item.id || null,
          keyword: item.keyword,
          sortOrder: Number(item.sortOrder || index + 1),
          active: Boolean(item.active)
        }))
      })
    });

    settingsData.value = {
      ...settingsData.value,
      searchHotKeywords: normalizeSearchHotKeywords(result.keywords || result.Keywords || [])
    };
    setFeedback("搜索热门词已保存");
  } finally {
    savingSearchKeywords.value = false;
  }
}

onMounted(refresh);
</script>

<template>
  <div class="system-settings-page">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">系统设置</div>
        <h2>等级折扣配置</h2>
        <p>统一设置不同会员等级在各商品品类下的优惠折扣，保存后会同步影响顾问端报价、订单金额以及支付与发货留痕。</p>
      </div>

      <div class="hero-actions">
        <button class="ghost" :disabled="loading" @click="refresh">{{ loading ? "加载中..." : "刷新配置" }}</button>
        <button class="primary" :disabled="saving" @click="saveDiscounts">{{ saving ? "保存中..." : "保存折扣配置" }}</button>
      </div>

      <div v-if="feedback" class="feedback">{{ feedback }}</div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员等级规则</div>
          <h3>按品类设定优惠折扣</h3>
        </div>
      </div>

      <div class="level-grid">
        <article v-for="level in levelCards" :key="level.key" class="level-card">
          <div class="level-head">
            <div>
              <div class="level-name">{{ level.label }}</div>
              <div class="level-benefit">{{ level.benefits }}</div>
            </div>
            <span class="status-chip">{{ level.sortOrder }} 级</span>
          </div>

          <div class="discount-grid">
            <label v-for="discount in level.discounts" :key="`${level.key}-${discount.categoryKey}`" class="discount-row">
              <div>
                <span>{{ discount.categoryLabel }}</span>
                <small>{{ discountHint(discount.discountRate) }}</small>
              </div>
              <div class="discount-input">
                <input
                  :value="discount.discountRate"
                  type="number"
                  min="1"
                  max="100"
                  @input="updateDiscount(level.key, discount.categoryKey, $event.target.value)"
                />
                <em>{{ discountText(discount.discountRate) }}</em>
              </div>
            </label>
          </div>
        </article>
      </div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">会员端搜索</div>
          <h3>搜索热门词</h3>
          <p>维护会员端搜索页展示的快捷热门词，停用后会员端不再显示。</p>
        </div>
        <div class="panel-actions">
          <button class="ghost" type="button" @click="addSearchKeyword">新增热门词</button>
          <button class="primary" type="button" :disabled="savingSearchKeywords" @click="saveSearchKeywords">
            {{ savingSearchKeywords ? "保存中..." : "保存热门词" }}
          </button>
        </div>
      </div>

      <div class="keyword-list">
        <article v-for="(item, index) in settingsData.searchHotKeywords" :key="`${item.id || 'new'}-${index}`" class="keyword-row">
          <label>
            <span>热门词</span>
            <input
              :value="item.keyword"
              maxlength="30"
              placeholder="例如：睡眠"
              @input="updateSearchKeyword(index, { keyword: $event.target.value })"
            />
          </label>
          <label>
            <span>排序</span>
            <input
              :value="item.sortOrder"
              type="number"
              min="1"
              @input="updateSearchKeyword(index, { sortOrder: Number($event.target.value || 1) })"
            />
          </label>
          <label class="keyword-toggle">
            <span>启用</span>
            <input
              type="checkbox"
              :checked="item.active"
              @change="updateSearchKeyword(index, { active: $event.target.checked })"
            />
          </label>
          <button class="ghost danger" type="button" @click="removeSearchKeyword(index)">删除</button>
        </article>

        <div v-if="!settingsData.searchHotKeywords.length" class="empty-box">暂无热门词，点击“新增热门词”开始配置。</div>
      </div>
    </section>
  </div>
</template>

<style scoped>
.system-settings-page,
.level-grid,
.discount-grid,
.keyword-list {
  display: grid;
  gap: 16px;
}

.hero-card,
.panel-card,
.level-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.14);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card,
.level-card {
  padding: 22px;
}

.hero-card {
  display: grid;
  gap: 16px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.08), transparent 30%),
    linear-gradient(160deg, rgba(255, 255, 255, 0.96), rgba(248, 250, 252, 0.96));
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-card h2,
.panel-head h3 {
  margin: 8px 0 10px;
  color: #0f172a;
}

.hero-card h2 {
  font-size: 32px;
}

.hero-card p,
.level-benefit,
.discount-row small,
.feedback {
  color: #64748b;
  line-height: 1.7;
}

.hero-actions,
.panel-actions,
.panel-head,
.level-head,
.discount-row,
.keyword-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.panel-actions {
  align-items: center;
}

button {
  border: none;
  border-radius: 16px;
  padding: 12px 16px;
  font-size: 15px;
  font-weight: 800;
  cursor: pointer;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.ghost {
  background: #ffffff;
  color: #334155;
  border: 1px solid #dbe2ea;
}

.danger {
  color: #b91c1c;
  border-color: #fecaca;
  background: #fff7f7;
}

.feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 700;
}

.level-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.level-card {
  display: grid;
  gap: 16px;
  background:
    radial-gradient(circle at top right, rgba(219, 234, 254, 0.44), transparent 26%),
    linear-gradient(180deg, #ffffff, #f8fbff);
}

.level-name {
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.status-chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 36px;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 800;
  background: #dcfce7;
  color: #166534;
}

.discount-row {
  padding: 14px 16px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.discount-row span {
  display: block;
  color: #0f172a;
  font-weight: 800;
}

.discount-input {
  display: flex;
  align-items: center;
  gap: 10px;
}

input {
  width: 92px;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 10px 12px;
  background: #ffffff;
  color: #0f172a;
  font-size: 15px;
}

.keyword-row {
  align-items: center;
  padding: 14px 16px;
  border-radius: 20px;
  border: 1px solid #e2e8f0;
  background:
    radial-gradient(circle at 92% 20%, rgba(187, 247, 208, 0.34), transparent 24%),
    #f8fafc;
}

.keyword-row label {
  display: grid;
  gap: 8px;
  color: #64748b;
  font-weight: 800;
}

.keyword-row label:first-child {
  flex: 1;
}

.keyword-row label:first-child input {
  width: 100%;
}

.keyword-toggle {
  align-items: center;
  justify-items: center;
}

.keyword-toggle input {
  width: 22px;
  height: 22px;
  accent-color: #0f766e;
}

.empty-box {
  padding: 18px;
  border-radius: 18px;
  background: #f8fafc;
  color: #64748b;
  font-weight: 800;
  text-align: center;
}

.discount-input em {
  color: #0f766e;
  font-style: normal;
  font-weight: 800;
}

@media (max-width: 1100px) {
  .level-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 760px) {
  .hero-actions,
  .panel-head,
  .level-head,
  .discount-row {
    flex-direction: column;
    align-items: flex-start;
  }
}
</style>
