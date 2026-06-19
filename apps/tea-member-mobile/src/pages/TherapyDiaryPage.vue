<script>
import { computed, ref } from "vue";
import MemberBrandHeader from "../components/MemberBrandHeader.vue";

export default {
  name: "TherapyDiaryPage",
  components: {
    MemberBrandHeader
  },
  props: {
    ctx: {
      type: Object,
      required: true
    }
  },
  setup(props) {
    const activeFilter = ref("全部");
    const feedbackData = computed(() => props.ctx.featuredDiaryData?.value || props.ctx.featuredDiaryData || { items: [] });
    const feedbackItems = computed(() => feedbackData.value.items || []);
    const filters = computed(() => {
      const names = ["全部"];
      for (const item of feedbackItems.value) {
        const name = item.secondaryCategoryName || item.primaryCategoryName;
        if (name && !names.includes(name)) names.push(name);
      }
      if (feedbackItems.value.some((item) => item.hasVideo) && !names.includes("视频案例")) {
        names.push("视频案例");
      }
      return names.slice(0, 7);
    });

    const filteredItems = computed(() => {
      const items = feedbackItems.value;
      if (activeFilter.value === "全部") return items;
      if (activeFilter.value === "视频案例") return items.filter((item) => item.hasVideo);
      return items.filter((item) =>
        [item.primaryCategoryName, item.secondaryCategoryName, ...(item.effectTags || [])].includes(activeFilter.value)
      );
    });

    function dayText(value, fallback = "") {
      const matched = String(value || "").match(/\d+/);
      return matched ? matched[0] : fallback;
    }

    function feedbackDate(value) {
      if (!value) return "--";
      const date = new Date(value);
      if (Number.isNaN(date.getTime())) return String(value);
      return `${date.getFullYear()}-${`${date.getMonth() + 1}`.padStart(2, "0")}-${`${date.getDate()}`.padStart(2, "0")}`;
    }

    function mediaFor(item, stage) {
      const list = stage === "after" ? item.afterMedia || [] : item.beforeMedia || [];
      return list[0] || null;
    }

    function imageFor(item, stage) {
      const media = mediaFor(item, stage);
      return media?.storageUrl || "";
    }

    function isVideo(item, stage) {
      return mediaFor(item, stage)?.mediaType === "video";
    }

    function initials(name) {
      return String(name || "匿名").slice(0, 1);
    }

    function beforeSymptomLines(item) {
      const names = [...(item.commonSymptoms || []), ...(item.extraSymptoms || [])]
        .map((name) => String(name || "").trim())
        .filter(Boolean);
      return names.length ? names : [item.secondaryCategoryName || item.primaryCategoryName || "已记录调理前状态"];
    }

    function planName(item) {
      return item.directionText || item.summary || item.title || item.secondaryCategoryName || "专属茶饮调理方案";
    }

    return {
      ...props.ctx,
      activeFilter,
      filters,
      filteredItems,
      beforeSymptomLines,
      dayText,
      feedbackDate,
      imageFor,
      initials,
      isVideo,
      planName
    };
  }
};
</script>

