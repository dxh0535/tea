<script>
import { computed } from "vue";

const iconPaths = {
  settings: ["M12 8.5a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7Z", "M19.4 15a1.8 1.8 0 0 0 .36 1.98l.05.05a2.1 2.1 0 0 1-2.97 2.97l-.05-.05a1.8 1.8 0 0 0-1.98-.36 1.8 1.8 0 0 0-1.08 1.65V21a2.1 2.1 0 0 1-4.2 0v-.08a1.8 1.8 0 0 0-1.08-1.65 1.8 1.8 0 0 0-1.98.36l-.05.05a2.1 2.1 0 0 1-2.97-2.97l.05-.05a1.8 1.8 0 0 0 .36-1.98 1.8 1.8 0 0 0-1.65-1.08H2a2.1 2.1 0 0 1 0-4.2h.08a1.8 1.8 0 0 0 1.65-1.08 1.8 1.8 0 0 0-.36-1.98l-.05-.05a2.1 2.1 0 0 1 2.97-2.97l.05.05a1.8 1.8 0 0 0 1.98.36 1.8 1.8 0 0 0 1.08-1.65V2a2.1 2.1 0 0 1 4.2 0v.08a1.8 1.8 0 0 0 1.08 1.65 1.8 1.8 0 0 0 1.98-.36l.05-.05a2.1 2.1 0 0 1 2.97 2.97l-.05.05a1.8 1.8 0 0 0-.36 1.98 1.8 1.8 0 0 0 1.65 1.08H22a2.1 2.1 0 0 1 0 4.2h-.08A1.8 1.8 0 0 0 19.4 15Z"],
  bell: ["M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9Z", "M13.8 21a2 2 0 0 1-3.6 0"],
  order: ["M8 3h8l1.5 2H20v16H4V5h2.5L8 3Z", "M8 9h8", "M8 13h8", "M8 17h5"],
  calendar: ["M7 3v4", "M17 3v4", "M4 8h16", "M5 5h14v16H5z", "M9 14l2 2 4-5"],
  feedback: ["M5 5h14v11H8l-3 3V5Z", "M8 9h8", "M8 12h5"],
  family: ["M8.5 12a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7Z", "M15.5 11a3 3 0 1 0 0-6", "M3 21a5.5 5.5 0 0 1 11 0", "M13.5 17a5 5 0 0 1 7.5 4"],
  coupon: ["M4 7a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v3a2 2 0 0 0 0 4v3a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2v-3a2 2 0 0 0 0-4V7Z", "M9 9h.01", "M15 15h.01", "M15 9l-6 6"],
  bag: ["M6 8h12l-1 13H7L6 8Z", "M9 8a3 3 0 0 1 6 0", "M9 13h6"],
  location: ["M12 21s7-5.2 7-11a7 7 0 1 0-14 0c0 5.8 7 11 7 11Z", "M12 12.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z"],
  headset: ["M4 13v-1a8 8 0 0 1 16 0v1", "M4 13h3v6H4z", "M17 13h3v6h-3z", "M20 18a4 4 0 0 1-4 4h-3"],
  tea: ["M6 10h10a5 5 0 0 1-10 0Z", "M16 10h2.2a2.3 2.3 0 0 1 0 4.6H16", "M7 18h8", "M8 6c-.8-.8-.8-1.7 0-2.5", "M12 6c-.8-.8-.8-1.7 0-2.5"],
  doctor: ["M8 20v-3a4 4 0 0 1 8 0v3", "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8Z", "M4 20h16", "M18 9h3", "M19.5 7.5v3"],
  cake: ["M4 11h16v9H4z", "M4 15h16", "M8 11V8", "M12 11V8", "M16 11V8", "M7 6h2", "M11 6h2", "M15 6h2"],
  shield: ["M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10Z", "M9 12l2 2 4-5"],
  info: ["M12 17v-6", "M12 7h.01", "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20Z"],
  leaf: ["M5 19c8.5-.5 13-5 14-14-9 1-13.5 5.5-14 14Z", "M5 19c3-4 6-7 10-10"],
  wallet: ["M4 7h16v12H4z", "M4 10h16", "M15 15h3"],
  gift: ["M4 9h16v11H4z", "M3 9h18", "M12 9v11", "M8 5c0-1.1.9-2 2-2 1.6 0 2 2 2 4-2 0-4-.4-4-2Z", "M16 5c0-1.1-.9-2-2-2-1.6 0-2 2-2 4 2 0 4-.4 4-2Z"],
  invite: ["M12 12a4 4 0 1 0-4-4 4 4 0 0 0 4 4Z", "M4 21a8 8 0 0 1 16 0", "M19 8h3", "M20.5 6.5v3"],
  chart: ["M4 19h16", "M7 16v-5", "M12 16V7", "M17 16v-8"],
  logout: ["M10 17l5-5-5-5", "M15 12H3", "M21 4v16"]
};

