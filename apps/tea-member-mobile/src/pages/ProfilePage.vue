<script>
export default {
  name: "ProfilePage",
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
  <section class="record-page-card profile-page-card app-profile-page">
    <section class="profile-hero-card">
      <div class="profile-hero-top">
        <div class="profile-avatar-large">
          <img v-if="memberWechatAvatarUrl" :src="memberWechatAvatarUrl" alt="微信头像" />
          <span v-else>{{ profileAvatarInitial }}</span>
        </div>
        <div class="profile-hero-copy">
          <div class="eyebrow">个人中心</div>
          <h2>{{ profileDisplayName }}</h2>
          <p>{{ profilePhone }}</p>
        </div>
        <button class="profile-wechat-pill" type="button" @click="startWechatBinding('/profile')">
          {{ hasWechatBinding ? "已绑微信" : "绑定微信" }}
        </button>
      </div>
      <div class="profile-hero-meta">
        <span>{{ promotionRoleLabel }}</span>
        <span>{{ promotionStatusLabel }}</span>
        <button type="button" @click="navigate('/address-settings')">{{ profileAddressSummary }}</button>
      </div>
    </section>

    <section class="profile-assets-card">
      <div class="profile-section-title">
        <strong>我的资产</strong>
        <span>零钱、红包、积分一眼看清</span>
      </div>
      <div class="profile-assets-grid">
        <button
          v-for="asset in profileAssetCards"
          :key="asset.key"
          class="profile-asset-item"
          :class="asset.tone"
          type="button"
          @click="navigate(asset.route)"
        >
          <span>{{ asset.title }}</span>
          <strong>{{ asset.value }}</strong>
          <em>{{ asset.hint }}</em>
        </button>
      </div>
    </section>

    <section class="profile-menu-card profile-group-card">
      <div class="profile-group-title">健康服务</div>
      <button class="profile-menu-item" @click="navigate('/records')">
        <div>
          <strong>调理记录</strong>
          <span>查看历次健康评估、调理方案与订单支付情况</span>
        </div>
        <em>进入</em>
      </button>
      <button class="profile-menu-item" @click="navigate('/invite-code')">
        <div>
          <strong>健康邀请码</strong>
          <span>邀请好友注册后自动绑定你的推广关系</span>
        </div>
        <em>进入</em>
      </button>
    </section>

    <section class="profile-menu-card profile-group-card">
      <div class="profile-group-title">推广中心</div>
      <button class="profile-menu-item" @click="navigate(promotionEntryPath)">
        <div>
          <strong>我的推广</strong>
          <span>{{ hasPromotionIdentity ? "查看推广概览和当前推广状态" : "申请成为健康管家" }}</span>
        </div>
        <em>进入</em>
      </button>
      <button class="profile-menu-item" @click="navigate('/settlement-records')">
        <div>
          <strong>结算记录</strong>
          <span>查看历史结算单、结算金额和完成时间</span>
        </div>
        <em>进入</em>
      </button>
    </section>

    <section class="profile-menu-card profile-group-card">
      <div class="profile-group-title">账户设置</div>
      <button class="profile-menu-item" @click="navigate('/address-settings')">
        <div>
          <strong>地址设置</strong>
          <span>{{ profileCityName === "未设置" ? "完善收货地区与详细地址" : profileCityName }}</span>
        </div>
        <em>设置</em>
      </button>
      <button class="profile-menu-item" @click="startWechatBinding('/profile')">
        <div>
          <strong>{{ hasWechatBinding ? "微信已绑定" : "绑定微信" }}</strong>
          <span>{{ hasWechatBinding ? "已保存微信头像、昵称和 openid，可用于公众号支付" : "绑定后可在公众号内使用微信支付" }}</span>
        </div>
        <em>{{ hasWechatBinding ? "重绑" : "绑定" }}</em>
      </button>
      <button class="profile-menu-item" @click="logout">
        <div>
          <strong>退出登录</strong>
          <span>退出当前会员账号，返回登录页面</span>
        </div>
        <em>退出</em>
      </button>
    </section>
  </section>
</div>
</template>