<template>
<div class="feedback-case-shell">
  <section class="feedback-case-page">
    <MemberBrandHeader :ctx="ctx" />

    <section class="case-feature-card">
      <div class="case-feature-copy">
        <div class="case-feature-kicker">
          <em>真实反馈档案</em>
          <span>已收录 <b>{{ featuredDiaryData.totalCount || featuredDiaryData.items.length }}</b> 条真实反馈</span>
        </div>
        <h1>茶饮反馈案例</h1>
        <p>真实会员饮用记录 · 看看大家前后变化</p>
        <span class="case-feature-note">后台发布精选后，会员端会按调理方向展示前后记录。</span>
      </div>
      <div class="case-feature-art" aria-hidden="true">
        <span class="art-leaf leaf-main"></span>
        <span class="art-leaf leaf-small"></span>
        <span class="art-cup"></span>
        <span class="art-saucer"></span>
        <span class="art-date date-one"></span>
        <span class="art-date date-two"></span>
      </div>
      <div class="case-filter-strip">
        <div class="case-filter-row">
          <button
            v-for="item in filters"
            :key="item"
            type="button"
            :class="{ active: activeFilter === item }"
            @click="activeFilter = item"
          >
            {{ item }}
          </button>
        </div>
      </div>
    </section>

    <div v-if="featuredDiaryLoading" class="case-empty">正在加载客户反馈...</div>

    <div v-else-if="filteredItems.length" class="case-list">
      <article
        v-for="item in filteredItems"
        :key="item.id"
        class="case-card"
        @click="openCustomerFeedbackDetail(item.id)"
      >
        <div class="case-card-top">
          <div class="case-user">
            <div class="case-avatar-wrap">
              <div class="case-avatar">{{ initials(item.anonymousName) }}</div>
              <span class="case-avatar-leaf"></span>
            </div>
            <strong>{{ item.anonymousName || "匿名会员" }}</strong>
            <span>{{ item.ageRange || "年龄未公开" }}</span>
            <span class="case-tag">{{ item.secondaryCategoryName || item.primaryCategoryName || "反馈案例" }}</span>
          </div>

          <div class="case-compare">
            <div class="compare-tile before">
              <img v-if="imageFor(item, 'before')" :src="imageFor(item, 'before')" alt="调理前" />
              <div v-else class="compare-placeholder">调理前</div>
              <span>Day 1</span>
              <i v-if="isVideo(item, 'before')" class="play-dot">▶</i>
              <strong>饮用前</strong>
            </div>
            <div class="compare-arrow">→</div>
            <div class="compare-tile after">
              <img v-if="imageFor(item, 'after')" :src="imageFor(item, 'after')" alt="调理后" />
              <div v-else class="compare-placeholder">调理后</div>
              <span>Day {{ dayText(item.cycleText, "7") }}</span>
              <i v-if="isVideo(item, 'after')" class="play-dot">▶</i>
              <strong>饮用后</strong>
            </div>
          </div>
        </div>

        <div class="case-story-panel">
          <section class="case-story-row before-state">
            <div class="case-story-icon"><span></span></div>
            <div class="case-story-copy">
              <div class="case-story-title">
                <strong>调理前</strong>
                <i></i>
              </div>
              <p v-for="symptom in beforeSymptomLines(item)" :key="`${item.id}-before-${symptom}`">
                {{ symptom }}
              </p>
            </div>
          </section>

          <section class="case-story-row plan-state">
            <div class="case-story-icon"><span></span></div>
            <div class="case-story-copy">
              <div class="case-story-title">
                <strong>调理方案</strong>
                <i></i>
              </div>
              <p>{{ planName(item) }}</p>
            </div>
          </section>
        </div>

        <div class="case-meta-panel">
          <div class="case-meta-item">
            <div class="case-meta-icon calendar-icon"></div>
            <div>
              <span>本次调理周期</span>
              <strong><em>{{ dayText(item.cycleText, "--") }}</em> 天</strong>
            </div>
          </div>
          <div class="case-meta-divider"></div>
          <div class="case-meta-item">
            <div class="case-meta-icon clock-icon"></div>
            <div>
              <span>开始调理时间</span>
              <strong>{{ feedbackDate(item.startTreatmentAt) }}</strong>
            </div>
          </div>
          <div class="case-meta-tea" aria-hidden="true"></div>
        </div>
      </article>
    </div>

    <div v-else class="case-empty">暂无客户反馈，后台发布客户反馈精选后会显示在这里。</div>
  </section>

  <section class="case-bottom-cta">
    <div class="tea-cup"></div>
    <div>
      <strong>想了解自己适合哪款茶饮？</strong>
      <span>专业食养师一对一定制您的专属茶饮方案</span>
    </div>
    <button type="button" @click="navigate('/online-chat')">立即咨询</button>
  </section>
</div>
</template>

<style scoped>
.feedback-case-shell {
  position: relative;
  isolation: isolate;
  min-height: 100vh;
  min-height: 100dvh;
  width: var(--member-shell-width);
  margin: 0 auto;
  padding: 0 0 var(--member-bottom-space);
  color: #17120f;
}

