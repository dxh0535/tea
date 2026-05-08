<script>
export default {
  name: "LoginPage",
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
        <div class="eyebrow">会员登录</div>
        <h1>登录食疗养生平台</h1>
        <p>登录后即可进入“我要食疗”、查看调理记录、申请成为健康管家，并继续当前接诊流程。</p>
      </div>
    </div>

    <div class="form-stack">
      <input v-model="loginForm.phone" placeholder="请输入手机号" />
      <input v-model="loginForm.password" type="password" placeholder="请输入密码" />
      <button class="primary wide" :disabled="busy" @click="login">立即登录</button>
    </div>

    <div class="auth-links">
      <span>还没有会员账号？</span>
      <button class="link-button" @click="navigate('/register')">立即注册</button>
    </div>
  </section>
</div>

</template>
