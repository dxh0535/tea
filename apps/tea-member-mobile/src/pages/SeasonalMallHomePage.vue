<script>
import { computed } from "vue";
import MemberBrandHeader from "../components/MemberBrandHeader.vue";

export default {
  name: "SeasonalMallHomePage",
  components: {
    MemberBrandHeader
  },
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const mallProducts = computed(() => props.ctx.normalizedMallProducts?.value || props.ctx.normalizedMallProducts || []);
    const featuredProduct = computed(() => mallProducts.value[0] || null);
    const homeBrand = computed(() => props.ctx.memberHomeConfig?.value || props.ctx.memberHomeConfig || {});
    const mallCategoryItems = [
      { value: "", label: "全部", icon: "flower" },
      { value: "24节气茶饮", label: "24节气茶饮", icon: "cup" },
      { value: "药膳滋补", label: "药膳滋补", icon: "stew" },
      { value: "药膳美食", label: "药膳美食", icon: "meal" }
    ];
    const demandItems = [
      { title: "睡前轻养", keyword: "睡眠", desc: "安神助眠\n放松身心", tone: "moon" },
      { title: "饭后轻饮", keyword: "脾胃", desc: "促进消化\n轻盈舒适", tone: "cup" },
      { title: "女士气色", keyword: "气血", desc: "养颜调理\n由内而外", tone: "woman" },
      { title: "熬夜调养", keyword: "恢复", desc: "舒缓疲劳\n补充能量", tone: "work" }
    ];

    function demandSearch(item) {
      props.ctx.mallFilters.query = item.keyword || item.title;
      props.ctx.submitMallSearch();
    }

    function showAllMallProducts() {
      props.ctx.resetMallFilters?.();
      props.ctx.loadMallProducts?.(1);
    }

    return {
      ...props.ctx,
      featuredProduct,
      homeBrand,
      mallCategoryItems,
      demandItems,
      demandSearch,
      showAllMallProducts
    };
  }
};
</script>

