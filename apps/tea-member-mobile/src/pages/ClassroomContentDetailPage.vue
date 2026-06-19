<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import { apiUrl } from "../services/api";

const props = defineProps({ ctx: { type: Object, required: true } });
const loading = ref(false);
const detail = ref(null);
const comments = ref([]);
const offers = ref([]);
const popupPromotion = ref(null);
const showMarketingPopup = ref(false);
const videoEl = ref(null);
const lastProgressSyncAt = ref(0);
const popupTracked = ref(false);

const contentId = computed(() => String(props.ctx.currentPath?.value || props.ctx.currentPath || "").split("/").pop() || "");
const content = computed(() => detail.value?.content || null);
const locked = computed(() => content.value && !content.value.canAccess);
const memberId = computed(() => props.ctx.member?.value?.id || props.ctx.member?.value?.Id || props.ctx.member?.id || props.ctx.member?.Id || "");
const topicContextId = computed(() => {
  try {
    const saved = JSON.parse(sessionStorage.getItem("classroom-topic-context") || "null");
    return saved?.contentId === contentId.value ? saved.topicId || "" : "";
  } catch {
    return "";
  }
});
const currentReturnPath = computed(() => String(props.ctx.currentPath?.value || props.ctx.currentPath || `/classroom/contents/${contentId.value}`));

function normalize(raw = {}) {
  if (!raw) return {};
  return Object.fromEntries(Object.entries(raw || {}).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

function normalizeList(list) {
  return (list || []).map(normalize);
}

function readCtxValue(value) {
  return value && typeof value === "object" && "value" in value ? value.value : value;
}

async function load() {
  loading.value = true;
  try {
    const response = await fetch(apiUrl(`/api/classroom/contents/${encodeURIComponent(contentId.value)}`));
    const result = await readJson(response);
    if (!response.ok) throw new Error(result.message || result.Message || "课堂详情暂时无法加载");
    const nextContent = normalize(result.content || result.Content);
    nextContent.relatedProducts = normalizeList(nextContent.relatedProducts || nextContent.RelatedProducts);
    nextContent.relatedSolutions = normalizeList(nextContent.relatedSolutions || nextContent.RelatedSolutions);
    detail.value = { content: nextContent };
    comments.value = (result.comments || result.Comments || []).map(normalize);
    offers.value = normalizeList(result.offers || result.Offers);
    popupPromotion.value = normalize(result.popupPromotion || result.PopupPromotion || null);
    if (locked.value && content.value?.contentType !== "video") {
      window.setTimeout(() => {
        if (locked.value) showMarketingPopup.value = true;
      }, 1200);
    }
    await recordProgress(1, 0, false, true);
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "课堂详情暂时无法加载");
  } finally {
    loading.value = false;
  }
}

async function purchase() {
  if (!content.value) return;
  await trackConversion("purchase_click");
  if (!memberId.value) {
    props.ctx.setFeedback?.("请先登录后再购买课堂内容");
    props.ctx.navigate?.("/login");
    return;
  }

  try {
    const response = await fetch(apiUrl("/api/classroom/purchase"), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ memberId: memberId.value, purchaseType: "classroom_content", contentId: content.value.id })
    });
    const result = await readJson(response).catch(() => ({}));
    if (!response.ok) throw new Error(result.message || result.Message || "下单失败");

    const order = normalize(result.order || result.Order);
    if (order.paymentStatus === "Paid" || Number(order.payAmount || 0) <= 0) {
      props.ctx.setFeedback?.("购买已完成，正在解锁完整内容");
      await load();
      return;
    }

    if (!readCtxValue(props.ctx.hasWechatBinding)) {
      props.ctx.startWechatBinding?.(currentReturnPath.value);
      return;
    }

    const payResponse = await fetch(apiUrl(`/api/classroom/purchase/${encodeURIComponent(order.id)}/wechat-jsapi`), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        memberId: memberId.value,
        useWalletBalance: false,
        returnUrl: `${window.location.origin}${currentReturnPath.value}`
      })
    });
    const payResult = await readJson(payResponse).catch(() => ({}));
    if (!payResponse.ok) throw new Error(payResult.message || payResult.Message || "微信支付下单失败");

    if (payResult.needWechatPay || payResult.NeedWechatPay) {
      await props.ctx.invokeWechatJsapiPay?.(payResult.jsapiPayParams || payResult.JsapiPayParams);
      props.ctx.setFeedback?.("微信支付已提交，正在同步课堂权限");
      window.setTimeout(load, 1200);
      return;
    }

    props.ctx.setFeedback?.("购买已完成，正在解锁完整内容");
    await load();
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "支付失败，请稍后重试");
  }
}

