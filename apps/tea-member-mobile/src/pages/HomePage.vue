<script>
export default {
  name: "HomePage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    return {
      ...props.ctx,
      showHomeRecommendedProducts: false
    };
  }
};
</script>

<template>
<div class="phone-shell home-shell">
  <section class="home-therapy-hero">
    <div class="home-leaf-art" aria-hidden="true"></div>
    <div class="home-therapy-kicker">食疗养生</div>
    <h1>能调理什么</h1>
    <p>按症状或按脏腑，快速找到适合的调理方向</p>

    <button class="home-search-bar therapy-search" type="button" @click="navigateToSearch()">
      <svg viewBox="0 0 24 24" aria-hidden="true">
        <path d="M10.5 4a6.5 6.5 0 1 0 3.98 11.64l4.44 4.44 1.41-1.41-4.44-4.44A6.5 6.5 0 0 0 10.5 4Zm0 2a4.5 4.5 0 1 1 0 9 4.5 4.5 0 0 1 0-9Z" />
      </svg>
      <span>搜索症状 / 脏腑 / 调理方向</span>
    </button>

    <div v-if="searchHotKeywords.length" class="home-hot-strip">
      <strong>热门推荐</strong>
      <button v-for="item in searchHotKeywords.slice(0, 12)" :key="item.id || item.keyword" type="button" @click="navigateToSearch(item.keyword)">
        {{ item.keyword }}
      </button>
    </div>
  </section>

  <section v-if="homeCommonDiseaseSection.items.length" class="home-viscera-card home-common-card">
    <div class="home-viscera-head">
      <div>
        <strong>按常见病症找</strong>
        <span>从常见表现入手，快速找到调理方向</span>
      </div>
      <button type="button" @click="navigateToSearch(homeCommonDiseaseSection.items[0]?.name || '')">全部病症 ›</button>
    </div>
    <div class="home-viscera-grid">
      <article
        v-for="category in homeCommonDiseaseSection.items"
        :key="category.id"
        class="home-viscera-item home-common-item"
        @click="navigateToSearch(category.name)"
      >
        <div class="home-viscera-icon" :class="{ image: category.logoImageUrl }">
          <img v-if="category.logoImageUrl" :src="category.logoImageUrl" :alt="category.name" />
          <span v-else class="home-symbol" :class="`symbol-${category.iconType}`"></span>
        </div>
        <h3>{{ category.name.replace('调理', '') }}</h3>
        <button
          v-for="child in category.children"
          :key="child.id"
          type="button"
          @click.stop="navigate(`/search-result/${child.id}`)"
        >
          {{ child.name }} <span>›</span>
        </button>
      </article>
    </div>
  </section>

  <section v-if="homeVisceraSection.items.length" class="home-viscera-card">
    <div class="home-viscera-head">
      <div>
        <strong>按五脏六腑找</strong>
        <span>从脏腑入手，对症调理更精准</span>
      </div>
      <button type="button" @click="navigateToSearch(homeVisceraSection.items[0]?.name || '')">全部脏腑 ›</button>
    </div>
    <div class="home-viscera-grid">
      <article
        v-for="category in homeVisceraSection.items"
        :key="category.id"
        class="home-viscera-item"
        @click="navigateToSearch(category.name)"
      >
        <div class="home-viscera-icon" :class="{ image: category.logoImageUrl }">
          <img v-if="category.logoImageUrl" :src="category.logoImageUrl" :alt="category.name" />
          <span v-else class="home-symbol" :class="`symbol-${category.iconType}`"></span>
        </div>
        <h3>{{ category.name.replace('调理', '') }}</h3>
        <button
          v-for="child in category.children"
          :key="child.id"
          type="button"
          @click.stop="navigate(`/search-result/${child.id}`)"
        >
          {{ child.name }} <span>›</span>
        </button>
      </article>
    </div>
  </section>

  <section v-if="showHomeRecommendedProducts" class="home-section-card">
    <div class="home-section-head">
      <div class="home-section-title">
        <span class="section-decor"></span>
        <strong>推荐食疗产品</strong>
      </div>
      <button class="home-more-button" type="button" @click="navigate('/products')">更多</button>
    </div>
    <div v-if="homeProductsLoading" class="empty-state compact">推荐产品加载中...</div>
    <div v-else-if="normalizedHomeProducts.length" class="home-product-grid">
      <article
        v-for="item in normalizedHomeProducts"
        :key="item.id"
        class="home-product-card"
        @click="navigate(`/products/${item.id}`)"
      >
        <div class="home-product-visual" :class="{ empty: !item.coverImageUrl }">
          <img v-if="item.coverImageUrl" :src="item.coverImageUrl" :alt="item.name" />
          <span v-else>{{ item.line?.slice(0, 1) || "食" }}</span>
          <em v-if="item.homeRecommendBadge">{{ item.homeRecommendBadge }}</em>
        </div>
        <div class="home-product-copy">
          <strong>{{ item.name }}</strong>
          <span>{{ item.homeRecommendText || item.suitableFor || item.line }}</span>
          <div class="home-product-bottom">
            <b>{{ productPriceLabel(item) }}</b>
            <small>立即购买</small>
          </div>
        </div>
      </article>
    </div>
    <div v-else class="empty-state compact">暂无首页推荐产品</div>
  </section>

</div>
</template>
