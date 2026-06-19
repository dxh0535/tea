<script>
export default {
  name: "ConsultationPage",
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
  <section class="video-card">
    <div v-if="!memberHomeConfig.liveVideoEnabled" class="video-disabled-state">
      <div class="video-avatar"></div>
      <h3>视频接诊暂未开启</h3>
      <p>当前可先使用在线接诊，顾问会通过文字、图片或语音继续为你服务。</p>
      <button class="primary wide" type="button" @click="navigate('/online-chat')">进入在线接诊</button>
    </div>
    <div v-else class="video-stage">
      <div class="video-badge">{{ isLiveVideoSession ? callStatusLabel() : sessionStatusLabel(currentSession?.status || '') }}</div>
      <video v-if="memberVideoIntent" ref="memberLocalVideoRef" class="member-live-video" autoplay muted playsinline></video>
      <audio ref="memberRemoteAudioRef" autoplay playsinline></audio>
      <div v-if="!memberVideoIntent || !memberLocalStream" class="video-avatar"></div>
      <div v-if="!memberVideoIntent" class="video-action-stack">
        <button v-if="shouldShowVideoLaunch()" class="video-launch" :disabled="busy" @click="launchVideoFlow">发起视频</button>
      </div>
      <div class="video-footer">
        <div class="video-meta">
          <span v-if="memberMicPermissionDenied || memberCameraPermissionDenied">请先允许浏览器使用摄像头和麦克风，才能进入视频接诊。</span>
          <span v-else-if="memberCallDurationLabel">{{ memberCallDurationLabel }}</span>
          <span v-else-if="!memberVideoIntent">点击发起视频后，再进入视频通话状态。</span>
          <span v-else>接诊已建立后，你将看到自己的本地预览，并实时听到顾问语音。</span>
        </div>
        <button
          v-if="shouldShowVideoHangup()"
          class="video-hangup"
          :disabled="busy"
          type="button"
          aria-label="挂断通话"
          @click="hangupCurrentVideoSession"
        >
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path
              d="M6.62 10.79a15.46 15.46 0 0 1 10.76 0l1.28.47a2 2 0 0 1 1.29 1.88v2.72a2 2 0 0 1-2 2h-2.08a1.5 1.5 0 0 1-1.46-1.15l-.45-1.84a1.5 1.5 0 0 1 .72-1.67l.79-.45a12.8 12.8 0 0 0-6.94 0l.79.45a1.5 1.5 0 0 1 .72 1.67l-.45 1.84a1.5 1.5 0 0 1-1.46 1.15H6.05a2 2 0 0 1-2-2v-2.72a2 2 0 0 1 1.29-1.88z"
            />
          </svg>
        </button>
      </div>
    </div>
  </section>

  <section v-if="currentRecord" class="info-card">
    <div class="section-head"><div class="eyebrow">健康评估</div></div>
    <div v-if="currentRecord?.symptomGroups?.length" class="symptom-list">
      <article v-for="group in currentRecord.symptomGroups" :key="group.id" class="symptom-item">
        <strong>{{ group.title }}</strong>
        <div class="symptom-tags">
          <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`">{{ symptom }}</span>
        </div>
      </article>
    </div>
    <div v-if="currentRecord?.supplement" class="supplement-box">
      <div class="eyebrow">综合补充</div>
      <p>{{ currentRecord.supplement }}</p>
    </div>
    <div v-if="!currentRecord?.symptomGroups?.length && !currentRecord?.supplement" class="empty-box section-empty">暂无数据</div>
  </section>

  <section v-if="currentRecord" class="order-card">
    <div class="section-head">
      <div class="eyebrow">推荐订单</div>
      <span v-if="currentRecord?.planItems?.length" class="order-status" :class="{ ready: currentRecord.paymentStatus === 'pending', paid: currentRecord.paymentStatus === 'paid' }">{{ orderStatusLabel }}</span>
    </div>
      <div v-if="currentRecord?.planItems?.length" class="order-stack">
      <div class="order-summary">
        <div><span>调理天数</span><strong>{{ currentRecord.days }} 天</strong></div>
        <div><span>会话编号</span><strong>{{ currentRecord.sessionNo }}</strong></div>
      </div>
      <div class="product-list">
        <article v-for="item in currentRecord.planItems" :key="item.productId || item.ProductId" class="product-item">
          <div>
            <strong>{{ item.productName || item.ProductName }}</strong>
            <p>{{ planItemPriceSummary(item) }}</p>
            <p class="product-discount-line">{{ planItemDiscountSummary(item) }}</p>
            <p>{{ item.line || item.Line }} · {{ planItemDays(item) > 0 ? `${planItemDays(item)} 天` : "按件计费" }}</p>
          </div>
          <span>{{ formatCurrency(planItemSubtotal(item)) }}</span>
        </article>
      </div>
      <div v-if="currentRecord.precautions" class="notice-box">
        <div class="eyebrow">注意事项</div>
        <p>{{ currentRecord.precautions }}</p>
      </div>
      <div class="order-price-detail">
        <h3>价格明细</h3>
        <div class="order-price-line total">
          <div>
            <strong>商品总价</strong>
            <span>共 {{ currentRecord.planItems.length }} 件宝贝</span>
          </div>
          <b>{{ formatCurrency(recordOriginalTotal(currentRecord)) }}</b>
        </div>
        <div class="order-price-line discount">
          <div>
            <strong>平台优惠</strong>
          </div>
          <b>- {{ formatCurrency(recordDiscountTotal(currentRecord)) }}</b>
        </div>
        <div class="order-price-line subsidy">
          <span>官方限时补贴</span>
          <b>- {{ formatCurrency(recordDiscountTotal(currentRecord)) }}</b>
        </div>
        <div class="order-price-footer">
          <span>优惠共减 <strong>{{ formatCurrency(recordDiscountTotal(currentRecord)) }}</strong></span>
          <span class="divider"></span>
          <span>合计 <strong>{{ formatCurrency(currentRecord.actualPaymentAmount) }}</strong></span>
        </div>
      </div>
      <div v-if="currentRecord.paymentStatus === 'pending'" class="wallet-payment-panel">
        <div class="payment-method-title">支付方式</div>
        <button
          v-if="walletPaymentEnabled"
          class="payment-method-row wallet"
          :class="{ selected: walletPaymentSelected }"
          type="button"
          @click="walletPaymentSelected = !walletPaymentSelected"
        >
          <span class="payment-method-icon">钱</span>
          <span class="payment-method-copy">
            <strong>余额支付</strong>
            <em>可用余额 {{ formatCurrency(walletAvailableBalance) }}，优先抵扣 {{ formatCurrency(pendingPaymentWalletUsedAmount) }}</em>
          </span>
          <span class="payment-method-check" aria-hidden="true"></span>
        </button>
        <div class="payment-method-row online" :class="{ selected: pendingPaymentExternalAmount > 0 }">
          <span class="payment-method-icon">微</span>
          <span class="payment-method-copy">
            <strong>在线支付</strong>
            <em>需在线支付 {{ formatCurrency(pendingPaymentExternalAmount) }}</em>
          </span>
        </div>
        <p v-if="walletPaymentEnabled" class="wallet-page-tip">余额不足时，将自动组合在线支付。</p>
      </div>
      <button v-if="currentRecord.paymentStatus === 'pending'" class="primary wide pay-button" :disabled="busy" @click="pay">立即支付</button>
    </div>
    <div v-else class="empty-box section-empty">暂无数据</div>
  </section>
</div>
</template>
