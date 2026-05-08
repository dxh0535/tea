<script>
export default {
  name: "WechatBindPage",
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
<div class="auth-shell wechat-bind-shell">
  <section class="auth-card wechat-bind-card">
    <div class="wechat-bind-glow"></div>
    <div class="auth-head wechat-bind-head">
      <div>
        <div class="eyebrow">微信绑定</div>
        <h1>{{ wechatBindTitle }}</h1>
        <p>{{ wechatBindHint }}</p>
      </div>
    </div>

    <div class="wechat-member-card">
      <div class="wechat-avatar">
        <img v-if="memberWechatAvatarUrl" :src="memberWechatAvatarUrl" alt="微信头像" />
        <span v-else>{{ profileAvatarInitial }}</span>
      </div>
      <div>
        <strong>{{ profileDisplayName }}</strong>
        <p>{{ profilePhone }}</p>
      </div>
      <span class="wechat-status-pill" :class="{ bound: hasWechatBinding }">
        {{ hasWechatBinding ? "已绑定" : "待绑定" }}
      </span>
    </div>

    <div v-if="wechatBindMessage" class="wechat-bind-message" :class="wechatBindStatus">
      {{ wechatBindMessage }}
    </div>

    <div class="wechat-benefit-grid">
      <div>
        <span>免密登录</span>
        <strong>后续可直接用微信进入</strong>
      </div>
      <div>
        <span>微信支付</span>
        <strong>支付前无需重复授权</strong>
      </div>
      <div>
        <span>资料完善</span>
        <strong>同步头像昵称到个人中心</strong>
      </div>
    </div>

    <div class="wechat-bind-actions">
      <button v-if="!hasWechatBinding" class="primary wide" :disabled="busy" @click="startWechatBinding(wechatBindReturnPath)">
        立即绑定微信
      </button>
      <button v-else class="primary wide" @click="navigate('/')">进入首页</button>
      <button class="ghost wide" @click="skipWechatBinding">
        {{ hasWechatBinding ? "返回首页" : "暂时跳过，进入首页" }}
      </button>
    </div>

    <p v-if="!isWechatBrowser && !hasWechatBinding" class="wechat-browser-tip">
      当前不是微信内置浏览器，无法直接完成微信授权。请复制会员端链接到微信中打开，或先跳过。
    </p>
  </section>
</div>
</template>