<template>
<div class="phone-shell seasonal-mall-shell premium-seasonal-page">
  <MemberBrandHeader :ctx="ctx" />

  <form class="seasonal-shop-search" @submit.prevent="submitMallSearch">
    <svg viewBox="0 0 24 24" aria-hidden="true">
      <path d="M10.5 4a6.5 6.5 0 1 0 3.98 11.64l4.44 4.44 1.41-1.41-4.44-4.44A6.5 6.5 0 0 0 10.5 4Zm0 2a4.5 4.5 0 1 1 0 9 4.5 4.5 0 0 1 0-9Z"></path>
    </svg>
    <input v-model="mallFilters.query" placeholder="搜索茶饮 / 滋补 / 调理方向" />
    <button type="submit">搜索</button>
  </form>

  <section class="seasonal-shop-hero" @click="featuredProduct && navigate(`/products/${featuredProduct.id}`)">
    <div class="seasonal-shop-hero-copy">
      <span>顺应四季 · 温和调养</span>
      <h2>{{ featuredProduct?.name || "春季轻养推荐" }}</h2>
      <strong>{{ featuredProduct?.line || "24节气茶饮" }}</strong>
      <p>{{ featuredProduct?.suitableFor || featuredProduct?.homeRecommendText || "饭后轻饮 · 温和清爽" }}</p>
      <button type="button">查看食养方案</button>
    </div>
    <div class="seasonal-shop-dots" aria-hidden="true"><i></i><i></i><i></i></div>
  </section>

  <section class="seasonal-shop-category-card">
    <button
      v-for="item in mallCategoryItems"
      :key="item.value || 'all'"
      type="button"
      :class="{ active: mallFilters.line === item.value }"
      @click="selectMallLine(item.value)"
    >
      <span class="seasonal-category-icon" :class="item.icon" aria-hidden="true">
        <svg v-if="item.icon === 'flower'" viewBox="0 0 24 24"><path d="M12 12c-3-3-3-6 0-8 3 2 3 5 0 8Zm0 0c3-3 6-3 8 0-2 3-5 3-8 0Zm0 0c3 3 3 6 0 8-3-2-3-5 0-8Zm0 0c-3 3-6 3-8 0 2-3 5-3 8 0Z"></path></svg>
        <svg v-else-if="item.icon === 'cup'" viewBox="0 0 24 24"><path d="M5.5 10.5h12c-.3 4.3-2.6 6.4-6 6.4s-5.7-2.1-6-6.4Z"></path><path d="M17.5 11h1.2a2.2 2.2 0 0 1 0 4.4h-1.9"></path><path d="M6 19h12"></path></svg>
        <svg v-else-if="item.icon === 'stew'" viewBox="0 0 24 24"><path d="M5 11h14c-.3 4.8-2.8 7-7 7s-6.7-2.2-7-7Z"></path><path d="M8 8c-.8-.8-.8-1.4 0-2.2M12 8c-.8-.8-.8-1.4 0-2.2M16 8c-.8-.8-.8-1.4 0-2.2"></path><path d="M4 20h16"></path></svg>
        <svg v-else viewBox="0 0 24 24"><path d="M6 11h12l1.2 8H4.8L6 11Z"></path><path d="M8 11V8a4 4 0 0 1 8 0v3"></path></svg>
      </span>
      <strong>{{ item.label }}</strong>
    </button>
  </section>

  <section class="seasonal-demand-card">
    <div class="seasonal-section-head">
      <div>
        <strong>按需求选择</strong>
        <span>不知道怎么选？先看看这里</span>
      </div>
      <button type="button" @click="navigate('/online-chat')">全部需求 ›</button>
    </div>
    <div class="seasonal-demand-grid">
      <button v-for="item in demandItems" :key="item.title" type="button" @click="demandSearch(item)">
        <span :class="item.tone" aria-hidden="true"></span>
        <strong>{{ item.title }}</strong>
        <em>{{ item.desc }}</em>
      </button>
    </div>
  </section>

  <section class="seasonal-featured-card">
    <div class="seasonal-section-head">
      <div>
        <strong>精选推荐</strong>
        <span>优选好物</span>
      </div>
      <div class="seasonal-sort-group">
        <select v-model="mallFilters.sort" @change="selectMallSort(mallFilters.sort)">
          <option value="">默认排序</option>
          <option value="sales_desc">销量优先</option>
          <option value="price_asc">价格升序</option>
          <option value="price_desc">价格降序</option>
        </select>
      </div>
    </div>

    <div v-if="mallProductsLoading" class="empty-state">四季养生商品加载中...</div>
    <div v-else-if="normalizedMallProducts.length" class="seasonal-product-list">
      <article v-for="item in normalizedMallProducts" :key="item.id" class="seasonal-product-row" @click="navigate(`/products/${item.id}`)">
        <div class="seasonal-product-cover" :class="{ empty: !item.coverImageUrl }">
          <img v-if="item.coverImageUrl" :src="item.coverImageUrl" :alt="item.name" />
          <span v-else>{{ item.line?.slice(0, 1) || "养" }}</span>
        </div>
        <div class="seasonal-product-copy">
          <h3>{{ item.name }}</h3>
          <p>{{ item.homeRecommendText || item.suitableFor || "温和日常调养" }}</p>
          <div class="seasonal-product-tags">
            <span>{{ item.line || "四季养生" }}</span>
            <span v-if="item.secondaryCategoryName">{{ item.secondaryCategoryName }}</span>
            <span v-if="item.homeRecommendBadge">{{ item.homeRecommendBadge }}</span>
          </div>
          <div class="seasonal-product-meta">
            <span>已售 {{ item.salesCount || 0 }} 份</span>
          </div>
          <div class="seasonal-product-price">
            <strong>{{ productPriceLabel(item) }}</strong>
          </div>
        </div>
        <button class="seasonal-add-button" type="button" @click.stop="navigate(`/products/${item.id}`)">+</button>
      </article>
    </div>
    <div v-else class="empty-state seasonal-empty-state">
      <span>暂无四季养生商品</span>
      <button type="button" @click="showAllMallProducts">查看全部商品</button>
    </div>
  </section>

  <section class="seasonal-member-plan">
    <div>
      <h2>会员专属食养方案</h2>
      <p>根据体质定制 · 专属调养计划</p>
      <div>
        <span>专人食养师</span>
        <span>个性化定制</span>
        <span>定期跟踪</span>
      </div>
      <button type="button" @click="navigate('/online-chat')">查看我的方案</button>
    </div>
  </section>

  <section class="seasonal-bottom-consult">
    <div class="seasonal-consult-avatar" aria-hidden="true"></div>
    <div>
      <strong>不知道选哪款？</strong>
      <p>让食养师帮你搭配更适合的方案</p>
      <span>体质分析 · 量身推荐 · 专属方案</span>
    </div>
    <button class="ghost" type="button" @click="navigate('/online-chat')">立即咨询</button>
    <button class="primary" type="button" @click="navigate('/register')">领取体验</button>
  </section>
</div>
</template>
