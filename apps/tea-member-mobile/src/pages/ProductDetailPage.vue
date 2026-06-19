<script>
export default {
  name: "ProductDetailPage",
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
<div class="product-detail-page">
  <header class="product-detail-topbar">
    <button class="detail-icon-button back" type="button" aria-label="返回" @click="navigate('/products')">‹</button>
    <nav class="product-detail-tabs" aria-label="商品详情导航">
      <span class="active">商品</span>
      <span>详情</span>
      <span>推荐</span>
    </nav>
    <div class="product-detail-actions">
      <button class="detail-mini-action" type="button" @click="navigate('/online-chat')">
        <span>♧</span>
        <em>客服</em>
      </button>
      <button class="detail-mini-action" type="button">
        <span>↗</span>
        <em>分享</em>
      </button>
    </div>
  </header>

  <main class="product-detail-scroll">
    <div v-if="selectedProductLoading" class="empty-state product-detail-loading">产品详情加载中...</div>
    <template v-else-if="productDetailCard">
      <section class="product-detail-hero" :class="{ empty: !productHeroMedia.storageUrl }">
        <img v-if="productHeroMedia.storageUrl" :src="productHeroMedia.storageUrl" :alt="productDetailCard.name" />
        <span v-else>{{ productDetailCard.line?.slice(0, 1) || "食" }}</span>
        <button v-if="productHeroMedia.hasVideo" class="product-video-play" type="button" aria-label="播放视频">▶</button>
        <b>{{ productHeroCounter }}</b>
      </section>

      <section class="product-summary-card">
        <div class="product-summary-head">
          <div>
            <h1>{{ productDetailCard.name }}</h1>
            <p>{{ productDetailCard.homeRecommendText || productDetailCard.suitableFor || "温和调养，适合日常食养搭配。" }}</p>
          </div>
          <button class="favorite-button" type="button">♡ 收藏</button>
        </div>

        <div class="product-detail-tags">
          <span v-for="tag in productDetailTags" :key="tag">{{ tag }}</span>
          <span v-if="!productDetailTags.length">{{ productDetailCard.line }}</span>
          <span v-if="!productDetailTags.length">{{ productDetailCard.primaryCategoryName || "食养精选" }}</span>
          <span v-if="!productDetailTags.length">{{ productDetailCard.secondaryCategoryName || "温和滋补" }}</span>
        </div>

        <div class="product-price-row">
          <strong>{{ formatCurrency(productDetailPrice) }}</strong>
          <span>/份</span>
          <em>会员价 {{ formatCurrency(productMemberUnitPrice) }}/份</em>
        </div>

        <div class="product-sales-row">
          <span>已售 {{ productDetailCard.salesCount || productDetailCard.baseSalesCount || 0 }} 份</span>
          <i></i>
          <span>好评 98%</span>
        </div>

        <div class="product-service-row">
          <span>⌾ 正品保证</span>
          <span>⌾ 食材严选</span>
          <span>♨ 低温锁鲜</span>
          <span>⌾ 售后无忧</span>
        </div>
      </section>

      <section class="product-spec-panel">
        <div class="product-spec-title-row">
          <h2>规格选择</h2>
          <div class="product-package-inline-stepper">
            <span>数量</span>
            <button type="button" @click="adjustProductPackageCount(-1)">−</button>
            <strong>{{ productPackageCount }}</strong>
            <button type="button" @click="adjustProductPackageCount(1)">＋</button>
          </div>
        </div>

        <div v-if="!productDetailIsTea" class="product-detail-spec-grid">
          <button
            v-for="option in productPackageCards"
            :key="option.id || option.packageSize"
            class="detail-spec-card"
            :class="{ selected: option.selected }"
            type="button"
            @click="setProductPackageSize(option.packageSize)"
          >
            <span>{{ option.label }}<em v-if="option.recommended">（推荐）</em></span>
            <strong>{{ formatCurrency(option.totalPrice) }}</strong>
            <small>{{ formatCurrency(option.unitPrice) }}/份</small>
          </button>
        </div>

        <div v-else class="tea-product-quantity-fields">
          <label>
            <span>数量</span>
            <input v-model="productPurchaseForm.quantity" type="number" min="1" />
          </label>
          <label>
            <span>调理天数</span>
            <input v-model="productPurchaseForm.days" type="number" min="1" />
          </label>
        </div>

        <div class="member-perk-strip">
          <strong>会员专享</strong>
          <span>开通会员享更多优惠及专属权益</span>
          <em>立即开通 ›</em>
        </div>
      </section>

      <section class="product-intro-card">
        <h2>产品介绍</h2>
        <div class="product-intro-icons">
          <article v-for="item in productIntroHighlights" :key="item.title">
            <span>{{ item.icon }}</span>
            <strong>{{ item.title }}</strong>
          </article>
        </div>

        <div class="ingredient-title-row">
          <strong>→ 药食同源 · 甄选食材</strong>
          <span>查看全部 ›</span>
        </div>

        <div class="ingredient-grid">
          <article v-for="ingredient in productDetailIngredients.slice(0, 5)" :key="ingredient.materialId" class="ingredient-card">
            <img v-if="ingredient.imageUrl" :src="ingredient.imageUrl" :alt="ingredient.materialName" />
            <span v-else>{{ ingredient.materialName.slice(0, 1) }}</span>
            <div>
              <strong>{{ ingredient.materialName }}</strong>
              <small>{{ ingredient.natureFlavor || ingredient.category || "温和食材" }}</small>
            </div>
          </article>
          <article class="ingredient-card more">
            <div>
              <strong>更多食材</strong>
              <small>{{ productDetailCard.contraindications || "科学配比，温和滋补" }}</small>
            </div>
            <b>›</b>
          </article>
        </div>
      </section>

      <section class="product-note-card">
        <h2>适用与提醒</h2>
        <p><strong>适用人群：</strong>{{ productDetailCard.suitableFor || "适合日常调理养护。" }}</p>
        <p><strong>禁忌说明：</strong>{{ productDetailCard.contraindications || "暂无禁忌说明。" }}</p>
      </section>
    </template>
    <div v-else class="empty-state product-detail-loading">产品不存在或已下架</div>
  </main>

  <footer v-if="productDetailCard" class="product-detail-buybar">
    <button class="detail-service-button" type="button" @click="navigate('/online-chat')">
      <span>♧</span>
      <em>客服</em>
    </button>
    <div class="detail-buy-total">
      <small>合计</small>
      <strong>{{ formatCurrency(productOrderAmount) }}</strong>
    </div>
    <button class="detail-buy-button" :disabled="busy" type="button" @click="openProductCheckout">
      {{ busy ? "处理中..." : "立即购买" }}
    </button>
  </footer>
</div>
</template>