async function readJson(response) {
  const text = await response.text();
  return text ? JSON.parse(text) : {};
}

async function favorite() {
  if (!content.value) return;
  const response = await fetch(apiUrl(`/api/classroom/contents/${encodeURIComponent(content.value.id)}/favorite`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ memberId: props.ctx.member?.value?.id || props.ctx.member?.value?.Id || props.ctx.member?.id || props.ctx.member?.Id || "" })
  });
  props.ctx.setFeedback?.(response.ok ? "收藏状态已更新" : "收藏失败");
}

async function recordProgress(progressPercent, videoPositionSeconds, isFinished = false, force = false) {
  if (!content.value?.id || !memberId.value || locked.value) return;
  const now = Date.now();
  if (!force && now - lastProgressSyncAt.value < 10000) return;
  lastProgressSyncAt.value = now;
  fetch(apiUrl(`/api/classroom/contents/${encodeURIComponent(content.value.id)}/play`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      memberId: memberId.value,
      topicId: topicContextId.value || null,
      progressPercent,
      videoPositionSeconds,
      isFinished
    })
  }).catch(() => {});
}

function syncVideoProgress(force = false, finished = false) {
  const video = videoEl.value;
  if (!video || !Number.isFinite(video.duration) || video.duration <= 0) return;
  const position = Math.max(0, Math.round(video.currentTime || 0));
  const progress = finished ? 100 : Math.min(99, Math.round((position / video.duration) * 100));
  maybeShowPopup(position);
  recordProgress(progress, position, finished, force);
}

async function maybeShowPopup(positionSeconds) {
  if (!locked.value || popupTracked.value) return;
  const triggerSeconds = Number(popupPromotion.value?.triggerSeconds || bestOffer.value?.triggerSeconds || 30);
  if (positionSeconds < triggerSeconds) return;
  popupTracked.value = true;
  showMarketingPopup.value = true;
  await trackConversion("popup_show", popupPromotion.value?.id || bestOffer.value?.id || "");
}

async function trackConversion(eventType, targetId = "") {
  if (!content.value?.id) return;
  fetch(apiUrl("/api/classroom/conversion-events"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ memberId: memberId.value, eventType, contentId: content.value.id, targetId })
  }).catch(() => {});
}

function consultationText(type) {
  const category = content.value?.categoryName || content.value?.categoryNames?.[0] || "养生课堂";
  return type === "plan"
    ? `我刚看了养生课堂《${content.value?.title}》，想获取一份围绕「${category}」的专属调理方案。`
    : `我刚看了养生课堂《${content.value?.title}》，想咨询食养师进一步判断自己的调理方向。`;
}

async function goConsult(type) {
  await trackConversion(type);
  if (props.ctx.onlineChatText && typeof props.ctx.onlineChatText === "object" && "value" in props.ctx.onlineChatText) {
    props.ctx.onlineChatText.value = consultationText(type);
  }
  props.ctx.navigate("/online-chat");
}

async function openProduct(item) {
  await trackConversion("product", item.id);
  props.ctx.navigate(`/products/${item.id}`);
}

async function openSolution(item) {
  await trackConversion("solution", item.id);
  if (item.productId && item.id) {
    props.ctx.navigate(`/tea-products/${item.productId}?solutionId=${item.id}`);
    return;
  }
  props.ctx.navigate("/online-chat");
}

function priceText(item) {
  if (item?.isFree) return "免费内容";
  if (item?.memberFree) return "会员免费";
  const offer = bestOffer.value;
  if (offer?.discountAmount > 0) return `优惠价 ¥${Number(offer.payAmount || 0).toFixed(2)}`;
  return `¥${Number(item?.price || 0).toFixed(2)}`;
}

const bestOffer = computed(() => {
  const usable = offers.value.filter((item) => item.enabledForUser !== false && Number(item.discountAmount || 0) > 0);
  return usable.sort((a, b) => Number(b.discountAmount || 0) - Number(a.discountAmount || 0))[0] || null;
});

function offerLabel(item) {
  const map = {
    limited_free: "限时免费",
    coupon: "优惠券抵扣",
    member_discount: "会员优惠",
    new_user: "首购优惠",
    popup_solution: "方案推荐"
  };
  return map[item?.activityType] || "课堂优惠";
}

async function popupBuySolution() {
  const solution = normalize(popupPromotion.value?.recommendedSolution || popupPromotion.value?.RecommendedSolution || null);
  await trackConversion("popup_click", popupPromotion.value?.id || "");
  if (solution?.productId && solution?.id) {
    props.ctx.navigate(`/tea-products/${solution.productId}?solutionId=${solution.id}`);
    return;
  }
  purchase();
}

onMounted(load);
onBeforeUnmount(() => syncVideoProgress(true, false));
</script>

