<script>
export default {
  name: "AddressSettingsPage",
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
<div class="checkout-address-page address-settings-shell">
  <header class="checkout-topbar">
    <button class="checkout-back-button" type="button" aria-label="返回" @click="navigate(addressSettingsBackPath || '/profile')">‹</button>
    <div class="address-settings-title">
      <span>收货地址</span>
      <h1>添加收件地址</h1>
      <p>用于商品配送，保存后可在下次购买时直接使用</p>
    </div>
    <span></span>
  </header>

  <main class="checkout-address-scroll">
    <section class="checkout-privacy-banner address">
      <span>⌾</span>
      <strong>信息加密保护，仅用于商品配送</strong>
    </section>

    <section class="checkout-address-form">
      <label class="checkout-address-row">
        <span>收件人</span>
        <input :value="profileDisplayName" readonly placeholder="请填写收件人姓名" />
        <em>♙</em>
      </label>

      <label class="checkout-address-row">
        <span>手机号码</span>
        <input :value="profilePhone === '--' ? '' : profilePhone" readonly placeholder="请填写11位手机号码" />
        <button type="button">手机号粘贴</button>
      </label>

      <div class="checkout-address-row region">
        <span>所在地区</span>
        <div class="checkout-region-fields">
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
        <em>›</em>
      </div>

      <label class="checkout-address-row detail">
        <span>详细地址</span>
        <textarea
          v-model.trim="profileRegionForm.addressDetail"
          rows="3"
          maxlength="300"
          placeholder="请填写详细地址，如街道、楼牌号等"
        ></textarea>
        <em>♧</em>
      </label>

      <p class="checkout-address-tip">建议填写：小区/写字楼/学校等，以便快递找到您</p>

      <div class="checkout-address-default-row">
        <div>
          <strong>设为默认地址</strong>
          <span>下次购买可直接使用该地址</span>
        </div>
        <button class="checkout-switch active" type="button" aria-label="默认地址"><i></i></button>
      </div>
    </section>

    <section class="checkout-address-safe">
      <span>⌾</span>
      <p>我们将严格保护您的个人信息安全</p>
    </section>
  </main>

  <footer class="checkout-address-footer">
    <button type="button" :disabled="busy" @click="saveMemberAddress">
      {{ busy ? "保存中..." : "保存收件地址" }}
    </button>
  </footer>
</div>
</template>
