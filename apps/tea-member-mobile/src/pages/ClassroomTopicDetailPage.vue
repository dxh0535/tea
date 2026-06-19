<script setup>
import { computed, onMounted, ref } from "vue";
import { apiUrl } from "../services/api";

const props = defineProps({ ctx: { type: Object, required: true } });
const loading = ref(false);
const topic = ref(null);
const catalog = ref([]);
const progress = ref({ totalCount: 0, finishedCount: 0, progressPercent: 0 });
const offers = ref([]);
const popupPromotion = ref(null);
const topicId = computed(() => String(props.ctx.currentPath?.value || props.ctx.currentPath || "").split("/").pop() || "");
const memberId = computed(() => props.ctx.member?.value?.id || props.ctx.member?.value?.Id || props.ctx.member?.id || props.ctx.member?.Id || "");
const currentReturnPath = computed(() => String(props.ctx.currentPath?.value || props.ctx.currentPath || `/classroom/topics/${topicId.value}`));

function normalize(raw = {}) {
  if (!raw) return {};
  return Object.fromEntries(Object.entries(raw || {}).map(([key, value]) => [key.charAt(0).toLowerCase() + key.slice(1), value]));
}

function readCtxValue(value) {
  return value && typeof value === "object" && "value" in value ? value.value : value;
}

async function load() {
  loading.value = true;
  try {
    const response = await fetch(apiUrl(`/api/classroom/topics/${encodeURIComponent(topicId.value)}`));
    const result = await readJson(response);
    if (!response.ok) throw new Error(result.message || result.Message || "专题暂时无法加载");
    topic.value = normalize(result.topic || result.Topic);
    progress.value = normalize(result.progress || result.Progress || {});
    offers.value = (result.offers || result.Offers || []).map(normalize);
    popupPromotion.value = normalize(result.popupPromotion || result.PopupPromotion || null);
    popupPromotion.value.recommendedSolution = normalize(popupPromotion.value.recommendedSolution || popupPromotion.value.RecommendedSolution || null);
    catalog.value = (result.catalog || result.Catalog || []).map((item) => {
      const row = normalize(item);
      row.content = normalize(row.content || row.Content);
      row.learning = normalize(row.learning || row.Learning || {});
      return row;
    });
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "专题暂时无法加载");
  } finally {
    loading.value = false;
  }
}

async function purchase() {
  if (!topic.value) return;
  await trackTopicEvent("purchase_click");
  if (!memberId.value) {
    props.ctx.setFeedback?.("请先登录后再购买课堂专题");
    props.ctx.navigate?.("/login");
    return;
  }

  try {
    const response = await fetch(apiUrl("/api/classroom/purchase"), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ memberId: memberId.value, purchaseType: "classroom_topic", topicId: topic.value.id })
    });
    const result = await readJson(response).catch(() => ({}));
    if (!response.ok) throw new Error(result.message || result.Message || "下单失败");

    const order = normalize(result.order || result.Order);
    if (order.paymentStatus === "Paid" || Number(order.payAmount || 0) <= 0) {
      props.ctx.setFeedback?.("专题已解锁，正在刷新目录");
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
      props.ctx.setFeedback?.("微信支付已提交，正在同步专题权限");
      window.setTimeout(load, 1200);
      return;
    }

    props.ctx.setFeedback?.("专题已解锁，正在刷新目录");
    await load();
  } catch (error) {
    props.ctx.setFeedback?.(error.message || "支付失败，请稍后重试");
  }
}

async function purchaseContent(item) {
  const contentId = item?.content?.id;
  if (!contentId) return;
  await trackTopicEvent("purchase_click", contentId);
  props.ctx.navigate(`/classroom/contents/${contentId}`);
}

async function trackTopicEvent(eventType, targetId = "") {
  fetch(apiUrl("/api/classroom/conversion-events"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ memberId: memberId.value, eventType, topicId: topic.value?.id, targetId })
  }).catch(() => {});
}

async function readJson(response) {
  const text = await response.text();
  return text ? JSON.parse(text) : {};
}

function openCatalog(item) {
  if (item.locked) {
    props.ctx.setFeedback?.("购买专题后可学习完整目录");
    return;
  }
  try {
    sessionStorage.setItem("classroom-topic-context", JSON.stringify({ topicId: topic.value?.id || "", contentId: item.content.id, createdAt: Date.now() }));
  } catch {}
  props.ctx.navigate(`/classroom/contents/${item.content.id}`);
}

function priceText(item) {
  if (item?.isFree) return "免费专题";
  if (item?.memberFree) return "会员免费";
  if (bestOffer.value?.discountAmount > 0) return `优惠价 ¥${Number(bestOffer.value.payAmount || 0).toFixed(2)}`;
  return `¥${Number(item?.price || 0).toFixed(2)}`;
}

const bestOffer = computed(() => {
  const usable = offers.value.filter((item) => item.enabledForUser !== false && Number(item.discountAmount || 0) > 0);
  return usable.sort((a, b) => Number(b.discountAmount || 0) - Number(a.discountAmount || 0))[0] || null;
});

