<script setup>
import { computed } from "vue";

const props = defineProps({
  page: { type: Number, default: 1 },
  pageSize: { type: Number, default: 20 },
  totalCount: { type: Number, default: 0 },
  totalPages: { type: Number, default: 0 },
  pageSizeOptions: { type: Array, default: () => [10, 20, 50] }
});

const emit = defineEmits(["change-page", "change-page-size"]);

const safePage = computed(() => Math.max(1, Number(props.page || 1)));
const safePageSize = computed(() => Math.max(1, Number(props.pageSize || 20)));
const safeTotalCount = computed(() => Math.max(0, Number(props.totalCount || 0)));
const safeTotalPages = computed(() =>
  Math.max(0, Number(props.totalPages || (safeTotalCount.value > 0 ? Math.ceil(safeTotalCount.value / safePageSize.value) : 0)))
);

const pageNumbers = computed(() => {
  if (safeTotalPages.value <= 0) return [];

  const pages = new Set([1, safePage.value - 1, safePage.value, safePage.value + 1, safeTotalPages.value]);
  return [...pages].filter((item) => item >= 1 && item <= safeTotalPages.value).sort((left, right) => left - right);
});

function changePage(nextPage) {
  if (nextPage < 1 || nextPage > safeTotalPages.value || nextPage === safePage.value) return;
  emit("change-page", nextPage);
}

function changePageSize(event) {
  emit("change-page-size", Number(event.target.value || 20));
}
</script>

<template>
  <div class="pagination-bar">
    <div class="pagination-summary">
      <span>共 {{ safeTotalCount }} 条</span>
      <span>第 {{ safePage }} / {{ Math.max(safeTotalPages, 1) }} 页</span>
    </div>

    <div class="pagination-actions">
      <label class="page-size-box">
        <span>每页</span>
        <select :value="safePageSize" @change="changePageSize">
          <option v-for="option in pageSizeOptions" :key="option" :value="option">{{ option }}</option>
        </select>
      </label>

      <button type="button" class="ghost small" :disabled="safePage <= 1 || safeTotalPages <= 0" @click="changePage(safePage - 1)">
        上一页
      </button>

      <div class="page-number-list">
        <button
          v-for="number in pageNumbers"
          :key="number"
          type="button"
          :class="['page-number', { active: number === safePage }]"
          :disabled="number === safePage"
          @click="changePage(number)"
        >
          {{ number }}
        </button>
      </div>

      <button
        type="button"
        class="ghost small"
        :disabled="safeTotalPages <= 0 || safePage >= safeTotalPages"
        @click="changePage(safePage + 1)"
      >
        下一页
      </button>
    </div>
  </div>
</template>

<style scoped>
.pagination-bar,
.pagination-actions,
.pagination-summary,
.page-number-list {
  display: flex;
  align-items: center;
}

.pagination-bar {
  justify-content: space-between;
  gap: 16px;
  margin-top: 18px;
  padding-top: 18px;
  border-top: 1px solid rgba(148, 163, 184, 0.16);
  flex-wrap: wrap;
}

.pagination-summary,
.pagination-actions,
.page-size-box {
  gap: 12px;
}

.pagination-summary span,
.page-size-box span {
  color: #64748b;
  font-size: 14px;
}

.page-size-box {
  display: inline-flex;
  align-items: center;
}

select {
  border: 1px solid rgba(148, 163, 184, 0.28);
  background: rgba(248, 250, 252, 0.94);
  border-radius: 14px;
  padding: 8px 12px;
  font: inherit;
}

button {
  border: none;
  border-radius: 14px;
  font: inherit;
  font-weight: 800;
  cursor: pointer;
}

.ghost {
  color: #334155;
  background: #ffffff;
  border: 1px solid rgba(148, 163, 184, 0.24);
}

.small {
  padding: 10px 14px;
}

.page-number-list {
  gap: 8px;
}

.page-number {
  min-width: 40px;
  padding: 10px 12px;
  color: #334155;
  background: rgba(248, 250, 252, 0.94);
  border: 1px solid rgba(148, 163, 184, 0.22);
}

.page-number.active {
  color: #ffffff;
  background: linear-gradient(135deg, #10233f, #0f8f79);
}

button:disabled,
select:disabled {
  cursor: not-allowed;
  opacity: 0.55;
}

@media (max-width: 960px) {
  .pagination-bar {
    align-items: stretch;
  }

  .pagination-actions {
    flex-wrap: wrap;
  }
}
</style>