function unwrap(source) {
  return source && typeof source === "object" && "value" in source ? source.value : source;
}

function firstText(...values) {
  return values.map((value) => String(value || "").trim()).find(Boolean) || "";
}

function readNumber(source, ...keys) {
  const object = source || {};
  const value = keys.map((key) => object[key]).find((item) => item !== undefined && item !== null && item !== "");
  return Number(value || 0);
}

export default {
  name: "ProfilePage",
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const state = props.ctx;
    const currentRecordData = computed(() => unwrap(state.currentRecord) || null);
    const records = computed(() => unwrap(state.historyRecords) || []);
    const memberData = computed(() => unwrap(state.member) || {});
    const displayName = computed(() => unwrap(state.profileDisplayName) || "会员用户");
    const phoneText = computed(() => unwrap(state.profilePhone) || "--");
    const avatarInitial = computed(() => unwrap(state.profileAvatarInitial) || "我");
    const avatarUrl = computed(() => unwrap(state.memberWechatAvatarUrl) || "");
    const isWechatBound = computed(() => Boolean(unwrap(state.hasWechatBinding)));
    const roleLabel = computed(() => unwrap(memberData.value.levelKey || memberData.value.LevelKey) || "普通会员");
    const directionText = computed(() => {
      const groupTitle = firstText(currentRecordData.value?.symptomGroups?.[0]?.title);
      const [, secondaryName] = groupTitle.split("/").map((item) => item.trim());
      const fallback = firstText(currentRecordData.value?.symptomGroups?.[0]?.symptoms?.[0], unwrap(state.profileCityName));
      if (secondaryName && fallback) return `${secondaryName} · ${fallback}`;
      if (secondaryName) return secondaryName;
      return "脾胃轻养 · 女士气色";
    });
    const totalSpent = computed(() =>
      records.value.reduce((total, record) => total + readNumber(record, "actualPaymentAmount", "totalPrice", "payableAmount"), 0)
    );
    const orderCount = computed(() => records.value.filter((record) => record?.planItems?.length || record?.paymentStatus).length || Number(unwrap(state.historyRecordCount) || 0));
    const therapyDays = computed(() => Number(currentRecordData.value?.days || unwrap(state.historyRecordTotalDays) || 0));
    const planStage = computed(() => Math.min(3, Math.max(1, Math.ceil((therapyDays.value || 14) / 14))));
    const planProgress = computed(() => Math.min(96, Math.max(18, Math.round(((therapyDays.value || 14) / 42) * 100))));
    const persistedDays = computed(() => Math.max(1, Math.round(planProgress.value * 0.42)));
    const nextReviewDate = computed(() => {
      const parseTime = typeof state.parseTimeValue === "function" ? state.parseTimeValue : (value) => Date.parse(value);
      const sourceTime = parseTime(currentRecordData.value?.endedAt || currentRecordData.value?.queuedAt);
      const date = Number.isFinite(sourceTime) && sourceTime > 0 ? new Date(sourceTime) : new Date();
      date.setDate(date.getDate() + 28);
      return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
    });
    const serviceRecords = computed(() =>
      records.value.slice(0, 2).map((record) => ({
        id: record.id,
        title: firstText(record.planItems?.[0]?.name, record.planItems?.[0]?.productName, record.planItems?.[0]?.ProductName, "食养调理方案"),
        status: record.paymentStatus === "paid" ? "已反馈" : "待复评",
        statusTone: record.paymentStatus === "paid" ? "done" : "pending",
        time: state.formatRecordDate ? state.formatRecordDate(record.endedAt || record.queuedAt) : firstText(record.endedAt, record.queuedAt, "--"),
        route: record.id ? `/records/${record.id}` : "/records"
      }))
    );
    const memberLevel = computed(() => {
      if (totalSpent.value >= 6000) return "季度会员";
      if (totalSpent.value >= 2000) return "食养会员";
      return roleLabel.value;
    });
    const quickActions = [
      { key: "orders", label: "我的订单", icon: "order", route: "/records" },
      { key: "constitution", label: "我的体质", icon: "leaf", route: "/my-constitution" },
      { key: "appointments", label: "我的预约", icon: "calendar", route: "/consultation" },
      { key: "feedback", label: "客户反馈", icon: "feedback", route: "/customer-feedbacks" },
      { key: "classroom", label: "我的课堂", icon: "tea", route: "/classroom/my" },
      { key: "family", label: "家庭成员", icon: "family" },
      { key: "coupon", label: "优惠券", icon: "coupon" },
      { key: "points", label: "积分商城", icon: "bag" },
      { key: "address", label: "收货地址", icon: "location", route: "/address-settings" },
      { key: "chat", label: "在线咨询", icon: "headset", route: "/online-chat" }
    ];
    const benefits = [
      { key: "tea", title: "专属茶饮价", hint: "专享优惠", icon: "tea" },
      { key: "doctor", title: "食养师咨询", hint: "一对一解答", icon: "doctor", route: "/online-chat" },
      { key: "remind", title: "复评提醒", hint: "贴心跟进", icon: "bell" },
      { key: "birthday", title: "生日礼遇", hint: "专属关怀", icon: "cake" }
    ];
    const settings = [
      { key: "support", label: "联系客服", icon: "headset", route: "/online-chat" },
      { key: "privacy", label: "隐私设置", icon: "shield" },
      { key: "about", label: "关于我们", icon: "info" }
    ];
    const allFeatureGroups = computed(() => [
      {
        key: "assets",
        title: "我的资产",
        items: [
          { key: "wallet", label: "零钱", hint: "余额明细与可用金额", icon: "wallet", route: "/wallet" }
        ]
      },
      {
        key: "health",
        title: "健康服务",
        items: [
          { key: "records", label: "调理记录", hint: "健康评估、方案与订单", icon: "order", route: "/records" },
          { key: "constitution", label: "我的体质", hint: "当前体质与历史检测结果", icon: "leaf", route: "/my-constitution" },
          { key: "appointment", label: "我的预约", hint: "发起视频接诊或调理咨询", icon: "calendar", route: "/consultation" },
          { key: "feedback", label: "客户反馈", hint: "查看精选反馈案例", icon: "feedback", route: "/customer-feedbacks" },
          { key: "chat", label: "在线咨询", hint: "和顾问在线沟通", icon: "headset", route: "/online-chat" },
          { key: "invite", label: "健康邀请码", hint: "邀请好友注册并绑定关系", icon: "invite", route: "/invite-code" }
        ]
      },
      {
        key: "classroom",
        title: "课堂学习",
        items: [
          { key: "classroom-home", label: "我的课堂", hint: "继续学习和查看课堂资产", icon: "tea", route: "/classroom/my" },
          { key: "classroom-learning", label: "我的学习记录", hint: "查看视频进度与学完状态", icon: "calendar", route: "/classroom/my" },
          { key: "classroom-topics", label: "已购专题", hint: "查看已解锁专题课程", icon: "bag", route: "/classroom/my" },
          { key: "classroom-favorites", label: "我的收藏", hint: "快速回看收藏内容", icon: "leaf", route: "/classroom/my" }
        ]
      },
      {
        key: "account",
        title: "账户设置",
        items: [
          { key: "address", label: "收货地址", hint: "设置收货地区与详细地址", icon: "location", route: "/address-settings" },
          { key: "wechat", label: isWechatBound.value ? "微信已绑定" : "绑定微信", hint: isWechatBound.value ? "重绑微信授权信息" : "绑定后可用于微信支付", icon: "settings", action: "wechat" },
          { key: "logout", label: "退出登录", hint: "退出当前会员账号", icon: "logout", action: "logout", danger: true }
        ]
      }
    ]);

    function formatCurrency(value) {
      return typeof state.formatCurrency === "function" ? state.formatCurrency(value) : `¥${Number(value || 0).toFixed(2)}`;
    }

    function showMessage(message) {
      if (state.feedback && typeof state.feedback === "object" && "value" in state.feedback) {
        state.feedback.value = message;
      }
    }

    function go(route) {
      if (route && typeof state.navigate === "function") {
        state.navigate(route);
      }
    }

    function handleEntry(entry) {
      if (entry.route) {
        go(entry.route);
        return;
      }
      showMessage(`${entry.label || entry.title}功能正在准备中`);
    }

    function bindWechat() {
      if (typeof state.startWechatBinding === "function") {
        state.startWechatBinding("/profile");
      }
    }

    function logout() {
      if (typeof state.logout === "function") {
        state.logout();
      }
    }

    function handleFeature(feature) {
      if (feature.action === "wechat") {
        bindWechat();
        return;
      }
      if (feature.action === "logout") {
        logout();
        return;
      }
      handleEntry(feature);
    }

    return {
      allFeatureGroups,
      avatarInitial,
      avatarUrl,
      benefits,
      bindWechat,
      directionText,
      displayName,
      formatCurrency,
      go,
      handleEntry,
      handleFeature,
      iconPaths,
      isWechatBound,
      memberData,
      memberLevel,
      nextReviewDate,
      orderCount,
      persistedDays,
      phoneText,
      planProgress,
      planStage,
      quickActions,
      serviceRecords,
      settings,
      totalSpent,
      unwrap
    };
  }
};
</script>

