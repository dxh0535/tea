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
<div class="phone-shell">
  <section class="record-page-card address-settings-page">
    <div class="page-heading-row">
      <div>
        <span class="eyebrow">地址设置</span>
        <h2>修改收货地址</h2>
      </div>
      <button class="ghost small" type="button" @click="navigate('/profile')">返回个人中心</button>
    </div>

    <section class="address-form-card">
      <label class="address-form-row">
        <span>收货人</span>
        <strong>{{ profileDisplayName }}</strong>
      </label>
      <label class="address-form-row">
        <span>手机号</span>
        <strong>{{ profilePhone }}</strong>
      </label>

      <div class="address-form-block">
        <span>地区</span>
        <div class="region-select-grid address-region-grid">
          <select v-model="profileRegionForm.provinceCode">
            <option value="">请选择省份</option>
            <option v-for="item in regionOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
          </select>
          <select v-model="profileRegionForm.cityCode" :disabled="!profileRegionForm.provinceCode">
            <option value="">请选择城市</option>
            <option v-for="item in regionOptions.profileCities" :key="item.code" :value="item.code">{{ item.name }}</option>
          </select>
          <select v-model="profileRegionForm.districtCode" :disabled="!profileRegionForm.cityCode">
            <option value="">请选择区县（可选）</option>
            <option v-for="item in regionOptions.profileDistricts" :key="item.code" :value="item.code">{{ item.name }}</option>
          </select>
        </div>
      </div>

      <label class="address-form-block">
        <span>详细地址</span>
        <textarea
          v-model.trim="profileRegionForm.addressDetail"
          rows="4"
          maxlength="300"
          placeholder="例如：街道、小区、楼栋、门牌号"
        ></textarea>
      </label>

      <button class="primary wide address-save-button" type="button" :disabled="busy" @click="saveMemberAddress">
        保存
      </button>
    </section>
  </section>
</div>
</template>
