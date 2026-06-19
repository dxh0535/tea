<script>
export default {
  name: "InviteCodePage",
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
<div class="phone-shell promotion-utility-shell invite-code-shell">
  <section class="record-page-card">
    <div class="page-head">
      <div>
        <div class="eyebrow">健康邀请码</div>
      </div>
      <button class="ghost small" @click="navigate('/profile')">个人中心</button>
    </div>

    <section class="info-card detail-card">
      <div class="section-head"><div class="eyebrow">邀请码说明</div></div>
      <p class="invite-tip">邀请好友通过你的专属注册链接完成注册后，系统会自动绑定你的推广关系。</p>
    </section>

    <section class="info-card detail-card invite-card">
      <div class="section-head"><div class="eyebrow">注册链接二维码</div></div>
      <div v-if="inviteQrCodeDataUrl" class="invite-qr-shell">
        <img :src="inviteQrCodeDataUrl" alt="健康邀请码二维码" class="invite-qr-image" />
      </div>
      <div v-else class="empty-box section-empty">邀请码生成中，请稍后再试</div>

      <div class="invite-code-box">
        <span>邀请码</span>
        <strong>{{ inviteCode || "--" }}</strong>
      </div>

      <div class="invite-link-box">
        <span>完整注册链接</span>
        <p>{{ inviteRegisterUrl || "暂无注册链接" }}</p>
      </div>

      <button class="primary wide" :disabled="!inviteRegisterUrl" @click="copyInviteLink">复制注册链接</button>
    </section>
  </section>
</div>
</template>
