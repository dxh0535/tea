<script>
export default {
  name: "SearchPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    return props.ctx;
  }
};
</script>

<template>
<div class="phone-shell search-page-shell">
  <section class="record-page-card search-page-card">
    <div class="page-head search-page-head">
      <div>
        <div class="eyebrow">病症搜索</div>
        <h2>找适合你的调理方向</h2>
      </div>
      <button class="ghost small" @click="navigate('/')">返回首页</button>
    </div>

    <div class="search-input-card">
      <svg viewBox="0 0 24 24" aria-hidden="true">
        <path d="M10.5 4a6.5 6.5 0 1 0 3.98 11.64l4.44 4.44 1.41-1.41-4.44-4.44A6.5 6.5 0 0 0 10.5 4Zm0 2a4.5 4.5 0 1 1 0 9 4.5 4.5 0 0 1 0-9Z" />
      </svg>
      <input v-model="searchForm.query" type="search" placeholder="搜索睡眠、脾胃、多梦、舌象等" />
    </div>

    <div v-if="searchHotKeywords.length" class="search-hot-row">
      <span>热门</span>
      <button v-for="item in searchHotKeywords" :key="item.id || item.keyword" type="button" @click="navigateToSearch(item.keyword)">
        {{ item.keyword }}
      </button>
    </div>

    <div v-if="searchLoading" class="empty-box section-empty">正在搜索相关调理方向...</div>
    <div v-else-if="searchError" class="empty-box section-empty">{{ searchError }}</div>
    <div v-else-if="!searchForm.query.trim()" class="empty-box section-empty">输入病症、舌象或调理方向，系统会按“大类 + 二级分类”整理结果。</div>
    <div v-else-if="!searchResults.items.length" class="empty-box section-empty">暂无匹配结果，可换个关键词试试。</div>

    <div v-else class="search-result-list">
      <article v-for="item in searchResults.items" :key="item.secondaryCategoryId" class="search-result-card" @click="openSearchResult(item)">
        <div class="search-result-top">
          <span>{{ item.primaryCategoryName }}</span>
          <em>{{ item.matchReasonLabel }}</em>
        </div>
        <h3>{{ item.secondaryCategoryName }}</h3>
        <p>{{ item.secondaryDescription || item.primaryDescription || "暂无一句话描述，可进入详情查看调理提示。" }}</p>

        <div v-if="item.matchedCommonSymptoms.length || item.matchedExtraSymptoms.length" class="search-match-grid">
          <div v-if="item.matchedCommonSymptoms.length">
            <strong>常见症状</strong>
            <div class="search-chip-row">
              <span v-for="symptom in item.matchedCommonSymptoms.slice(0, 4)" :key="symptom.id">{{ symptom.name }}</span>
            </div>
          </div>
          <div v-if="item.matchedExtraSymptoms.length">
            <strong>附加症状</strong>
            <div class="search-chip-row">
              <span v-for="symptom in item.matchedExtraSymptoms.slice(0, 4)" :key="symptom.id">{{ symptom.name }}</span>
            </div>
          </div>
        </div>
      </article>

      <div v-if="searchResults.pagination.totalPages > 1" class="search-pagination">
        <button type="button" :disabled="searchResults.pagination.page <= 1" @click="performDiseaseSearch(searchResults.pagination.page - 1)">上一页</button>
        <span>第 {{ searchResults.pagination.page }} / {{ searchResults.pagination.totalPages }} 页</span>
        <button type="button" :disabled="searchResults.pagination.page >= searchResults.pagination.totalPages" @click="performDiseaseSearch(searchResults.pagination.page + 1)">下一页</button>
      </div>
    </div>
  </section>
</div>
</template>
