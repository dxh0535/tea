<script>
import { computed } from "vue";

export default {
  name: "MemberBrandHeader",
  props: {
    ctx: {
      type: Object,
      required: true
    },
    showShare: {
      type: Boolean,
      default: true
    }
  },
  setup(props) {
    const homeBrand = computed(() => props.ctx.memberHomeConfig?.value || props.ctx.memberHomeConfig || {});

    function navigate(path) {
      props.ctx.navigate?.(path);
    }

    function share() {
      props.ctx.setFeedback?.("分享功能请在微信中使用");
    }

    return {
      homeBrand,
      navigate,
      share
    };
  }
};
</script>

<template>
  <header class="member-brand-header">
    <div class="member-brand-lockup">
      <span class="member-brand-logo" aria-hidden="true">
        <img v-if="homeBrand.brandLogoImageUrl" :src="homeBrand.brandLogoImageUrl" alt="" />
        <svg v-else viewBox="0 0 48 48">
          <circle cx="24" cy="24" r="19"></circle>
          <path d="M24 35V14"></path>
          <path d="M24 25c-7-1-10-5-11-11 6 1 10 4 11 11Z"></path>
          <path d="M24 26c7-1 10-5 11-11-6 1-10 4-11 11Z"></path>
          <path d="M18 34c4-1 8-1 12 0"></path>
        </svg>
      </span>
      <span class="member-brand-text">
        <strong>{{ homeBrand.brandName || "一方食养馆" }}</strong>
        <em>{{ homeBrand.brandDescription || "一人一方 · 药膳食养会员制" }}</em>
      </span>
    </div>

    <div class="member-brand-actions">
      <button type="button" @click="navigate('/online-chat')" aria-label="客服">
        <svg viewBox="0 0 24 24" aria-hidden="true">
          <path d="M6.5 14.5h-.8a2.2 2.2 0 0 1-2.2-2.2V10A7.5 7.5 0 0 1 18.5 10v2.3a2.2 2.2 0 0 1-2.2 2.2h-.8"></path>
          <path d="M6.5 14.5v-4.2a1.6 1.6 0 0 1 1.6-1.6h.6v7.4h-.6a1.6 1.6 0 0 1-1.6-1.6Z"></path>
          <path d="M15.3 16.1h.6a1.6 1.6 0 0 0 1.6-1.6v-4.2a1.6 1.6 0 0 0-1.6-1.6h-.6v7.4Z"></path>
        </svg>
        <span>客服</span>
      </button>
      <button v-if="showShare" type="button" @click="share" aria-label="分享">
        <svg viewBox="0 0 24 24" aria-hidden="true">
          <path d="M15 5h4v4"></path>
          <path d="M10 14 19 5"></path>
          <path d="M18 13v5.5A1.5 1.5 0 0 1 16.5 20h-11A1.5 1.5 0 0 1 4 18.5v-11A1.5 1.5 0 0 1 5.5 6H11"></path>
        </svg>
        <span>分享</span>
      </button>
    </div>
  </header>
</template>