<template>
<div class="member-profile-shell">
  <main class="member-profile-main">
    <section class="member-card member-hero-card">
      <div class="member-avatar-wrap">
        <div class="member-avatar">
          <img v-if="avatarUrl" :src="avatarUrl" alt="会员头像" />
          <span v-else>{{ avatarInitial }}</span>
        </div>
        <i aria-hidden="true">
          <svg viewBox="0 0 24 24">
            <path v-for="path in iconPaths.leaf" :key="path" :d="path"></path>
          </svg>
        </i>
      </div>
      <div class="member-hero-info">
        <div class="member-name-line">
          <h1>{{ displayName }}</h1>
          <button type="button" @click="bindWechat">{{ isWechatBound ? "微信已绑" : "绑定微信" }}</button>
        </div>
        <p>当前方向：{{ directionText }}</p>
        <span>{{ phoneText }}</span>
      </div>
      <div class="member-tea-scene" aria-hidden="true">
        <span class="scene-leaf leaf-a"></span>
        <span class="scene-leaf leaf-b"></span>
        <span class="scene-cup"></span>
        <span class="scene-saucer"></span>
        <span class="scene-date date-a"></span>
        <span class="scene-date date-b"></span>
      </div>
    </section>

    <section class="member-card member-plan-card">
      <div class="member-section-head">
        <div>
          <span class="section-leaf" aria-hidden="true"></span>
          <h2>我的食养档案</h2>
          <em>{{ directionText }}</em>
        </div>
        <p>下次复评：{{ nextReviewDate }}</p>
      </div>
      <div class="member-plan-body">
        <div class="member-plan-progress-copy">
          <strong>方案第 <b>{{ planStage }}</b> 阶段 <span>（共 3 阶段）</span></strong>
          <div class="member-progress-track">
            <span :style="{ width: `${planProgress}%` }"></span>
          </div>
          <p>已坚持 {{ persistedDays }} 天，继续加油哦～</p>
        </div>
        <div class="member-plan-illustration" aria-hidden="true">
          <span></span>
        </div>
        <button type="button" @click="go('/records')">查看方案</button>
      </div>
    </section>

    <section class="member-card member-quick-card">
      <button
        v-for="action in quickActions"
        :key="action.key"
        type="button"
        @click="handleEntry(action)"
      >
        <span class="member-icon-disc">
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path v-for="path in iconPaths[action.icon]" :key="path" :d="path"></path>
          </svg>
        </span>
        <strong>{{ action.label }}</strong>
      </button>
    </section>

    <section class="member-card member-benefits-card">
      <div class="member-section-head compact">
        <div>
          <span class="section-leaf" aria-hidden="true"></span>
          <h2>会员权益</h2>
        </div>
        <button type="button" @click="handleEntry({ label: '全部权益' })">查看全部权益</button>
      </div>
      <div class="member-benefit-grid">
        <button
          v-for="benefit in benefits"
          :key="benefit.key"
          type="button"
          @click="handleEntry(benefit)"
        >
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path v-for="path in iconPaths[benefit.icon]" :key="path" :d="path"></path>
          </svg>
          <span>
            <strong>{{ benefit.title }}</strong>
            <em>{{ benefit.hint }}</em>
          </span>
        </button>
      </div>
    </section>

    <section class="member-card member-recent-card">
      <div class="member-section-head compact">
        <div>
          <span class="section-medal" aria-hidden="true"></span>
          <h2>最近服务记录</h2>
        </div>
        <button type="button" @click="go('/records')">全部记录</button>
      </div>
      <div v-if="serviceRecords.length" class="member-service-list">
        <button
          v-for="record in serviceRecords"
          :key="record.id"
          type="button"
          @click="go(record.route)"
        >
          <span class="service-thumb" aria-hidden="true"></span>
          <span class="service-copy">
            <strong>{{ record.title }} · <em :class="record.statusTone">{{ record.status }}</em></strong>
            <small>{{ record.time }}</small>
          </span>
          <i>查看详情</i>
        </button>
      </div>
      <div v-else class="member-empty-service">
        暂无服务记录，完成一次食养咨询后会展示在这里。
      </div>
    </section>

    <section class="member-card member-settings-card">
      <button
        v-for="entry in settings"
        :key="entry.key"
        type="button"
        @click="handleEntry(entry)"
      >
        <svg viewBox="0 0 24 24" aria-hidden="true">
          <path v-for="path in iconPaths[entry.icon]" :key="path" :d="path"></path>
        </svg>
        <span>{{ entry.label }}</span>
        <em>›</em>
      </button>
    </section>

    <section class="member-card member-all-features-card">
      <div class="member-section-head compact">
        <div>
          <span class="section-leaf" aria-hidden="true"></span>
          <h2>全部功能</h2>
        </div>
      </div>
      <div class="member-feature-groups">
        <div
          v-for="group in allFeatureGroups"
          :key="group.key"
          class="member-feature-group"
        >
          <h3>{{ group.title }}</h3>
          <button
            v-for="feature in group.items"
            :key="feature.key"
            type="button"
            :class="{ danger: feature.danger }"
            @click="handleFeature(feature)"
          >
            <span class="member-feature-icon">
              <svg viewBox="0 0 24 24" aria-hidden="true">
                <path v-for="path in iconPaths[feature.icon]" :key="path" :d="path"></path>
              </svg>
            </span>
            <span class="member-feature-copy">
              <strong>{{ feature.label }}</strong>
              <em>{{ feature.hint }}</em>
            </span>
            <i>›</i>
          </button>
        </div>
      </div>
    </section>
  </main>
</div>
</template>
