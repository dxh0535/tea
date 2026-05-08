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
<div class="phone-shell">
  <section class="product-detail-card">
    <div class="subpage-head">
      <div>
        <span>产品详情</span>
        <h2>{{ productDetailCard?.name || "推荐产品" }}</h2>
      </div>
      <button class="outline-button" type="button" @click="navigate('/products')">返回列表</button>
    </div>

    <div v-if="selectedProductLoading" class="empty-state">产品详情加载中...</div>
    <template v-else-if="productDetailCard">
      <div class="product-hero-cover" :class="{ empty: !productDetailCard.coverImageUrl }">
        <img v-if="productDetailCard.coverImageUrl" :src="productDetailCard.coverImageUrl" :alt="productDetailCard.name" />
        <span v-else>{{ productDetailCard.line?.slice(0, 1) || "食" }}</span>
        <em v-if="productDetailCard.homeRecommendBadge">{{ productDetailCard.homeRecommendBadge }}</em>
      </div>

      <div class="product-detail-copy">
        <div class="product-detail-title">
          <strong>{{ productDetailCard.name }}</strong>
          <b>{{ productPriceLabel(productDetailCard) }}</b>
        </div>
        <p>{{ productDetailCard.homeRecommendText || productDetailCard.suitableFor || "适合日常调理养护。" }}</p>
        <div class="product-meta-tags">
          <span>{{ productDetailCard.line }}</span>
          <span>{{ productDetailCard.primaryCategoryName || "调理产品" }}</span>
          <span>{{ productDetailCard.secondaryCategoryName || "个性调理" }}</span>
        </div>
      </div>

      <div v-if="productDetail?.media?.length" class="product-media-strip">
        <template v-for="media in productDetail.media" :key="media.id || media.Id">
          <img v-if="productMediaType(media) !== 'video'" :src="productMediaUrl(media)" alt="产品图片" />
          <video v-else :src="productMediaUrl(media)" controls preload="metadata"></video>
        </template>
      </div>

      <div class="product-info-block">
        <h3>适用与提醒</h3>
        <p><strong>适用人群：</strong>{{ productDetailCard.suitableFor || "暂无补充说明" }}</p>
        <p><strong>禁忌说明：</strong>{{ productDetailCard.contraindications || "暂无禁忌说明" }}</p>
      </div>

      <div class="product-buy-panel">
        <h3>购买设置</h3>
        <label>
          数量
          <input v-model="productPurchaseForm.quantity" type="number" min="1" />
        </label>
        <label v-if="productDetailIsTea">
          调理天数
          <input v-model="productPurchaseForm.days" type="number" min="1" />
        </label>
        <div class="product-order-total">
          <span>商品金额</span>
          <strong>{{ formatCurrency(productOrderAmount) }}</strong>
        </div>
        <div class="wallet-payment-panel product-payment-panel">
          <div class="payment-method-title">支付方式</div>
          <button
            class="payment-method-row wallet"
            :class="{ selected: productPurchaseForm.useWalletBalance }"
            type="button"
            @click="productPurchaseForm.useWalletBalance = !productPurchaseForm.useWalletBalance"
          >
            <span class="payment-method-icon">钱</span>
            <span class="payment-method-copy">
              <strong>余额支付</strong>
              <em>可用余额 {{ formatCurrency(walletAvailableBalance) }}，优先抵扣 {{ formatCurrency(productWalletUsedAmount) }}</em>
            </span>
            <span class="payment-method-check" aria-hidden="true"></span>
          </button>
          <div class="payment-method-row online" :class="{ selected: productExternalPayAmount > 0 }">
            <span class="payment-method-icon">微</span>
            <span class="payment-method-copy">
              <strong>在线支付</strong>
              <em>需在线支付 {{ formatCurrency(productExternalPayAmount) }}</em>
            </span>
          </div>
          <p class="wallet-page-tip">余额不足时，将自动组合在线支付。</p>
        </div>
        <button class="primary-action" :disabled="busy" @click="submitProductOrder">
          {{ busy ? "处理中..." : "立即购买" }}
        </button>
      </div>
    </template>
    <div v-else class="empty-state">产品不存在或已下架</div>
  </section>
</div>
</template>