.feedback-case-shell::before {
  content: "";
  position: fixed;
  inset: 0;
  z-index: -1;
  pointer-events: none;
  background:
    radial-gradient(circle at 90% 4%, rgba(255, 124, 80, 0.18), transparent 23%),
    radial-gradient(circle at 8% 8%, rgba(255, 205, 151, 0.22), transparent 28%),
    linear-gradient(180deg, #fff4ed 0%, #f7f9fb 30%, #f3f6f8 100%);
}

.feedback-case-page {
  display: grid;
  gap: 12px;
}

.case-topbar,
.case-brand,
.case-tools,
.case-card,
.case-user,
.case-info,
.case-compare,
.case-bottom-cta {
  display: flex;
  align-items: center;
}

.case-topbar {
  justify-content: space-between;
  gap: 12px;
  padding: 4px 2px 0;
}

.case-brand {
  gap: 10px;
}

.brand-mark {
  display: grid;
  place-items: center;
  width: 38px;
  height: 38px;
  border: 2px solid #c46b1b;
  border-radius: 50%;
  color: #c46b1b;
  font-weight: 900;
}

.case-brand strong {
  display: block;
  font-family: "STSong", "Songti SC", serif;
  font-size: 24px;
  letter-spacing: 2px;
}

.case-brand span,
.case-hero p,
.case-bottom-cta span {
  color: #7f5338;
  font-size: 12px;
}

.case-tools {
  border: 1px solid rgba(196, 139, 88, 0.28);
  border-radius: 16px;
  overflow: hidden;
  background: rgba(255, 255, 255, 0.72);
}

.case-tools button {
  min-width: 48px;
  border: 0;
  background: transparent;
  padding: 8px 9px;
  color: #4a2514;
  font-weight: 800;
}

.case-feature-card {
  position: relative;
  overflow: hidden;
  border: 1px solid rgba(255, 211, 179, 0.86);
  border-radius: 12px;
  background:
    radial-gradient(circle at 94% 20%, rgba(255, 255, 255, 0.92), transparent 22%),
    radial-gradient(circle at 75% 74%, rgba(255, 124, 36, 0.18), transparent 30%),
    linear-gradient(112deg, rgba(255, 254, 249, 0.97) 0%, rgba(255, 241, 221, 0.97) 58%, rgba(255, 217, 184, 0.92) 100%);
  box-shadow:
    inset 0 1px 0 rgba(255, 255, 255, 0.82),
    0 14px 30px rgba(218, 104, 34, 0.11);
}

.case-feature-card {
  min-height: 172px;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 118px;
  align-items: center;
  gap: 12px;
  padding: 18px 14px 14px 18px;
}

.case-feature-card::after {
  content: "";
  position: absolute;
  inset: 0;
  pointer-events: none;
  background:
    linear-gradient(135deg, transparent 0 48%, rgba(255, 184, 113, 0.18) 49% 50%, transparent 51%),
    radial-gradient(ellipse at 80% 18%, rgba(255, 255, 255, 0.4), transparent 26%);
}

.case-feature-copy {
  position: relative;
  z-index: 1;
  min-width: 0;
  display: grid;
  gap: 8px;
  justify-items: start;
}

.case-feature-kicker {
  width: 100%;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  min-width: 0;
}

.case-feature-kicker em {
  flex: 0 0 auto;
  min-height: 25px;
  display: inline-flex;
  align-items: center;
  padding: 0 9px;
  border-radius: 999px;
  color: #d95417;
  background: rgba(255, 248, 239, 0.82);
  border: 1px solid rgba(235, 121, 40, 0.26);
  font-size: 11px;
  font-style: normal;
  font-weight: 950;
  box-shadow: 0 6px 12px rgba(217, 100, 28, 0.06);
}

.case-feature-kicker span {
  min-width: 0;
  color: #4d3528;
  font-size: 12px;
  font-weight: 850;
  text-align: right;
  white-space: nowrap;
}

.case-feature-kicker b {
  color: #e75a1c;
  font-size: 18px;
}

.case-feature-copy h1 {
  margin: 0;
  color: #d83e12;
  font-size: 30px;
  line-height: 1.05;
  font-weight: 950;
  letter-spacing: 0;
  text-shadow: 0 2px 0 rgba(255, 238, 219, 0.9);
}

.case-feature-copy p {
  margin: 0;
  color: #e75a1c;
  font-size: 16px;
  font-weight: 950;
  line-height: 1.25;
}

.case-feature-note {
  max-width: 100%;
  color: #4d3528;
  font-size: 12px;
  font-weight: 850;
  line-height: 1.35;
  white-space: normal;
  overflow-wrap: anywhere;
}

.case-feature-art {
  position: relative;
  z-index: 1;
  width: 118px;
  height: 108px;
}

.art-cup {
  position: absolute;
  right: 12px;
  bottom: 23px;
  width: 82px;
  height: 40px;
  border-radius: 8px 8px 32px 32px;
  border: 2px solid rgba(178, 99, 32, 0.32);
  background:
    radial-gradient(ellipse at 50% 10%, rgba(181, 77, 15, 0.48) 0 30%, transparent 31%),
    linear-gradient(180deg, rgba(255, 247, 231, 0.96), rgba(255, 208, 143, 0.88));
  box-shadow: inset 0 9px 0 rgba(146, 62, 10, 0.25), 0 12px 22px rgba(118, 73, 34, 0.1);
}

.art-cup::before {
  content: "";
  position: absolute;
  right: -19px;
  top: 8px;
  width: 25px;
  height: 20px;
  border-radius: 50%;
  border: 3px solid rgba(198, 112, 33, 0.38);
  border-left: 0;
}

.art-cup::after {
  content: "";
  position: absolute;
  left: 16px;
  top: -28px;
  width: 46px;
  height: 30px;
  border-radius: 999px;
  background:
    radial-gradient(ellipse at 20% 88%, rgba(202, 94, 18, 0.18), transparent 38%),
    radial-gradient(ellipse at 50% 65%, rgba(202, 94, 18, 0.18), transparent 42%),
    radial-gradient(ellipse at 78% 88%, rgba(202, 94, 18, 0.14), transparent 36%);
  filter: blur(1px);
}

.art-saucer {
  position: absolute;
  right: 2px;
  bottom: 13px;
  width: 100px;
  height: 17px;
  border-radius: 999px;
  border: 2px solid rgba(185, 104, 37, 0.22);
  border-top: 0;
}

.art-date {
  position: absolute;
  bottom: 8px;
  width: 15px;
  height: 11px;
  border-radius: 999px;
  background: radial-gradient(circle at 35% 35%, #f0a545, #bd5a14 72%);
}

.date-one {
  right: 96px;
}

.date-two {
  right: 5px;
}

.art-leaf {
  position: absolute;
  width: 54px;
  height: 24px;
  border-radius: 999px 0 999px 0;
  background: rgba(210, 151, 75, 0.24);
  transform-origin: center;
}

.leaf-main {
  right: 68px;
  top: 20px;
  transform: rotate(12deg);
}

.leaf-small {
  right: 48px;
  top: 35px;
  width: 36px;
  height: 18px;
  transform: rotate(-18deg);
}

.case-filter-strip {
  position: relative;
  z-index: 1;
  grid-column: 1 / -1;
  width: 100%;
  display: flex;
  align-items: center;
  min-width: 0;
  margin-top: -2px;
}

.case-filter-row {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-wrap: nowrap;
  gap: 8px;
  overflow-x: auto;
  padding: 0 0 2px;
  scrollbar-width: none;
}

.case-filter-row::-webkit-scrollbar {
  display: none;
}

.case-filter-row button {
  flex: 0 0 auto;
  min-height: 31px;
  border: 1px solid rgba(235, 121, 40, 0.24);
  border-radius: 999px;
  background: rgba(255, 248, 239, 0.84);
  color: #d95417;
  padding: 0 12px;
  font-size: 12px;
  font-weight: 950;
  box-shadow: 0 6px 12px rgba(217, 100, 28, 0.06);
}

.case-filter-row button.active {
  border-color: transparent;
  background: linear-gradient(135deg, #ff9a2c, #f04d0d);
  color: #fff;
  box-shadow: 0 10px 20px rgba(235, 90, 15, 0.2);
}

.case-list {
  display: grid;
  gap: 12px;
}

.case-card {
  position: relative;
  display: grid;
  gap: 12px;
  padding: 14px 12px 12px;
  overflow: hidden;
  border: 1px solid rgba(255, 255, 255, 0.9);
  border-radius: 18px;
  background: rgba(255, 255, 255, 0.94);
  box-shadow: 0 14px 34px rgba(74, 87, 104, 0.08);
  cursor: pointer;
}

.case-card::before {
  display: none;
}

.case-card-top {
  position: relative;
  z-index: 1;
  display: grid;
  grid-template-columns: 76px minmax(0, 1fr);
  gap: 12px;
  align-items: center;
}

.case-user {
  min-width: 0;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 7px;
  text-align: center;
}

.case-avatar-wrap {
  position: relative;
  width: 62px;
  height: 62px;
}

.case-avatar {
  display: grid;
  place-items: center;
  width: 62px;
  height: 62px;
  border-radius: 18px;
  background:
    radial-gradient(circle at 34% 26%, rgba(255, 255, 255, 0.68), transparent 32%),
    linear-gradient(135deg, #ffc179, #f08124);
  color: #fff;
  font-size: 24px;
  font-weight: 950;
  box-shadow: 0 10px 22px rgba(222, 111, 34, 0.12);
}

.case-avatar-leaf {
  position: absolute;
  right: 1px;
  bottom: 1px;
  width: 18px;
  height: 18px;
  border: 2px solid rgba(255, 255, 255, 0.9);
  border-radius: 50%;
  background: linear-gradient(135deg, #ffad43, #ee7419);
  transform: rotate(-18deg);
}

.case-user strong {
  max-width: 100%;
  overflow: hidden;
  color: #201612;
  font-size: 16px;
  line-height: 1.18;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-weight: 950;
}

.case-user span {
  color: #6f6a64;
  font-size: 12px;
  line-height: 1.2;
}

.case-tag {
  width: fit-content;
  max-width: 100%;
  padding: 5px 8px;
  border-radius: 999px;
  background: rgba(255, 248, 239, 0.9);
  color: #d95417 !important;
  font-size: 11px !important;
  font-weight: 950;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.case-compare {
  position: relative;
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  min-width: 0;
  gap: 9px;
  align-items: stretch;
}

.compare-tile {
  position: relative;
  min-width: 0;
  overflow: hidden;
  border-radius: 12px;
  background: #eef1f4;
  aspect-ratio: 0.78;
  box-shadow: 0 10px 20px rgba(74, 87, 104, 0.08);
}

.compare-tile img,
.compare-placeholder {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.compare-placeholder {
  display: grid;
  place-items: center;
  background:
    radial-gradient(circle at 72% 16%, rgba(255, 255, 255, 0.72), transparent 30%),
    linear-gradient(145deg, #f7f9fb, #e9eef2);
  color: #777f87;
  font-weight: 950;
}

.compare-tile span {
  position: absolute;
  left: 0;
  top: 0;
  min-width: 52px;
  padding: 7px 10px 8px;
  border-radius: 0 0 13px 0;
  background: rgba(80, 86, 94, 0.68);
  color: #fff;
  font-size: 15px;
  font-weight: 900;
  text-shadow: 0 1px 4px rgba(0, 0, 0, 0.28);
}

.compare-tile.after span {
  background: linear-gradient(135deg, rgba(255, 119, 49, 0.92), rgba(233, 75, 16, 0.92));
}

.compare-tile strong {
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  padding: 10px 6px;
  background: rgba(73, 61, 52, 0.72);
  color: #fff;
  font-size: 14px;
  text-align: center;
}

.compare-tile.after strong {
  background: linear-gradient(135deg, rgba(242, 91, 33, 0.94), rgba(226, 55, 10, 0.94));
}

.compare-arrow {
  position: absolute;
  left: 50%;
  top: 50%;
  z-index: 1;
  display: grid;
  place-items: center;
  width: 38px;
  height: 38px;
  border-radius: 50%;
  background: #fff;
  color: #f04d0d;
  font-size: 24px;
  font-weight: 900;
  box-shadow: 0 8px 18px rgba(74, 87, 104, 0.16);
  transform: translate(-50%, -50%);
}

.play-dot {
  position: absolute;
  left: 50%;
  top: 50%;
  display: grid;
  place-items: center;
  width: 36px;
  height: 36px;
  border: 2px solid rgba(255, 255, 255, 0.92);
  border-radius: 50%;
  background: rgba(0, 0, 0, 0.24);
  color: #fff;
  font-size: 14px;
  font-style: normal;
  transform: translate(-50%, -50%);
}

.case-story-panel {
  position: relative;
  z-index: 1;
  display: grid;
  gap: 0;
  padding: 12px 12px;
  border: 1px solid rgba(235, 239, 243, 0.92);
  border-radius: 12px;
  background: linear-gradient(180deg, rgba(250, 252, 254, 0.96), rgba(255, 255, 255, 0.98));
  box-shadow: none;
}

.case-story-row {
  display: grid;
  grid-template-columns: 68px minmax(0, 1fr);
  gap: 12px;
  min-width: 0;
  padding: 8px 0;
}

.case-story-row + .case-story-row {
  border-top: 1px solid rgba(229, 233, 237, 0.9);
  padding-top: 14px;
}

.case-story-icon {
  display: grid;
  place-items: center;
  width: 58px;
  height: 58px;
  border-radius: 50%;
}

.case-story-icon span {
  position: relative;
  display: block;
  width: 32px;
  height: 32px;
}

.before-state .case-story-icon {
  background: #fff0eb;
  color: #f06417;
}

.before-state .case-story-icon span {
  border: 3px solid currentColor;
  border-radius: 50% 45% 42% 50%;
  border-right-color: transparent;
}

.before-state .case-story-icon span::before,
.before-state .case-story-icon span::after {
  content: "";
  position: absolute;
  border: 2px solid currentColor;
}

.before-state .case-story-icon span::before {
  left: 8px;
  top: 7px;
  width: 13px;
  height: 10px;
  border-radius: 50%;
}

.before-state .case-story-icon span::after {
  left: 4px;
  bottom: -7px;
  width: 19px;
  height: 9px;
  border-top: 0;
  border-radius: 0 0 10px 10px;
}

.plan-state .case-story-icon {
  background: #fff0df;
  color: #f06417;
}

.plan-state .case-story-icon span {
  width: 32px;
  height: 22px;
  border: 3px solid currentColor;
  border-top: 0;
  border-radius: 0 0 11px 11px;
}

.plan-state .case-story-icon span::before {
  content: "";
  position: absolute;
  right: -11px;
  top: 3px;
  width: 11px;
  height: 11px;
  border: 3px solid currentColor;
  border-left: 0;
  border-radius: 0 999px 999px 0;
}

.plan-state .case-story-icon span::after {
  content: "";
  position: absolute;
  left: 3px;
  top: -17px;
  width: 24px;
  height: 12px;
  border-radius: 999px;
  background:
    radial-gradient(ellipse at 18% 100%, currentColor, transparent 38%),
    radial-gradient(ellipse at 50% 100%, currentColor, transparent 40%),
    radial-gradient(ellipse at 82% 100%, currentColor, transparent 38%);
  opacity: 0.64;
}

.case-story-copy {
  min-width: 0;
  display: grid;
  align-content: center;
  gap: 6px;
}

.case-story-title {
  display: flex;
  align-items: center;
  gap: 10px;
}

.case-story-title strong {
  flex: 0 0 auto;
  color: #201612;
  font-size: 17px;
  line-height: 1;
  font-weight: 900;
}

.case-story-title i {
  height: 3px;
  flex: 1;
  border-bottom: 2px solid rgba(229, 233, 237, 0.9);
  transform: translateY(1px);
}

.plan-state .case-story-title i {
  border-bottom-color: rgba(255, 211, 179, 0.86);
}

.case-story-copy p {
  margin: 0;
  color: #4d3528;
  font-size: 14px;
  line-height: 1.45;
  font-weight: 750;
}

.case-meta-panel {
  position: relative;
  z-index: 1;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 1px minmax(0, 1fr);
  align-items: center;
  gap: 12px;
  min-height: 68px;
  overflow: hidden;
  padding: 12px;
  border: 1px solid rgba(255, 230, 207, 0.9);
  border-radius: 12px;
  background:
    radial-gradient(circle at 92% 56%, rgba(255, 124, 36, 0.14), transparent 28%),
    linear-gradient(135deg, rgba(255, 252, 248, 0.96), rgba(255, 243, 230, 0.9));
}

.case-meta-item {
  display: grid;
  grid-template-columns: 42px minmax(0, 1fr);
  gap: 10px;
  align-items: center;
  min-width: 0;
}

.case-meta-icon {
  position: relative;
  display: grid;
  place-items: center;
  width: 42px;
  height: 42px;
  border-radius: 12px;
  background: rgba(255, 248, 239, 0.9);
  color: #f06417;
}

.calendar-icon::before {
  content: "";
  width: 19px;
  height: 20px;
  border: 3px solid currentColor;
  border-radius: 5px;
  box-shadow: inset 0 6px 0 rgba(154, 79, 23, 0.14);
}

.calendar-icon::after {
  content: "";
  position: absolute;
  width: 15px;
  height: 3px;
  border-top: 3px dotted currentColor;
  transform: translateY(5px);
}

.clock-icon::before {
  content: "";
  width: 22px;
  height: 22px;
  border: 3px solid currentColor;
  border-radius: 50%;
}

.clock-icon::after {
  content: "";
  position: absolute;
  width: 9px;
  height: 9px;
  border-left: 3px solid currentColor;
  border-bottom: 3px solid currentColor;
  transform: translate(3px, -2px);
}

.case-meta-item span {
  display: block;
  color: #6f6a64;
  font-size: 13px;
}

.case-meta-item strong {
  display: block;
  min-width: 0;
  margin-top: 4px;
  overflow: hidden;
  color: #201612;
  font-size: 15px;
  line-height: 1.18;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.case-meta-item em {
  color: #f04d0d;
  font-size: 22px;
  font-style: normal;
}

.case-meta-divider {
  width: 1px;
  height: 36px;
  background: rgba(255, 211, 179, 0.86);
}

.case-meta-tea {
  position: absolute;
  right: 6px;
  bottom: 4px;
  width: 76px;
  height: 50px;
  opacity: 0.22;
  pointer-events: none;
}

.case-meta-tea::before {
  content: "";
  position: absolute;
  right: 16px;
  bottom: 13px;
  width: 46px;
  height: 23px;
  border: 2px solid #be6a24;
  border-radius: 4px 4px 18px 18px;
  background: linear-gradient(180deg, rgba(247, 160, 54, 0.72), rgba(251, 219, 165, 0.7));
  box-shadow: inset 0 7px 0 rgba(145, 73, 18, 0.25);
}

.case-meta-tea::after {
  content: "";
  position: absolute;
  right: 4px;
  bottom: 18px;
  width: 18px;
  height: 15px;
  border: 3px solid #be6a24;
  border-left: 0;
  border-radius: 0 999px 999px 0;
}

.case-meta-tea {
  border-bottom: 2px solid rgba(190, 106, 36, 0.45);
  border-radius: 50%;
}

.case-detail-btn {
  display: grid;
  gap: 8px;
  justify-items: center;
  width: 54px;
  border: 0;
  background: transparent;
  color: #e94d12;
  font-weight: 900;
}

.case-detail-btn span {
  display: grid;
  place-items: center;
  width: 32px;
  height: 32px;
  border-radius: 50%;
  background: linear-gradient(135deg, #f45f1a, #df3508);
  color: #fff;
  font-size: 24px;
}

.case-empty {
  display: grid;
  place-items: center;
  min-height: 160px;
  border: 1px dashed rgba(255, 180, 124, 0.48);
  border-radius: 18px;
  background: rgba(255, 255, 255, 0.94);
  color: #6f6a64;
  font-weight: 950;
}

.case-bottom-cta {
  position: relative;
  z-index: 1;
  width: 100%;
  margin-top: 12px;
  gap: 12px;
  padding: 12px;
  border: 1px solid rgba(255, 255, 255, 0.9);
  border-radius: 18px;
  background: rgba(255, 255, 255, 0.96);
  box-shadow: 0 14px 34px rgba(74, 87, 104, 0.08);
}

.tea-cup {
  flex: 0 0 auto;
  width: 58px;
  height: 42px;
  border-radius: 8px 8px 22px 22px;
  background: linear-gradient(180deg, #ffbc68, #f06a18);
  box-shadow: 0 10px 20px rgba(235, 90, 15, 0.14);
}

.case-bottom-cta div:nth-child(2) {
  display: grid;
  gap: 3px;
  min-width: 0;
}

.case-bottom-cta strong {
  color: #201612;
  font-size: 15px;
}

.case-bottom-cta button {
  flex: 0 0 auto;
  border: 0;
  border-radius: 999px;
  padding: 10px 14px;
  background: linear-gradient(135deg, #ff9a2c, #f04d0d);
  color: #fff;
  font-weight: 950;
  box-shadow: 0 10px 20px rgba(235, 90, 15, 0.2);
}

@media (max-width: 430px) {
  .case-card {
    gap: 8px;
  }

  .case-user {
    width: 72px;
  }

  .case-info {
    width: 100%;
    flex-basis: 100%;
  }

  .case-feature-card {
    grid-template-columns: minmax(0, 1fr) 108px;
    min-height: 150px;
    padding: 18px 14px;
  }

  .case-feature-copy h1 {
    font-size: 28px;
  }

  .case-feature-copy p {
    font-size: 13px;
  }

  .case-feature-art {
    width: 108px;
    transform: scale(0.86);
    transform-origin: right center;
  }
}
</style>
