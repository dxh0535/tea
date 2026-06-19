<script>
export default {
  name: "OnlineChatPage",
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
  <section class="online-chat-page">
    <header class="online-chat-header">
      <div>
        <p class="eyebrow">在线客服</p>
        <h2>顾问在线答疑</h2>
        <span>{{ onlineChatSession?.status === "active" ? "顾问已接入，可以继续沟通" : "等待顾问接入，您可以先留言" }}</span>
      </div>
      <button type="button" class="ghost small" @click="navigate('/')">返回首页</button>
    </header>

    <div class="online-chat-window">
      <div v-if="onlineChatLoading" class="chat-empty">正在加载聊天记录...</div>
      <div v-else-if="!onlineChatMessages.length" class="chat-empty">
        <strong>还没有消息</strong>
        <span>可以先描述你的情况，也可以发舌象照片、小视频或语音说明。</span>
      </div>
      <div v-else class="chat-message-list">
        <template v-for="item in onlineChatTimelineItems" :key="item.key">
          <div v-if="item.type === 'time'" class="chat-time-line">{{ item.label }}</div>
          <article
            v-else
            class="chat-bubble-row"
            :class="{ mine: item.message.senderRole === 'member' }"
          >
            <div v-if="item.message.messageType === 'plan_card'" class="chat-plan-card" @click="openPlanPaymentFromChat(item.message)">
              <div class="chat-plan-card-head">
                <span>调理方案</span>
                <em :class="{ paid: planCardStatusLabel(item.message) === '已支付' }">{{ planCardStatusLabel(item.message) }}</em>
              </div>
              <strong>顾问已生成调理方案</strong>
              <p v-if="planCardRecord(item.message)?.planItems?.length">
                共 {{ planCardRecord(item.message).planItems.length }} 项，{{ planCardRecord(item.message).days }} 天，合计 {{ formatCurrency(planCardRecord(item.message).actualPaymentAmount) }}
              </p>
              <p v-else>点击查看顾问为你生成的调理方案。</p>
              <button type="button" class="chat-plan-card-button" @click.stop="openPlanPaymentFromChat(item.message)">
                {{ planCardActionLabel(item.message) }}
              </button>
            </div>
            <div v-else class="chat-bubble">
              <p v-if="item.message.messageType === 'text'">{{ item.message.textContent }}</p>
              <template v-else>
                <div
                  v-for="attachment in item.message.attachments"
                  :key="attachment.id || attachment.storageUrl"
                  class="chat-attachment"
                >
                  <img v-if="item.message.messageType === 'image'" :src="attachment.url" alt="聊天图片" />
                  <video v-else-if="item.message.messageType === 'video'" :src="attachment.url" controls playsinline />
                  <audio v-else :src="attachment.url" controls />
                </div>
              </template>
            </div>
          </article>
        </template>
      </div>
    </div>

    <footer class="online-chat-composer">
      <button type="button" class="chat-mode-button" @click="toggleOnlineChatInputMode">
        {{ onlineChatMode === "voice" ? "键" : "语" }}
      </button>

      <textarea
        v-if="onlineChatMode !== 'voice'"
        v-model="onlineChatText"
        class="chat-text-input"
        rows="1"
        placeholder="输入问题..."
        @keydown.enter.exact.prevent="sendOnlineChatText"
      />
      <button
        v-else
        type="button"
        class="chat-voice-button"
        :class="{ recording: onlineChatVoiceState === 'recording', cancel: onlineChatVoiceCancelReady }"
        @mousedown.prevent="startOnlineChatVoice"
        @mousemove.prevent="moveOnlineChatVoice"
        @mouseup.prevent="finishOnlineChatVoice"
        @mouseleave.prevent="finishOnlineChatVoice"
        @touchstart.prevent="startOnlineChatVoice"
        @touchmove.prevent="moveOnlineChatVoice"
        @touchend.prevent="finishOnlineChatVoice"
      >
        {{
          onlineChatVoiceState === "recording"
            ? (onlineChatVoiceCancelReady ? "松开取消" : `松开发送 ${onlineChatVoiceSeconds || 1}s`)
            : "按住说话"
        }}
      </button>

      <input ref="onlineChatFileInput" class="hidden-file-input" type="file" accept="image/*,video/*" multiple @change="onOnlineChatFilesSelected" />
      <button type="button" class="chat-upload-button" @click="onlineChatFileInput?.click()">＋</button>
      <button type="button" class="chat-send-button" :disabled="onlineChatBusy" @click="sendOnlineChatText">发送</button>
    </footer>
  </section>
</template>