function offerLabel(item) {
  const map = { limited_free: "限时免费", coupon: "优惠券抵扣", member_discount: "会员优惠", new_user: "首购优惠" };
  return map[item?.activityType] || "专题优惠";
}

onMounted(load);
</script>

<template>
  <main class="classroom-page phone-shell">
    <header class="classroom-subtop">
      <button type="button" @click="ctx.navigate('/classroom')">‹</button>
      <strong>专题详情</strong>
    </header>

    <div v-if="loading" class="classroom-empty">正在加载...</div>
    <template v-else-if="topic">
      <section class="classroom-topic-hero">
        <img v-if="topic.coverUrl" :src="topic.coverUrl" :alt="topic.title" />
        <h1>{{ topic.title }}</h1>
        <p>{{ topic.subtitle || topic.description }}</p>
        <strong>{{ priceText(topic) }} · {{ catalog.length }}节内容</strong>
        <div v-if="bestOffer" class="topic-offer-ribbon">
          <b>{{ offerLabel(bestOffer) }}</b>
          <span>已优惠 ¥{{ Number(bestOffer.discountAmount || 0).toFixed(2) }}，整套下单价 ¥{{ Number(bestOffer.payAmount || 0).toFixed(2) }}</span>
        </div>
        <div class="topic-progress">
          <span :style="{ width: `${Math.min(100, Number(progress.progressPercent || 0))}%` }"></span>
        </div>
        <small>已学习 {{ progress.finishedCount || 0 }}/{{ progress.totalCount || catalog.length }} · {{ Number(progress.progressPercent || 0).toFixed(0) }}%</small>
      </section>

      <section class="classroom-card">
        <div class="classroom-section-title"><h2>内容目录</h2><span>{{ topic.canAccess ? "全部可看" : "试看开放" }}</span></div>
        <article v-for="item in catalog" :key="item.catalogId" class="classroom-catalog-item" @click="openCatalog(item)">
          <span>{{ item.sortOrder }}</span>
          <div><strong>{{ item.content.title }}</strong><p>{{ item.isTrial ? "免费试看" : (item.locked ? "已锁定" : (item.learning?.isFinished ? "已学完" : "可学习")) }}</p></div>
          <button v-if="item.locked" type="button" class="single-buy" @click.stop="purchaseContent(item)">单独购买</button>
          <em v-else>›</em>
        </article>
      </section>

      <section v-if="popupPromotion?.recommendedSolution" class="classroom-card topic-solution-card">
        <div class="classroom-section-title"><h2>推荐调理方案</h2><span>看完可继续调理</span></div>
        <strong>{{ popupPromotion.recommendedSolution.name }}</strong>
        <p>{{ popupPromotion.recommendedSolution.description }}</p>
        <button type="button" @click="ctx.navigate(`/tea-products/${popupPromotion.recommendedSolution.productId}?solutionId=${popupPromotion.recommendedSolution.id}`)">立即购买方案</button>
      </section>

      <footer class="classroom-bottom-bar">
        <button type="button" @click="ctx.navigate('/online-chat')">咨询食养师</button>
        <button v-if="topic.canAccess" class="primary" type="button" @click="catalog[0] && openCatalog(catalog[0])">开始学习</button>
        <button v-else class="primary" type="button" @click="purchase">购买专题 {{ priceText(topic) }}</button>
      </footer>
    </template>
    <div v-else class="classroom-empty">专题不存在或已下架</div>
  </main>
</template>

<style scoped>
.topic-progress {
  width: 100%;
  height: 8px;
  margin: 12px 0 8px;
  border-radius: 999px;
  background: rgba(255,255,255,.55);
  overflow: hidden;
}

.topic-progress span {
  display: block;
  height: 100%;
  border-radius: inherit;
  background: linear-gradient(90deg, #ffbc70, #ff5a16);
}

.classroom-topic-hero small {
  color: rgba(82, 49, 28, .72);
  font-weight: 800;
}

.topic-offer-ribbon {
  display: grid;
  gap: 4px;
  margin-top: 12px;
  padding: 10px 12px;
  border-radius: 14px;
  background: rgba(255,255,255,.6);
  color: #8b4a19;
}

.topic-offer-ribbon b {
  color: #ff5a16;
}

.single-buy {
  border: 1px solid #ff7a23;
  border-radius: 999px;
  background: #fff;
  color: #ff5a16;
  padding: 7px 10px;
  font-weight: 900;
}

.topic-solution-card {
  display: grid;
  gap: 8px;
}

.topic-solution-card p {
  margin: 0;
  color: #7b6b60;
  line-height: 1.55;
}

.topic-solution-card button {
  border: 0;
  border-radius: 999px;
  padding: 11px;
  background: linear-gradient(135deg, #ff7a23, #ff4f13);
  color: #fff;
  font-weight: 900;
}

.classroom-bottom-bar {
  grid-template-columns: .9fr 1.2fr;
}
</style>
