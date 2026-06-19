<script>
export default {
  name: "ProductOrderConfirmPage",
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
<div class="checkout-page">
  <header class="checkout-topbar">
    <button
      class="checkout-back-button"
      type="button"
      aria-label="返回"
      @click="navigate(productDetailCard?.id ? (productDetailIsTea ? `/tea-products/${productDetailCard.id}${teaCurrentSolution?.id ? `?solutionId=${teaCurrentSolution.id}` : ''}` : `/products/${productDetailCard.id}`) : '/products')"
    >‹</button>
    <h1>确认订单</h1>
    <span></span>
  </header>

  <main class="checkout-scroll">
    <section class="checkout-privacy-banner">
      <span>⌾</span>
      <strong>信息加密保护，您的信息仅用于订单配送</strong>
    </section>

    <section class="checkout-card checkout-address-card">
      <template v-if="memberShippingAddress.hasAddress">
        <div class="address-location-icon">●</div>
        <div class="checkout-address-content">
          <div class="checkout-address-title">
            <strong>{{ memberShippingAddress.name }}</strong>
            <span>{{ memberShippingAddress.maskedPhone }}</span>
          </div>
          <p>{{ memberShippingAddress.fullAddress }}</p>
        </div>
        <button class="checkout-address-action" type="button" @click="openCheckoutAddressEditor">修改 ›</button>
      </template>
      <template v-else>
        <div class="address-location-icon empty">●</div>
        <div class="checkout-address-content">
          <div class="checkout-address-title">
            <strong>请添加收件人信息</strong>
          </div>
          <p class="muted">完善收件信息，以便我们为您配送商品</p>
        </div>
        <button class="checkout-fill-address" type="button" @click="openCheckoutAddressEditor">去填写 ›</button>
      </template>
      <div class="airmail-stripe" aria-hidden="true"></div>
    </section>

    <section class="checkout-card">
      <h2>商品信息</h2>
      <div v-if="selectedProductLoading" class="checkout-loading">商品信息加载中...</div>
      <template v-else-if="productDetailCard">
        <div
          v-for="item in (productDetailIsTea ? teaOrderLineItems : [productDetailCard])"
          :key="item.id || item.Id"
          class="checkout-product-row"
        >
          <div class="checkout-product-image">
            <img v-if="!productDetailIsTea && productHeroMedia.storageUrl" :src="productHeroMedia.storageUrl" :alt="productDetailCard.name" />
            <img v-else-if="productDetailIsTea && item.coverImageUrl" :src="item.coverImageUrl" :alt="item.name" />
            <span v-else>{{ item.name?.slice(0, 1) || "食" }}</span>
          </div>
          <div class="checkout-product-info">
            <strong>{{ item.name }}</strong>
            <small>规格：{{ productDetailIsTea ? (item.lineType === 'main' ? `${productCheckoutSpecText} · 主品` : `附加产品 · ${teaSolutionDays}包`) : productCheckoutSpecText }}</small>
            <div class="checkout-product-price">
              <em>{{ formatCurrency(productDetailIsTea ? item.originalUnitPrice : productDetailPrice) }}</em><span>/份</span>
            </div>
            <mark v-if="productDetailIsTea && item.gifted">赠送 ¥0.00，原会员价 {{ formatCurrency(item.memberUnitPrice) }}/份</mark>
            <mark v-else>会员价 {{ formatCurrency(productDetailIsTea ? item.finalUnitPrice : productMemberUnitPrice) }}/份</mark>
          </div>
          <b>× {{ productDetailIsTea ? (item.quantity || teaSolutionDays || 1) : productPackageCount }}</b>
        </div>
      </template>
      <div v-else class="checkout-loading">商品不存在或已下架</div>
    </section>

    <section class="checkout-card checkout-setting-card">
      <h2>规格与数量</h2>
      <div v-if="!productDetailIsTea" class="checkout-spec-grid">
        <button
          v-for="option in productPackageCards"
          :key="option.id || option.packageSize"
          class="checkout-spec-card"
          :class="{ selected: option.selected }"
          type="button"
          @click="setProductPackageSize(option.packageSize)"
        >
          <span>{{ option.label }}<em v-if="option.recommended">（推荐）</em></span>
          <strong>{{ formatCurrency(option.totalPrice) }}</strong>
          <small>{{ formatCurrency(option.unitPrice) }}/份</small>
        </button>
      </div>
      <div v-else class="checkout-tea-addon-summary">
        <p><span>已选组合</span><strong>{{ productCheckoutSpecText }}</strong></p>
        <p><span>价格明细</span><strong>{{ productPriceBreakdownText }}</strong></p>
        <p v-if="selectedTeaAddonProducts.length"><span>附加产品</span><strong>{{ selectedTeaAddonProducts.map((item) => item.name).join("、") }}</strong></p>
      </div>
      <div v-if="!productDetailIsTea" class="checkout-setting-row">
        <span>购买数量</span>
        <div class="checkout-stepper">
          <button type="button" @click="adjustProductPackageCount(-1)">−</button>
          <strong>{{ productPackageCount }}</strong>
          <button type="button" @click="adjustProductPackageCount(1)">＋</button>
        </div>
      </div>
    </section>

    <section class="checkout-card checkout-delivery-card">
      <h2>配送方式</h2>
      <div class="checkout-setting-row">
        <span>快捷配送</span>
        <strong class="muted">预计 2-3 天内送达 ›</strong>
      </div>
    </section>

    <section class="checkout-card checkout-note-card">
      <h2>订单备注</h2>
      <label>
        <textarea v-model.trim="productCheckoutForm.note" maxlength="50" rows="2" placeholder="选填，请留言备注您的需求"></textarea>
        <span>{{ productCheckoutForm.note.length }}/50</span>
      </label>
    </section>

    <section class="checkout-card checkout-summary-card">
      <div class="checkout-summary-lines">
        <p><span>商品金额</span><strong>{{ formatCurrency(productCheckoutOriginalAmount) }}</strong></p>
        <p><span>会员优惠</span><em>- {{ formatCurrency(productCheckoutDiscountAmount) }}</em></p>
        <p class="checkout-payable"><span>实付款</span><strong>{{ formatCurrency(productOrderAmount) }}</strong></p>
        <small>共优惠 {{ formatCurrency(productCheckoutDiscountAmount) }}</small>
      </div>
      <button
        class="checkout-pay-button"
        type="button"
        :disabled="busy || !productDetailCard"
        @click="memberShippingAddress.hasAddress ? submitProductOrder() : openCheckoutAddressEditor()"
      >
        {{ busy ? "处理中..." : "去支付" }}
      </button>
    </section>
  </main>
</div>
</template>
