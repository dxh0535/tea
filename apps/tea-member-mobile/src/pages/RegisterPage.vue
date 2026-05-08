<script>
export default {
  name: "RegisterPage",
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
<div class="auth-shell">
  <section class="auth-card">
    <div class="auth-head">
      <div>
        <div class="eyebrow">会员注册</div>
        <h1>创建会员账号</h1>
        <p>注册后即可发起视频问诊、上传图视资料、查看调理记录并申请成为健康管家。</p>
      </div>
    </div>

    <div v-if="invitePreview.valid" class="auth-invite-banner">
      <div class="eyebrow">健康邀请码</div>
      <strong>已通过 {{ invitePreview.inviterName || "邀请人" }} 的健康邀请码进入</strong>
      <p>注册成功后，将自动绑定邀请关系。</p>
    </div>

    <div class="form-stack">
      <input v-model="registerForm.name" placeholder="请输入姓名" />
      <input v-model="registerForm.phone" placeholder="请输入手机号" />
      <input v-model="registerForm.password" type="password" placeholder="请输入密码" />
      <select v-model="registerForm.gender">
        <option value="女">女</option>
        <option value="男">男</option>
      </select>
      <input v-model="registerForm.birthday" type="date" />
      <div class="region-select-grid">
        <select v-model="registerForm.provinceCode">
          <option value="">请选择省份</option>
          <option v-for="item in regionOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
        <select v-model="registerForm.cityCode" :disabled="!registerForm.provinceCode">
          <option value="">请选择城市</option>
          <option v-for="item in regionOptions.registerCities" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
        <select v-model="registerForm.districtCode" :disabled="!registerForm.cityCode">
          <option value="">请选择区县（可选）</option>
          <option v-for="item in regionOptions.registerDistricts" :key="item.code" :value="item.code">{{ item.name }}</option>
        </select>
      </div>
      <button class="primary wide" :disabled="busy" @click="register">注册并绑定微信</button>
    </div>

    <div class="auth-links">
      <span>已经注册过会员？</span>
      <button class="link-button" @click="navigate('/login')">返回登录</button>
    </div>
  </section>
</div>
</template>