<template>
  <main class="classroom-detail-page">
    <header class="classroom-detail-top">
      <button type="button" @click="ctx.navigate('/classroom')">‹</button>
      <div><button type="button">分享</button><button type="button" @click="favorite">收藏</button></div>
    </header>

    <div v-if="loading" class="classroom-empty">正在加载...</div>
    <template v-else-if="content">
      <section class="classroom-player">
        <video
          v-if="content.videoUrl"
          ref="videoEl"
          :src="content.videoUrl"
          :poster="content.coverUrl"
          controls
          playsinline
          @timeupdate="syncVideoProgress(false, false)"
          @pause="syncVideoProgress(true, false)"
          @ended="syncVideoProgress(true, true)"
        ></video>
        <img v-else-if="content.coverUrl" :src="content.coverUrl" :alt="content.title" />
        <span v-else>养生课堂</span>
      </section>

      <section class="classroom-detail-card">
        <h1>{{ content.title }}</h1>
        <p><span>{{ content.categoryName || "养生课堂" }}</span><span>{{ content.viewCount || 0 }}次浏览</span><span>{{ priceText(content) }}</span></p>
        <strong>{{ content.subtitle }}</strong>
        <div v-if="bestOffer" class="offer-ribbon">
          <b>{{ offerLabel(bestOffer) }}</b>
          <span>已优惠 ¥{{ Number(bestOffer.discountAmount || 0).toFixed(2) }}，下单价 ¥{{ Number(bestOffer.payAmount || 0).toFixed(2) }}</span>
        </div>
      </section>

      <section v-if="locked" class="classroom-paywall">
        <h2>试看内容</h2>
        <p>{{ content.previewContent || "该内容为付费内容，购买后可查看完整视频与图文。" }}</p>
        <button type="button" @click="purchase">立即购买 {{ priceText(content) }}</button>
      </section>

      <section v-else class="classroom-detail-card">
        <h2>{{ content.contentType === 'article' ? '图文内容' : '课程内容' }}</h2>
        <div class="classroom-rich" v-html="content.richContent || content.previewContent"></div>
      </section>

      <section class="classroom-conversion-card">
        <div class="classroom-section-title">
          <h2>学完这一节，可以这样调理</h2>
        </div>
        <p class="conversion-copy">
          {{ content.recommendationCopy || "结合本节食养知识，为你推荐可继续咨询和参考的调理方案。" }}
        </p>
        <div v-if="content.relatedSolutions?.length" class="conversion-list">
          <h3>相关调理方案</h3>
          <button v-for="item in content.relatedSolutions" :key="item.id" type="button" class="solution-card" @click="openSolution(item)">
            <span>{{ item.days || 7 }}天</span>
            <strong>{{ item.name }}</strong>
            <p>{{ item.description || item.productName }}</p>
            <em>¥{{ Number(item.price || 0).toFixed(2) }} 立即购买</em>
          </button>
        </div>
        <div v-if="content.relatedProducts?.length" class="conversion-list">
          <h3>相关药膳茶饮商品</h3>
          <button v-for="item in content.relatedProducts" :key="item.id" type="button" class="product-card" @click="openProduct(item)">
            <img v-if="item.coverUrl" :src="item.coverUrl" :alt="item.name" />
            <span v-else>茶</span>
            <div>
              <strong>{{ item.name }}</strong>
              <p>{{ item.suitableFor || item.line }}</p>
              <em>¥{{ Number(item.price || 0).toFixed(2) }}</em>
            </div>
          </button>
        </div>
        <div class="conversion-actions">
          <button type="button" @click="goConsult('consult')">咨询食养师</button>
          <button class="primary" type="button" @click="goConsult('plan')">获取专属方案</button>
        </div>
      </section>

      <aside v-if="showMarketingPopup" class="classroom-promo-pop">
        <button type="button" class="promo-close" @click="showMarketingPopup = false">×</button>
        <strong>{{ popupPromotion?.title || bestOffer?.popupTitle || "试看已结束" }}</strong>
        <p>{{ popupPromotion?.copy || bestOffer?.popupCopy || "继续学习可购买完整课堂，也可以先查看推荐调理方案。" }}</p>
        <button type="button" @click="popupBuySolution">立即购买</button>
      </aside>

      <section class="classroom-detail-card">
        <h2>本节评论（{{ comments.length }}）</h2>
        <article v-for="item in comments" :key="item.id" class="classroom-comment">
          <strong>{{ item.memberNickname || "会员" }}</strong>
          <p>{{ item.content }}</p>
        </article>
      </section>

      <footer class="classroom-bottom-bar">
        <button v-if="locked" class="primary" type="button" @click="purchase">立即购买</button>
        <template v-else>
          <button type="button" @click="favorite">收藏</button>
          <button class="primary" type="button">继续学习</button>
        </template>
        <button v-if="content.relatedSolutions?.[0]" type="button" @click="openSolution(content.relatedSolutions[0])">购买方案</button>
      </footer>
    </template>
    <div v-else class="classroom-empty">课堂内容不存在或已下架</div>
  </main>
