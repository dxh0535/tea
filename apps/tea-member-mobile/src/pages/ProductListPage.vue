<script>
export default {
  name: "ProductListPage",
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
<div class="phone-shell">
  <section class="subpage-card">
    <div class="subpage-head">
      <div>
        <span>推荐食疗产品</span>
        <h2>今日可选调理</h2>
      </div>
      <button class="outline-button" type="button" @click="navigate('/')">返回首页</button>
    </div>
    <div v-if="homeProductsLoading" class="empty-state">推荐产品加载中...</div>
    <div v-else-if="normalizedHomeProducts.length" class="product-list-grid">
      <article v-for="item in normalizedHomeProducts" :key="item.id" class="product-list-card" @click="navigate(`/products/${item.id}`)">
        <div class="product-list-cover" :class="{ empty: !item.coverImageUrl }">
          <img v-if="item.coverImageUrl" :src="item.coverImageUrl" :alt="item.name" />
          <span v-else>{{ item.line?.slice(0, 1) || "食" }}</span>
        </div>
        <div>
          <strong>{{ item.name }}</strong>
          <p>{{ item.homeRecommendText || item.suitableFor || "适合日常调理养护" }}</p>
          <div class="product-list-foot">
            <b>{{ productPriceLabel(item) }}</b>
            <span>{{ item.homeRecommendBadge || item.productRoleLabel || "推荐" }}</span>
          </div>
        </div>
      </article>
    </div>
    <div v-else class="empty-state">暂无推荐产品</div>
  </section>
</div>
</template>
