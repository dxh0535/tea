<script>
export default {
  name: "TeaProductDetailPage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    function backToTeaPlan() {
      if (window.history.length > 1) {
        window.history.back();
        return;
      }
      props.ctx.navigate?.("/search");
    }

    return {
      ...props.ctx,
      backToTeaPlan
    };
  }
};
</script>

<template>
<div class="tea-solution-page">
  <header class="tea-solution-topbar">
    <button class="tea-solution-back" type="button" aria-label="返回" @click="backToTeaPlan">‹</button>
    <strong>方案详情</strong>
    <div class="tea-solution-top-actions">
      <button type="button">↗ 分享</button>
      <button type="button">♡ 收藏</button>
    </div>
  </header>

  <main class="tea-solution-scroll">
    <div v-if="selectedProductLoading" class="empty-state product-detail-loading">方案详情加载中...</div>
    <template v-else-if="productDetailCard">
      <section class="tea-solution-hero" :class="{ empty: !teaSolutionHeroImage }">
        <img v-if="teaSolutionHeroImage" :src="teaSolutionHeroImage" :alt="teaSolutionTitle" />
        <span v-else>{{ productDetailCard.secondaryCategoryName?.slice(0, 1) || "茶" }}</span>
        <b>{{ productHeroCounter }}</b>
      </section>

      <section class="tea-solution-summary-card">
        <h1>{{ teaSolutionTitle }}</h1>
        <p>{{ teaSolutionDescription }}</p>
        <div class="tea-solution-tag-row">
          <span v-for="tag in teaSolutionTags" :key="tag">{{ tag }}</span>
          <span v-if="!teaSolutionTags.length">{{ productDetailCard.secondaryCategoryName || "定制调理" }}</span>
          <span>每日1份</span>
          <span>科学配伍</span>
          <span>{{ teaSolutionDays || 0 }}天科学调理</span>
        </div>

        <div class="tea-solution-price-card">
          <div>
            <small>方案价</small>
            <strong>{{ formatCurrency(teaSolutionPrice) }}</strong>
            <p>
              原价 <del>{{ formatCurrency(teaMainOriginalAmount) }}</del>
              <span>({{ formatCurrency(productDetailPrice) }} × {{ teaSolutionDays || 0 }}天)</span>
            </p>
          </div>
          <aside>
            <b>已优惠 {{ formatCurrency(teaPlanDiscountAmount) }}</b>
            <span>约省 {{ teaPlanDiscountPercent }}%</span>
          </aside>
        </div>
      </section>

      <section class="tea-solution-benefits">
        <article>
          <span>✓</span>
          <strong>每日1份</strong>
          <small>坚持{{ teaSolutionDays || 0 }}天，效果更佳</small>
        </article>
        <article>
          <span>✥</span>
          <strong>科学配伍</strong>
          <small>药食同源，温和调理</small>
        </article>
        <article>
          <span>人</span>
          <strong>食养师推荐</strong>
          <small>根据体质定制搭配</small>
        </article>
        <article>
          <span>⏱</span>
          <strong>{{ teaSolutionDays || 0 }}天科学调理</strong>
          <small>连续调理，效果更佳</small>
        </article>
      </section>

      <section class="tea-solution-card">
        <div class="tea-solution-section-head">
          <h2>方案包含内容</h2>
          <span>共 {{ 1 + teaAddonLineItems.length }} 项 · {{ teaSolutionDays || 0 }}天用量</span>
        </div>

        <article v-if="teaMainLineItem" class="tea-solution-main-item">
          <div class="tea-solution-item-row">
            <div class="tea-solution-item-cover">
              <img v-if="productHeroMedia.storageUrl" :src="productHeroMedia.storageUrl" :alt="productDetailCard.name" />
              <span v-else>{{ productDetailCard.name?.slice(0, 1) || "茶" }}</span>
            </div>
            <div class="tea-solution-item-copy">
              <h3>{{ productDetailCard.name }}</h3>
              <em>主品</em>
              <p>{{ productDetailCard.suitableFor || productDetailCard.homeRecommendText || "适合当前调理方向人群" }}</p>
            </div>
            <div class="tea-solution-item-price">
              <strong>{{ formatCurrency(productDetailPrice) }}/份 × {{ teaSolutionDays || 0 }}天</strong>
              <b>{{ formatCurrency(teaMainOriginalAmount) }}</b>
            </div>
          </div>

          <div v-if="productDetailIngredients.length" class="tea-solution-ingredient-wrap">
            <div class="tea-solution-ingredient-title">
              <strong>药食同源 · 甄选食材</strong>
              <span>主品配方</span>
            </div>
            <div class="tea-solution-ingredient-grid">
              <article v-for="ingredient in productDetailIngredients.slice(0, 5)" :key="ingredient.materialId" class="tea-solution-ingredient-card">
                <img v-if="ingredient.imageUrl" :src="ingredient.imageUrl" :alt="ingredient.materialName" />
                <span v-else>{{ ingredient.materialName.slice(0, 1) }}</span>
                <div>
                  <strong>{{ ingredient.materialName }}</strong>
                  <small>{{ ingredient.natureFlavor || ingredient.category || "温和食材" }}</small>
                </div>
              </article>
              <article v-if="productDetailIngredients.length > 5" class="tea-solution-ingredient-card more">
                <div>
                  <strong>更多食材</strong>
                  <small>科学配比，温和调养</small>
                </div>
                <b>›</b>
              </article>
            </div>
          </div>
        </article>

        <article v-for="item in teaAddonLineItems" :key="item.id" class="tea-solution-addon-item">
          <div class="tea-solution-item-cover small">
            <img v-if="item.coverImageUrl" :src="item.coverImageUrl" :alt="item.name" />
            <span v-else>{{ item.name?.slice(0, 1) || "茶" }}</span>
          </div>
          <div class="tea-solution-item-copy">
            <h3>{{ item.name }}</h3>
            <em>搭配品</em>
            <p>{{ item.extraSymptomNames?.join("、") || item.suitableFor || "辅助改善当前附加症状" }}</p>
          </div>
          <div class="tea-solution-item-price">
            <strong>{{ formatCurrency(item.memberUnitPrice) }}/份 × {{ item.quantity }}天</strong>
            <b v-if="item.gifted">赠送</b>
            <b v-else>{{ formatCurrency(item.subtotal) }}</b>
          </div>
        </article>

        <footer class="tea-solution-package-total">
          <span>原价合计：<del>{{ formatCurrency(teaPlanOriginalAmount) }}</del></span>
          <strong>方案价：{{ formatCurrency(productOrderAmount) }}</strong>
        </footer>
      </section>

      <section class="tea-solution-card">
        <div class="tea-solution-section-head">
          <h2>可选附加调理</h2>
          <span>根据症状加配，效果更佳</span>
        </div>

        <div v-if="teaAddonSymptomOptions.length" class="tea-solution-addon-options">
          <button
            v-for="option in teaAddonSymptomOptions"
            :key="option.id"
            type="button"
            class="tea-solution-addon-option"
            :class="{ selected: option.selected, disabled: !option.product }"
            @click="option.product && toggleTeaAddonSymptom(option.id)"
          >
            <span class="tea-addon-option-icon">{{ option.name.slice(0, 1) }}</span>
            <span class="tea-addon-option-copy">
              <strong>{{ option.name }}</strong>
              <small>{{ option.productName ? `推荐搭配：${option.productName}` : "暂无匹配附加产品" }}</small>
            </span>
            <span class="tea-addon-option-price">
              <template v-if="option.product">
                <em v-if="option.gifted">赠送 ¥0.00</em>
                <em v-else>+ {{ formatCurrency(option.memberUnitPrice) }}/天 × {{ option.quantity }}天</em>
                <b v-if="option.gifted"><del>{{ formatCurrency(option.subtotal) }}</del></b>
                <b v-else>= {{ formatCurrency(option.subtotal) }}</b>
              </template>
            </span>
            <i>{{ option.selected ? "✓" : "" }}</i>
          </button>
        </div>
        <div v-else class="tea-solution-empty">当前方案暂无可选附加调理。</div>

        <footer class="tea-solution-addon-total">
          <span>已选 {{ teaSelectedAddonCount }} 项附加调理</span>
          <strong>合计：{{ formatCurrency(productOrderAmount) }}</strong>
          <small>原价：<del>{{ formatCurrency(teaPlanOriginalAmount) }}</del></small>
        </footer>
      </section>

      <section class="tea-solution-card tea-solution-explain-card">
        <h2>方案说明</h2>
        <div>
          <article>
            <span>□</span>
            <strong>适用人群</strong>
            <p>{{ productDetailCard.suitableFor || "适合当前调理方向及日常食养需求人群。" }}</p>
          </article>
          <article>
            <span>◷</span>
            <strong>调理周期</strong>
            <p>连续{{ teaSolutionDays || 0 }}天为一个周期，建议坚持完成。</p>
          </article>
          <article>
            <span>!</span>
            <strong>注意事项</strong>
            <p>{{ productDetailCard.contraindications || "孕妇、哺乳期及慢性病患者请在食养师指导下使用。" }}</p>
          </article>
        </div>
      </section>
    </template>
    <div v-else class="empty-state product-detail-loading">方案不存在或已下架</div>
  </main>

  <footer v-if="productDetailCard" class="tea-solution-buybar">
    <button class="tea-solution-service" type="button" @click="navigate('/online-chat')">
      <span>♧</span>
      <em>客服</em>
    </button>
    <div class="tea-solution-buy-total">
      <small>合计：</small>
      <strong>{{ formatCurrency(productOrderAmount) }}</strong>
      <p>原价：<del>{{ formatCurrency(teaPlanOriginalAmount) }}</del> <b>已优惠 {{ formatCurrency(teaPlanDiscountAmount) }}</b></p>
    </div>
    <button class="tea-solution-buy-button" :disabled="busy || !teaHasSolution" type="button" @click="payTeaSolutionFromDetail">
      {{ busy ? "处理中..." : "去支付" }}
    </button>
  </footer>

  <div v-if="teaAddressSheetVisible" class="tea-address-sheet-mask" @click.self="closeTeaAddressSheet">
    <section class="tea-address-sheet" role="dialog" aria-modal="true" aria-label="填写收货地址">
      <header class="tea-address-sheet-head">
        <div>
          <strong>填写收货地址</strong>
          <span>信息仅用于本次方案配送</span>
        </div>
        <button type="button" aria-label="关闭" @click="closeTeaAddressSheet">×</button>
      </header>

      <div class="tea-address-form">
        <label class="tea-address-row readonly">
          <span>收件人</span>
          <input :value="profileDisplayName" readonly placeholder="会员姓名" />
        </label>
        <label class="tea-address-row readonly">
          <span>手机号码</span>
          <input :value="profilePhone === '--' ? '' : profilePhone" readonly placeholder="会员手机号" />
        </label>
        <div class="tea-address-row region">
          <span>所在地区</span>
          <div class="tea-address-region-grid">
            <select v-model="profileRegionForm.provinceCode">
              <option value="">请选择省</option>
              <option v-for="item in regionOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
            <select v-model="profileRegionForm.cityCode" :disabled="!profileRegionForm.provinceCode">
              <option value="">请选择市</option>
              <option v-for="item in regionOptions.profileCities" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
            <select v-model="profileRegionForm.districtCode" :disabled="!profileRegionForm.cityCode">
              <option value="">请选择区/县</option>
              <option v-for="item in regionOptions.profileDistricts" :key="item.code" :value="item.code">{{ item.name }}</option>
            </select>
          </div>
        </div>
        <label class="tea-address-row detail">
          <span>详细地址</span>
          <textarea
            v-model.trim="profileRegionForm.addressDetail"
            rows="3"
            maxlength="300"
            placeholder="请填写街道、楼栋、门牌号等"
          ></textarea>
        </label>
        <p class="tea-address-safe-tip">信息加密保护，保存后将继续为您拉起支付。</p>
      </div>

      <footer class="tea-address-actions">
        <button type="button" :disabled="busy" @click="saveTeaAddressAndPay">
          {{ busy ? "处理中..." : "完成并去支付" }}
        </button>
      </footer>
    </section>
  </div>
</div>
</template>