</template>

<style scoped>
.offer-ribbon {
  display: grid;
  gap: 4px;
  margin-top: 12px;
  padding: 10px 12px;
  border: 1px solid rgba(255, 128, 49, 0.2);
  border-radius: 12px;
  background: #fff7ef;
  color: #9b4b18;
}

.offer-ribbon b {
  color: #f05a1a;
}

.classroom-conversion-card {
  margin: 12px var(--member-page-side-gap) 0;
  padding: 15px;
  border: 1px solid rgba(231, 191, 145, 0.5);
  border-radius: 14px;
  background: rgba(255, 253, 248, 0.94);
  box-shadow: 0 12px 28px rgba(166, 96, 34, 0.08);
}

.conversion-copy {
  margin: 4px 0 14px;
  color: #6f5543;
  line-height: 1.7;
  font-weight: 750;
}

.conversion-list {
  display: grid;
  gap: 10px;
  margin-top: 14px;
}

.conversion-list h3 {
  margin: 0;
  color: #2d1f17;
  font-size: 15px;
  font-weight: 950;
}

.solution-card,
.product-card {
  width: 100%;
  border: 1px solid rgba(232, 214, 194, 0.72);
  background: rgba(255, 255, 255, 0.88);
  border-radius: 12px;
  padding: 12px;
  text-align: left;
  color: inherit;
  box-shadow: none;
}

.solution-card {
  display: grid;
  grid-template-columns: auto 1fr auto;
  gap: 6px 10px;
  align-items: center;
}

.solution-card span {
  border-radius: 999px;
  background: #fff0dd;
  color: #9a4a16;
  padding: 4px 8px;
  font-size: 12px;
  font-weight: 900;
}

.solution-card strong,
.product-card strong {
  color: #201915;
  font-weight: 950;
}

.solution-card p {
  grid-column: 2 / 4;
  margin: 0;
  color: #756257;
  font-size: 13px;
}

.solution-card em,
.product-card em {
  color: #f05a12;
  font-style: normal;
  font-weight: 900;
}

.product-card {
  display: flex;
  gap: 12px;
  align-items: center;
}

.product-card img,
.product-card > span {
  width: 74px;
  height: 74px;
  border-radius: 12px;
  flex: 0 0 auto;
  object-fit: cover;
  background: #fff0dd;
  display: grid;
  place-items: center;
  color: #f05a12;
  font-weight: 900;
}

.product-card p {
  margin: 5px 0;
  color: #756257;
  line-height: 1.45;
}

.conversion-actions {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
  margin-top: 14px;
}

.conversion-actions button {
  min-height: 44px;
  border: 1px solid rgba(255, 128, 49, 0.28);
  background: #fff;
  color: #f05a12;
  border-radius: 12px;
  padding: 0 10px;
  font-weight: 950;
}

.conversion-actions .primary {
  border: 0;
  background: linear-gradient(135deg, #ff9a45, #ff681f);
  color: #fff;
  box-shadow: 0 14px 26px rgba(240, 90, 18, 0.22);
}

.classroom-promo-pop {
  position: fixed;
  left: max(12px, calc((100vw - var(--member-page-max-width)) / 2 + 12px));
  right: max(12px, calc((100vw - var(--member-page-max-width)) / 2 + 12px));
  bottom: 96px;
  z-index: 30;
  display: grid;
  gap: 8px;
  padding: 16px;
  border: 1px solid rgba(231, 191, 145, 0.5);
  border-radius: 14px;
  background: rgba(255, 253, 248, 0.98);
  box-shadow: 0 18px 44px rgba(166, 96, 34, 0.18);
}

.classroom-promo-pop strong {
  color: #17120f;
  font-size: 17px;
  font-weight: 950;
}

.classroom-promo-pop p {
  margin: 0;
  color: #6f5543;
  line-height: 1.55;
}

.classroom-promo-pop button:not(.promo-close) {
  border: 0;
  border-radius: 12px;
  padding: 11px;
  background: linear-gradient(135deg, #ff9a45, #ff681f);
  color: #fff;
  font-weight: 900;
}

.promo-close {
  position: absolute;
  top: 8px;
  right: 10px;
  border: 0;
  background: transparent;
  color: #a88a75;
  font-size: 20px;
}

.classroom-bottom-bar {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}
</style>
