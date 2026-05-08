$path = 'D:\codex\tea\apps\tea-member-mobile\src\App.vue'
$content = Get-Content -Path $path -Raw

$template = @'
<template>
  <div class="mobile-page">
    <div v-if="currentPath === '/login'" class="auth-shell">
      <section class="auth-card">
        <div class="auth-head">
          <div>
            <div class="eyebrow">会员登录</div>
            <h1>进入食疗服务</h1>
            <p>登录后可查看当前视频、调理方案、调理记录和推广信息。</p>
          </div>
        </div>

        <div class="form-stack">
          <input v-model="loginForm.phone" placeholder="请输入手机号" />
          <input v-model="loginForm.password" type="password" placeholder="请输入密码" />
          <button class="primary wide" :disabled="busy" @click="login">立即登录</button>
        </div>

        <div class="auth-links">
          <span>还没有账号？</span>
          <button class="link-button" @click="navigate('/register')">去注册</button>
        </div>
      </section>
    </div>

    <div v-else-if="currentPath === '/register'" class="auth-shell">
      <section class="auth-card">
        <div class="auth-head">
          <div>
            <div class="eyebrow">会员注册</div>
            <h1>注册会员后即可发起食疗服务</h1>
            <p>注册成功后会自动进入服务页，可立即发起视频接诊或图视上传。</p>
          </div>
        </div>

        <div class="form-stack">
          <input v-model="registerForm.name" placeholder="请输入姓名" />
          <input v-model="registerForm.phone" placeholder="请输入手机号" />
          <input v-model="registerForm.password" type="password" placeholder="请输入密码" />
          <select v-model="registerForm.gender">
            <option value="女">女</option>
            <option value="男">男</option>
          </select>
          <input v-model="registerForm.birthday" type="date" />
          <button class="primary wide" :disabled="busy" @click="register">注册并进入服务</button>
        </div>

        <div class="auth-links">
          <span>已经有账号？</span>
          <button class="link-button" @click="navigate('/login')">去登录</button>
        </div>
      </section>
    </div>

    <div v-else-if="currentPath === '/upload-intake'" class="phone-shell">
      <section class="record-page-card upload-page-card">
        <div class="page-head">
          <div>
            <div class="eyebrow">图视上传</div>
          </div>
          <button class="ghost small" @click="navigate('/')">返回首页</button>
        </div>

        <section class="upload-section">
          <div class="upload-section-head">
            <div class="eyebrow">图片 / 视频资料</div>
            <button class="ghost small upload-picker-button" type="button" @click="openUploadPicker">选择资料</button>
          </div>

          <input
            ref="uploadInput"
            type="file"
            class="hidden-file-input"
            accept="image/*,video/*"
            multiple
            @change="onUploadFilesSelected"
          />

          <div v-if="uploadAssets.length" class="upload-grid">
            <article v-for="asset in uploadAssets" :key="asset.id" class="upload-card">
              <button class="asset-remove" type="button" @click="removeUploadAsset(asset.id)">删</button>
              <img v-if="asset.kind === 'image'" :src="asset.previewUrl" :alt="asset.name" class="upload-preview" />
              <video v-else class="upload-preview" :src="asset.previewUrl" controls playsinline preload="metadata"></video>
              <div class="upload-meta">
                <strong>{{ asset.kind === 'image' ? '图片资料' : '视频资料' }}</strong>
                <span>{{ asset.name }}</span>
              </div>
            </article>
          </div>
          <div v-else class="empty-box section-empty">暂无数据</div>
        </section>

        <section class="upload-section">
          <div class="upload-section-head">
            <div class="eyebrow">语音描述</div>
          </div>
          <div
            class="voice-capture-shell"
            :class="{
              recording: voiceRecordingState === 'recording',
              saving: voiceRecordingState === 'saving',
              ready: !!uploadForm.voiceNote && voiceRecordingState !== 'recording',
              'cancel-ready': voiceCancelReady
            }"
          >
            <button
              class="primary wide voice-button"
              type="button"
              :disabled="busy || voiceRecordingState === 'saving'"
              @mousedown.prevent="armVoiceRecording"
              @mousemove="updateVoiceCancelState"
              @mouseup.prevent="stopVoiceRecording"
              @mouseleave="stopVoiceRecording"
              @touchstart.prevent="armVoiceRecording"
              @touchmove.prevent="updateVoiceCancelState"
              @touchend.prevent="stopVoiceRecording"
              @touchcancel="stopVoiceRecording"
            >
              <span class="voice-rings" v-if="voiceRecordingState === 'recording' || voiceRecordingState === 'saving'">
                <span></span>
                <span></span>
                <span></span>
              </span>
              <span class="voice-button-text">{{ voiceButtonLabel() }}</span>
              <span class="voice-duration">{{ voiceDurationLabel() }}</span>
            </button>
            <div class="voice-hint">{{ voiceHintLabel() }}</div>
          </div>

          <div v-if="uploadForm.voiceNote" class="voice-note-card">
            <audio :src="uploadForm.voiceNote.previewUrl" controls preload="metadata"></audio>
            <button class="ghost small" type="button" @click="clearVoiceNote">删除语音</button>
          </div>
        </section>

        <section class="upload-section">
          <div class="upload-section-head">
            <div class="eyebrow">文字描述</div>
          </div>
          <textarea
            v-model="uploadForm.textDescription"
            class="upload-textarea"
            placeholder="可补充主诉、症状变化、想重点咨询的问题。"
          ></textarea>
        </section>

        <button class="primary wide upload-submit-button" :disabled="busy" @click="submitUploadedIntakeConfirmAction">提交图视资料</button>
      </section>
    </div>

    <div v-else-if="currentPath === '/promotion'" class="phone-shell">
      <section class="record-page-card">
        <div class="page-head">
          <div>
            <div class="eyebrow">我的推广</div>
          </div>
          <button class="ghost small" @click="navigate('/')">返回首页</button>
        </div>

        <section class="info-card detail-card">
          <div class="section-head">
            <div class="eyebrow">推广概览</div>
          </div>
          <div class="order-summary">
            <div><span>当前身份</span><strong>{{ promotionData.member?.promotionRole === 'city_agent' ? '城市代理' : promotionData.member?.promotionRole === 'promoter' ? '专业推广员' : '普通用户' }}</strong></div>
            <div><span>审核状态</span><strong>{{ promotionData.member?.promotionStatus || 'inactive' }}</strong></div>
            <div><span>所属城市</span><strong>{{ promotionData.member?.cityName || '未设置' }}</strong></div>
            <div><span>直属人数</span><strong>{{ promotionData.summary?.directMembers || 0 }}</strong></div>
            <div><span>城市人数</span><strong>{{ promotionData.summary?.cityMembers || 0 }}</strong></div>
            <div><span>待结算佣金</span><strong>{{ formatCurrency(promotionData.summary?.settleableCommission || 0) }}</strong></div>
          </div>
        </section>

        <section class="upload-section">
          <div class="upload-section-head">
            <div class="eyebrow">申请推广身份</div>
          </div>
          <input v-model="promotionForm.cityName" class="promotion-input" placeholder="请输入所在城市" />
          <textarea v-model="promotionForm.reason" class="upload-textarea" placeholder="请填写申请原因、团队情况或推广计划。"></textarea>
          <div class="floating-actions">
            <button class="ghost compact" :disabled="busy" @click="submitPromotionApplication('promoter')">申请成为推广员</button>
            <button class="primary compact" :disabled="busy" @click="submitPromotionApplication('city_agent')">申请成为城市代理</button>
          </div>
        </section>

        <section class="info-card detail-card">
          <div class="section-head"><div class="eyebrow">佣金记录</div></div>
          <div v-if="promotionData.commissions?.length" class="record-list compact-list">
            <article v-for="item in promotionData.commissions" :key="item.id || item.Id" class="record-list-item static-card">
              <div class="record-list-meta single-column">
                <span>佣金单号：{{ item.id || item.Id }}</span>
                <span>状态：{{ item.status || item.Status }}</span>
                <span>所属城市：{{ item.cityName || item.CityName || '未设置' }}</span>
              </div>
              <div class="record-list-bottom">
                <span class="record-price-label">佣金金额</span>
                <strong class="record-price">{{ formatCurrency(item.amount || item.Amount || 0) }}</strong>
              </div>
            </article>
          </div>
          <div v-else class="empty-box section-empty">暂无数据</div>
        </section>

        <section class="info-card detail-card">
          <div class="section-head"><div class="eyebrow">积分记录</div></div>
          <div v-if="promotionData.points?.length" class="record-list compact-list">
            <article v-for="item in promotionData.points" :key="item.id || item.Id" class="record-list-item static-card">
              <div class="record-list-meta single-column">
                <span>积分单号：{{ item.id || item.Id }}</span>
                <span>状态：{{ item.status || item.Status }}</span>
                <span>创建时间：{{ formatRecordDate(item.createdAt || item.CreatedAt) }}</span>
              </div>
              <div class="record-list-bottom">
                <span class="record-price-label">积分数量</span>
                <strong class="record-price">{{ Number(item.points || item.Points || 0) }}</strong>
              </div>
            </article>
          </div>
          <div v-else class="empty-box section-empty">暂无数据</div>
        </section>
      </section>
    </div>

    <div v-else-if="currentPath === '/records'" class="phone-shell">
      <section class="record-page-card">
        <div class="page-head">
          <div><div class="eyebrow">调理记录</div></div>
          <button class="ghost small" @click="navigate('/')">返回首页</button>
        </div>

        <div v-if="historyRecords.length" class="record-list">
          <button v-for="record in historyRecords" :key="record.id" class="record-list-item" @click="navigate(`/records/${record.id}`)">
            <div class="record-list-top">
              <div class="record-list-title"><span class="record-type-chip">食疗调理</span></div>
              <span class="order-status paid">已支付</span>
            </div>
            <div class="record-list-meta">
              <span class="record-session-no">{{ record.sessionNo }}</span>
              <span class="record-date">调理日期：{{ formatRecordDate(record.queuedAt) }}</span>
              <span>调理周期：{{ record.days }} 天</span>
              <span>调理状态：{{ therapyStatusLabel(record) }}</span>
            </div>
            <div class="record-list-bottom">
              <span class="record-price-label">订单金额</span>
              <strong class="record-price">{{ formatCurrency(record.totalPrice) }}</strong>
            </div>
          </button>
        </div>

        <div v-else class="empty-box section-empty">暂无数据</div>
      </section>
    </div>

    <div v-else-if="currentPath.startsWith('/records/')" class="phone-shell">
      <section class="record-page-card">
        <div class="page-head">
          <div><div class="eyebrow">调理记录详情</div></div>
          <button class="ghost small" @click="navigate('/records')">返回记录列表</button>
        </div>

        <template v-if="selectedHistoryRecord">
          <section class="info-card detail-card">
            <div class="section-head"><div class="eyebrow">健康评估</div></div>
            <div v-if="selectedHistoryRecord.symptomGroups.length" class="symptom-list">
              <article v-for="group in selectedHistoryRecord.symptomGroups" :key="group.id" class="symptom-item">
                <strong>{{ group.title }}</strong>
                <div class="symptom-tags">
                  <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`">{{ symptom }}</span>
                </div>
              </article>
            </div>
            <div v-if="selectedHistoryRecord.supplement" class="supplement-box">
              <div class="eyebrow">综合补充</div>
              <p>{{ selectedHistoryRecord.supplement }}</p>
            </div>
          </section>

          <section class="order-card detail-card">
            <div class="section-head">
              <div class="eyebrow">调理详情</div>
              <span class="order-status paid">已支付</span>
            </div>
            <div class="order-stack">
              <div class="order-summary">
                <div><span>调理周期</span><strong>{{ selectedHistoryRecord.days }} 天</strong></div>
                <div><span>日均价格</span><strong>{{ formatCurrency(selectedHistoryRecord.dailyPrice) }}</strong></div>
                <div><span>应支付价格</span><strong>{{ formatCurrency(selectedHistoryRecord.payableAmount) }}</strong></div>
                <div><span>实际支付价格</span><strong>{{ formatCurrency(selectedHistoryRecord.actualPaymentAmount) }}</strong></div>
                <div><span>原价总额</span><strong>{{ formatCurrency(recordOriginalTotal(selectedHistoryRecord)) }}</strong></div>
                <div><span>优惠金额</span><strong>{{ formatCurrency(recordDiscountTotal(selectedHistoryRecord)) }}</strong></div>
                <div><span>会话编号</span><strong>{{ selectedHistoryRecord.sessionNo }}</strong></div>
              </div>
              <div v-if="selectedHistoryRecord.planItems.length" class="product-list">
                <article v-for="item in selectedHistoryRecord.planItems" :key="`${selectedHistoryRecord.id}-${item.productId || item.ProductId}`" class="product-item">
                  <div>
                    <strong>{{ item.productName || item.ProductName }}</strong>
                    <p>{{ planItemPriceSummary(item) }}</p>
                    <p class="product-discount-line">{{ planItemDiscountSummary(item) }}</p>
                    <p>{{ item.line || item.Line }} · {{ item.days || item.Days || 0 }} 天</p>
                  </div>
                  <span>{{ formatCurrency(planItemSubtotal(item)) }}</span>
                </article>
              </div>
              <div v-if="selectedHistoryRecord.precautions" class="notice-box">
                <div class="eyebrow">注意事项</div>
                <p>{{ selectedHistoryRecord.precautions }}</p>
              </div>
            </div>
          </section>
        </template>

        <div v-else class="empty-box section-empty">暂无数据</div>
      </section>
    </div>

    <div v-else class="phone-shell">
      <section class="video-card">
        <div class="video-stage">
          <div class="video-badge">{{ isLiveVideoSession ? callStatusLabel() : sessionStatusLabel(currentSession?.status || '') }}</div>
          <video v-if="memberVideoIntent" ref="memberLocalVideoRef" class="member-live-video" autoplay muted playsinline></video>
          <audio ref="memberRemoteAudioRef" autoplay playsinline></audio>
          <div v-if="!memberVideoIntent || !memberLocalStream" class="video-avatar"></div>
          <div v-if="!memberVideoIntent" class="video-action-stack">
            <button class="ghost video-upload-entry" :disabled="busy" @click="navigate('/upload-intake')">图视上传</button>
            <button v-if="shouldShowVideoLaunch()" class="video-launch" :disabled="busy" @click="launchVideoFlow">发起视频</button>
          </div>
          <div class="video-meta">
            <strong>{{ sessionNo }}</strong>
            <span v-if="memberMicPermissionDenied || memberCameraPermissionDenied">请开启摄像头和麦克风权限后继续。</span>
            <span v-else-if="memberCallDurationLabel">{{ memberCallDurationLabel }}</span>
            <span v-else-if="!memberVideoIntent">点击发起视频后，再进入视频通话状态。</span>
            <span v-else>视频连线建立后，可看到本人预览并听到顾问语音。</span>
          </div>
        </div>
      </section>

      <section class="info-card">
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

      <section class="order-card">
        <div class="section-head">
          <div class="eyebrow">推荐订单</div>
          <span v-if="currentRecord?.planItems?.length" class="order-status" :class="{ ready: currentRecord.paymentStatus === 'pending', paid: currentRecord.paymentStatus === 'paid' }">{{ orderStatusLabel }}</span>
        </div>
        <div v-if="currentRecord?.planItems?.length" class="order-stack">
          <div class="order-summary">
            <div><span>调理周期</span><strong>{{ currentRecord.days }} 天</strong></div>
            <div><span>日均价格</span><strong>{{ formatCurrency(currentRecord.dailyPrice) }}</strong></div>
            <div><span>应支付价格</span><strong>{{ formatCurrency(currentRecord.payableAmount) }}</strong></div>
            <div><span>实际支付价格</span><strong>{{ formatCurrency(currentRecord.actualPaymentAmount) }}</strong></div>
            <div><span>原价总额</span><strong>{{ formatCurrency(recordOriginalTotal(currentRecord)) }}</strong></div>
            <div><span>优惠金额</span><strong>{{ formatCurrency(recordDiscountTotal(currentRecord)) }}</strong></div>
            <div><span>会话编号</span><strong>{{ currentRecord.sessionNo }}</strong></div>
          </div>
          <div class="product-list">
            <article v-for="item in currentRecord.planItems" :key="item.productId || item.ProductId" class="product-item">
              <div>
                <strong>{{ item.productName || item.ProductName }}</strong>
                <p>{{ planItemPriceSummary(item) }}</p>
                <p class="product-discount-line">{{ planItemDiscountSummary(item) }}</p>
                <p>{{ item.line || item.Line }} · {{ item.days || item.Days || 0 }} 天</p>
              </div>
              <span>{{ formatCurrency(planItemSubtotal(item)) }}</span>
            </article>
          </div>
          <div v-if="currentRecord.precautions" class="notice-box">
            <div class="eyebrow">注意事项</div>
            <p>{{ currentRecord.precautions }}</p>
          </div>
          <button v-if="currentRecord.paymentStatus === 'pending'" class="primary wide pay-button" :disabled="busy" @click="pay">在线支付</button>
        </div>
        <div v-else class="empty-box section-empty">暂无数据</div>
      </section>

      <div v-if="member" class="floating-session-bar">
        <span>{{ currentSession ? '当前会话状态会自动同步，也可手动查看推广、记录或刷新状态。' : '当前还没有进行中的服务，可直接发起新会话。' }}</span>
        <div class="floating-actions">
          <button class="ghost compact" @click="navigate('/promotion')">我的推广</button>
          <button class="ghost compact" @click="navigate('/records')">调理记录</button>
          <button class="ghost compact" :disabled="busy" @click="refresh(false)">刷新状态</button>
          <button v-if="!memberVideoIntent" class="ghost compact" :disabled="busy" @click="navigate('/upload-intake')">图视上传</button>
          <button class="primary compact" :disabled="busy" @click="launchVideoFlow">发起视频</button>
        </div>
      </div>
    </div>

    <div v-if="uploadSuccessDialogVisible" class="success-dialog-backdrop">
      <div class="success-dialog">
        <div class="success-dialog-badge">提交成功</div>
        <h3>图视资料已提交给顾问</h3>
        <p>资料已经进入待接诊队列，你可以返回首页继续查看当前服务状态。</p>
        <button class="primary wide" @click="confirmUploadSuccessDialog">返回诊断首页</button>
      </div>
    </div>

    <div v-if="feedback" class="feedback-toast">{{ feedback }}</div>
  </div>
</template>
'@

$replacements = [ordered]@{
  'const registerForm = reactive\([\s\S]*?\n\);' = @'
const registerForm = reactive({
  name: "",
  phone: "",
  password: "",
  gender: "女",
  birthday: ""
});
'@
  'throw new Error\(data\.message \|\| data\.Message \|\| [\s\S]*?\);' = 'throw new Error(data.message || data.Message || "请求失败，请稍后重试");'
  'function splitSymptomText\(value\) \{[\s\S]*?\n\}' = @'
function splitSymptomText(value) {
  return String(value || "")
    .split(/[、,，\n]+/)
    .map((item) => item.trim())
    .filter(Boolean);
}
'@
  'function resolveSymptomGroups\(sourceDiagnosis\) \{[\s\S]*?\n\}' = @'
function resolveSymptomGroups(sourceDiagnosis) {
  if (!sourceDiagnosis) return [];

  const submittedSymptoms = sourceDiagnosis.submittedSymptoms || sourceDiagnosis.SubmittedSymptoms || [];
  if (submittedSymptoms.length) {
    return submittedSymptoms.map((record, index) => ({
      id: record.id || record.Id || `symptom-${index}`,
      title: `${record.primaryName || record.PrimaryName || "调理大类"} / ${record.secondaryName || record.SecondaryName || "二级症候"}`,
      symptoms: record.symptoms || record.Symptoms || []
    }));
  }

  const primaryId = sourceDiagnosis.primaryCategoryId || sourceDiagnosis.PrimaryCategoryId;
  const secondaryId = sourceDiagnosis.secondaryCategoryId || sourceDiagnosis.SecondaryCategoryId;
  const primaryName = primaryCategoryMap.value.get(primaryId) || "调理大类";
  const secondaryName = secondaryCategoryMap.value.get(secondaryId) || "二级症候";
  const symptoms = splitSymptomText(sourceDiagnosis.extraSymptoms || sourceDiagnosis.ExtraSymptoms);

  if (!symptoms.length) return [];

  return [
    {
      id: `${primaryId || "primary"}-${secondaryId || "secondary"}`,
      title: `${primaryName} / ${secondaryName}`,
      symptoms
    }
  ];
}
'@
  'const orderStatusLabel = computed\(\(\) => \{[\s\S]*?\n\}\);' = @'
const orderStatusLabel = computed(() => {
  if (!currentRecord.value?.planItems?.length) return "";
  return currentRecord.value.paymentStatus === "paid" ? "已支付" : "待确认支付";
});
'@
  'const sessionNo = computed\([\s\S]*?\);' = 'const sessionNo = computed(() => currentRecord.value?.sessionNo || "暂无会话编号");'
  'function sessionStatusLabel\(status\) \{[\s\S]*?\n\}' = @'
function sessionStatusLabel(status) {
  return (
    {
      queued: "等待接线中",
      active: "视频连线中",
      completed: "已结束接诊",
      plan_ready: "方案已送达",
      paid: "已支付"
    }[status] || "当前状态处理中"
  );
}
'@
  'function therapyStatusLabel\(record\) \{[\s\S]*?\n\}' = @'
function therapyStatusLabel(record) {
  if (!record) return "暂无数据";
  if (record.paymentStatus === "paid") return "已完成支付";
  return sessionStatusLabel(record.status);
}
'@
  'function formatCurrency\(value\) \{[\s\S]*?\n\}' = @'
function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}
'@
  'function planItemPriceSummary\(item\) \{[\s\S]*?\n\}' = @'
function planItemPriceSummary(item) {
  const unitPrice = planItemUnitPrice(item);
  const quantity = Math.max(1, planItemQuantity(item));
  const days = planItemDays(item);
  const subtotal = planItemSubtotal(item);

  if (days > 0) {
    return `${formatCurrency(unitPrice)}/天 × ${days}天 = ${formatCurrency(subtotal)}`;
  }

  return `${formatCurrency(unitPrice)} × ${quantity}份 = ${formatCurrency(subtotal)}`;
}
'@
  'function planItemDiscountSummary\(item\) \{[\s\S]*?\n\}' = @'
function planItemDiscountSummary(item) {
  const discountAmount = planItemDiscountAmount(item);
  const discountRate = planItemDiscountRate(item);
  const originalAmount = planItemOriginalAmount(item);

  if (discountAmount <= 0) {
    return originalAmount > 0 ? `原价 ${formatCurrency(originalAmount)}` : "未设置优惠";
  }

  return `原价 ${formatCurrency(originalAmount)}，${discountRate.toFixed(0)}折，优惠 ${formatCurrency(discountAmount)}`;
}
'@
  'const memberCallDurationLabel = computed\(\(\) => \{[\s\S]*?\n\}\);' = @'
const memberCallDurationLabel = computed(() => {
  if (!memberVideoIntent.value) return "";

  const session = currentSession.value;
  const waitingBase = memberWaitStartedAt.value;
  const connectedBase =
    memberConnectedStartedAt.value ||
    parseTimeValue(session?.acceptedAt) ||
    (session?.callDurationSeconds ? memberNow.value - session.callDurationSeconds * 1000 : 0);

  if ((session?.status === "active" || memberCallState.value === "connected") && connectedBase) {
    return `通话时间 ${formatElapsedDuration((memberNow.value - connectedBase) / 1000)}`;
  }

  if ((session?.status === "queued" || ["waiting_accept", "connecting", "reconnecting"].includes(memberCallState.value)) && waitingBase) {
    return `等待接线 ${formatElapsedDuration((memberNow.value - waitingBase) / 1000)}`;
  }

  if (session?.callDurationSeconds) {
    return `通话时间 ${formatElapsedDuration(session.callDurationSeconds)}`;
  }

  return "";
});
'@
  'function callStatusLabel\(\) \{[\s\S]*?\n\}' = @'
function callStatusLabel() {
  return (
    {
      idle: "点击发起视频后进入视频通话",
      waiting_accept: "等待接线中",
      connecting: "视频连接中",
      connected: "通话中",
      reconnecting: "重连中",
      ended: "顾问已结束接诊",
      failed: "通话连接失败"
    }[memberCallState.value] || "当前状态处理中"
  );
}
'@
  'async function login\(\) \{[\s\S]*?\n\}' = @'
async function login() {
  if (!loginForm.phone || !loginForm.password) {
    setFeedback("请输入手机号和密码");
    return;
  }

  busy.value = true;
  try {
    const result = await api("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ role: "member", phone: loginForm.phone, password: loginForm.password })
    });
    member.value = result.user || result.User;
    localStorage.setItem(storageKey, JSON.stringify(member.value));
    setFeedback("登录成功");
    navigate(consumeRedirectPath());
    await refresh(false);
    await refreshPromotion();
  } catch (error) {
    setFeedback(error.message || "登录失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function register\(\) \{[\s\S]*?\n\}' = @'
async function register() {
  if (!registerForm.name || !registerForm.phone || !registerForm.password) {
    setFeedback("请填写姓名、手机号和密码");
    return;
  }

  busy.value = true;
  try {
    const result = await api("/api/auth/register", {
      method: "POST",
      body: JSON.stringify(registerForm)
    });
    member.value = result.member || result.Member;
    localStorage.setItem(storageKey, JSON.stringify(member.value));
    setFeedback("注册成功");
    navigate(consumeRedirectPath());
    await refresh(false);
    await refreshPromotion();
  } catch (error) {
    setFeedback(error.message || "注册失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function submitPromotionApplication\(type\) \{[\s\S]*?\n\}' = @'
async function submitPromotionApplication(type) {
  if (!member.value) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  busy.value = true;
  try {
    const endpoint = type === "city_agent" ? "/api/member/promotion/apply-city-agent" : "/api/member/promotion/apply-promoter";
    await api(endpoint, {
      method: "POST",
      body: JSON.stringify({
        memberId: activeMemberId(),
        cityName: promotionForm.cityName,
        reason: promotionForm.reason
      })
    });
    setFeedback(type === "city_agent" ? "城市代理申请已提交，请等待管理员审核。" : "推广员申请已提交，请等待管理员审核。");
    await refreshPromotion();
  } catch (error) {
    setFeedback(error.message || "申请提交失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function logout\(\) \{[\s\S]*?\n\}' = @'
async function logout() {
  await stopRealtime();
  member.value = null;
  dashboard.value = null;
  promotionData.value = { member: null, settings: null, applications: [], commissions: [], points: [], summary: {} };
  localStorage.removeItem(storageKey);
  sessionStorage.removeItem(redirectPathKey);
  setFeedback("已退出登录");
  navigate("/login");
}
'@
  'async function applySession\(\) \{[\s\S]*?\n\}' = @'
async function applySession() {
  if (!member.value) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  busy.value = true;
  try {
    await api("/api/sessions/apply", {
      method: "POST",
      body: JSON.stringify({ memberId: activeMemberId() })
    });
    memberCallState.value = "waiting_accept";
    setFeedback("已发起食疗服务，请等待顾问接入。");
    await refresh(false);
  } catch (error) {
    setFeedback(error.message || "发起食疗服务失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function requestVideoSession\(\) \{[\s\S]*?\n\}' = @'
async function requestVideoSession() {
  if (!member.value) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  busy.value = true;
  try {
    memberVideoIntent.value = true;
    memberCallState.value = "waiting_accept";
    memberWaitStartedAt.value = Date.now();
    memberConnectedStartedAt.value = 0;
    await api("/api/sessions/apply", {
      method: "POST",
      body: JSON.stringify({ memberId: activeMemberId() })
    });
    await refresh(false);
    memberCallState.value = "waiting_accept";
    setFeedback("已发起视频接诊，请等待顾问接入。");
    await enterVideoCall();
  } catch (error) {
    memberWaitStartedAt.value = 0;
    memberConnectedStartedAt.value = 0;
    memberVideoIntent.value = false;
    setFeedback(error.message || "发起视频接诊失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function pay\(\) \{[\s\S]*?\n\}' = @'
async function pay() {
  const paymentId = currentSession.value?.payment?.id || currentSession.value?.payment?.Id;
  if (!paymentId || !member.value) return;

  busy.value = true;
  try {
    await api(`/api/payments/${paymentId}/pay`, {
      method: "POST",
      body: JSON.stringify({ memberId: activeMemberId() })
    });
    setFeedback("模拟支付成功，已进入调理记录。");
    await refresh(false);
    navigate("/records");
  } catch (error) {
    setFeedback(error.message || "支付失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'function voiceDurationLabel\(\) \{[\s\S]*?\n\}' = @'
function voiceDurationLabel() {
  if (voiceRecordingState.value === "recording" || voiceRecordingState.value === "saving") {
    return formatVoiceDuration(voiceRecordingSeconds.value);
  }
  return uploadForm.voiceNote ? "已完成语音描述" : "长按发送语音描述";
}
'@
  'function voiceHintLabel\(\) \{[\s\S]*?\n\}' = @'
function voiceHintLabel() {
  if (voiceRecordingState.value === "recording") {
    return voiceCancelReady.value ? "松手取消录音" : "长按开始录音，上滑可取消";
  }

  if (voiceRecordingState.value === "saving") {
    return "语音处理中";
  }

  if (uploadForm.voiceNote) {
    return "已完成语音描述，可继续重新录制。";
  }

  return "长按开始录音，上滑可取消";
}
'@
  'reader\.onerror = \(\) => reject\(reader\.error \|\| new Error\([\s\S]*?\)\);' = 'reader.onerror = () => reject(reader.error || new Error("文件读取失败，请稍后重试"));'
  'setFeedback\([\s\S]*?voiceRecordingState\.value = uploadForm\.voiceNote \? "ready" : "idle";\n  setFeedback\([\s\S]*?\);' = @'
voiceRecordingState.value = uploadForm.voiceNote ? "ready" : "idle";
  setFeedback("已取消本次录音");
'@
  'setFeedback\(error\.message \|\| [\s\S]*?\);\n    }\n  }, 280\);' = @'
setFeedback(error.message || "录音失败，请稍后重试");
    }
  }, 280);
'@
  'function voiceButtonLabel\(\) \{[\s\S]*?\n\}' = @'
function voiceButtonLabel() {
  if (voiceRecordingState.value === "recording") return "松手结束录音";
  if (voiceRecordingState.value === "saving") return "语音处理中";
  if (uploadForm.voiceNote) return "重新录制语音";
  return "长按发送语音描述";
}
'@
  'async function submitUploadedIntake\(\) \{[\s\S]*?\n\}' = @'
async function submitUploadedIntake() {
  const memberId = activeMemberId();
  if (!memberId) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  if (!uploadAssets.value.length) {
    setFeedback("请先选择图片或视频资料");
    return;
  }

  busy.value = true;
  try {
    const assets = [];

    for (const item of uploadAssets.value) {
      assets.push({
        kind: item.kind,
        dataUrl: await blobToDataUrl(item.file)
      });
    }

    if (uploadForm.voiceNote?.file) {
      assets.push({
        kind: "audio",
        dataUrl: await blobToDataUrl(uploadForm.voiceNote.file)
      });
    }

    await api("/api/sessions/upload-intake", {
      method: "POST",
      body: JSON.stringify({
        memberId,
        textDescription: uploadForm.textDescription.trim(),
        assets
      })
    });

    setFeedback("图视资料已提交，等待顾问查看。");
    resetUploadComposer();
    await refresh(false);
    navigate("/");
  } catch (error) {
    setFeedback(error.message || "提交图视资料失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function submitUploadedIntakeAction\(\) \{[\s\S]*?\n\}' = @'
async function submitUploadedIntakeAction() {
  const memberId = activeMemberId();
  if (!memberId) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  if (!uploadAssets.value.length) {
    setFeedback("请先选择图片或视频资料");
    return;
  }

  busy.value = true;
  try {
    const assets = [];

    for (const item of uploadAssets.value) {
      assets.push({
        kind: item.kind,
        dataUrl: await blobToDataUrl(item.file)
      });
    }

    if (uploadForm.voiceNote?.file) {
      assets.push({
        kind: "audio",
        dataUrl: await blobToDataUrl(uploadForm.voiceNote.file)
      });
    }

    await api("/api/sessions/upload-intake", {
      method: "POST",
      body: JSON.stringify({
        memberId,
        textDescription: uploadForm.textDescription.trim(),
        assets
      })
    });

    setFeedback("图视资料已提交，等待顾问查看。");
    resetUploadComposer();
    await refresh(false);
    navigate("/");
  } catch (error) {
    setFeedback(error.message || "提交图视资料失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
  'async function submitUploadedIntakeConfirmAction\(\) \{[\s\S]*?\n\}' = @'
async function submitUploadedIntakeConfirmAction() {
  const memberId = activeMemberId();
  if (!memberId) {
    setFeedback("请先登录会员账号");
    navigate("/login");
    return;
  }

  if (!uploadAssets.value.length) {
    setFeedback("请先选择图片或视频资料");
    return;
  }

  busy.value = true;
  try {
    const assets = [];

    for (const item of uploadAssets.value) {
      assets.push({
        kind: item.kind,
        dataUrl: await blobToDataUrl(item.file)
      });
    }

    if (uploadForm.voiceNote?.file) {
      assets.push({
        kind: "audio",
        dataUrl: await blobToDataUrl(uploadForm.voiceNote.file)
      });
    }

    await api("/api/sessions/upload-intake", {
      method: "POST",
      body: JSON.stringify({
        memberId,
        textDescription: uploadForm.textDescription.trim(),
        assets
      })
    });

    resetUploadComposer();
    await refresh(false);
    uploadSuccessDialogVisible.value = true;
  } catch (error) {
    setFeedback(error.message || "提交图视资料失败，请稍后重试");
  } finally {
    busy.value = false;
  }
}
'@
}

foreach ($pattern in $replacements.Keys) {
  $content = [regex]::Replace($content, $pattern, $replacements[$pattern], [System.Text.RegularExpressions.RegexOptions]::Singleline)
}

$content = [regex]::Replace($content, '<template>[\s\S]*?</template>', $template, [System.Text.RegularExpressions.RegexOptions]::Singleline)
$content = [regex]::Replace($content, '</template>[\s\S]*?<style scoped>', '</template>`r`n`r`n<style scoped>', [System.Text.RegularExpressions.RegexOptions]::Singleline)

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($path, $content, $utf8NoBom)
