<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { apiUrl } from "../lib/api";

const props = defineProps({
  memberId: {
    type: String,
    required: true
  }
});

const emit = defineEmits(["back"]);

const admin = ref(JSON.parse(localStorage.getItem("tea-admin") || "null"));
const profile = ref(null);
const categories = ref([]);
const feedback = ref("");
const loading = ref(false);

const member = computed(() => profile.value?.member || profile.value?.Member || {});
const sessions = computed(() => profile.value?.sessions || profile.value?.Sessions || []);
const therapyDiaryPosts = computed(() => profile.value?.therapyDiaryPosts || profile.value?.TherapyDiaryPosts || []);

const primaryCategoryMap = computed(() => {
  const map = new Map();
  categories.value.forEach((item) => map.set(item.id || item.Id, item.name || item.Name));
  return map;
});

const secondaryCategoryMap = computed(() => {
  const map = new Map();
  categories.value.forEach((item) => {
    (item.children || item.Children || []).forEach((child) => {
      map.set(child.id || child.Id, child.name || child.Name);
    });
  });
  return map;
});

const paidSessionsCount = computed(() =>
  sessions.value.filter((item) => paymentStatus(item) === "paid").length
);

const pendingShipCount = computed(() =>
  sessions.value.filter((item) => fulfillmentStatus(item) === "paid_pending_ship").length
);
const memberCode = computed(() => String(props.memberId || "").replace(/^member-/i, "") || "--");

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

function primaryNameById(id) {
  return primaryCategoryMap.value.get(id) || "未定调理大类";
}

function secondaryNameById(id) {
  return secondaryCategoryMap.value.get(id) || "未定二级症候";
}

function sessionId(bundle) {
  return bundle?.session?.id || bundle?.Session?.Id || "";
}

function sessionNo(bundle) {
  return bundle?.session?.sessionNo || bundle?.Session?.SessionNo || "--";
}

function sessionStatus(bundle) {
  return bundle?.session?.status || bundle?.Session?.Status || "";
}

function diagnosis(bundle) {
  return bundle?.diagnosis || bundle?.Diagnosis || {};
}

function plan(bundle) {
  return bundle?.plan || bundle?.Plan || null;
}

function payment(bundle) {
  return bundle?.payment || bundle?.Payment || null;
}

function fulfillment(bundle) {
  return bundle?.fulfillment || bundle?.Fulfillment || null;
}

function paymentStatus(bundle) {
  return payment(bundle)?.status || payment(bundle)?.Status || "";
}

function fulfillmentStatus(bundle) {
  return fulfillment(bundle)?.status || fulfillment(bundle)?.Status || "";
}

function splitSymptoms(value) {
  if (!value) return [];
  return String(value)
    .split(/[、，；\n]/)
    .map((item) => item.trim())
    .filter(Boolean);
}

function symptomGroups(bundle) {
  const record = diagnosis(bundle);
  const submittedSymptoms = record.submittedSymptoms || record.SubmittedSymptoms || [];
  const groups = submittedSymptoms
    .map((item, index) => ({
      id: `${sessionId(bundle)}-group-${index}`,
      primaryName:
        item.primaryName ||
        item.PrimaryName ||
        primaryNameById(record.primaryCategoryId || record.PrimaryCategoryId),
      secondaryName:
        item.secondaryName ||
        item.SecondaryName ||
        secondaryNameById(record.secondaryCategoryId || record.SecondaryCategoryId),
      symptoms: (item.symptoms || item.Symptoms || []).filter(Boolean)
    }))
    .filter((item) => item.secondaryName || item.symptoms.length);

  if (groups.length) {
    return groups;
  }

  if (!record.primaryCategoryId && !record.PrimaryCategoryId && !record.secondaryCategoryId && !record.PrimaryCategoryId) {
    return [];
  }

  return [
    {
      id: `${sessionId(bundle)}-group-default`,
      primaryName: primaryNameById(record.primaryCategoryId || record.PrimaryCategoryId),
      secondaryName: secondaryNameById(record.secondaryCategoryId || record.SecondaryCategoryId),
      symptoms: splitSymptoms(record.extraSymptoms || record.ExtraSymptoms)
    }
  ];
}

function statusLabel(status) {
  return (
    {
      queued: "等待接入",
      active: "接诊中",
      completed: "待出方案",
      plan_ready: "待支付",
      paid: "已支付",
      closed: "已结束"
    }[status] || status || "未知"
  );
}

function paymentLabel(status) {
  return (
    {
      pending: "待支付",
      paid: "已支付",
      refunded: "已退款",
      closed: "已关闭"
    }[status] || "未生成支付单"
  );
}

function fulfillmentLabel(status) {
  return (
    {
      paid_pending_ship: "待发货",
      shipped: "已发货",
      delivered: "已签收",
      completed: "已完成",
      closed: "已关闭"
    }[status] || "未生成履约单"
  );
}

function formatDateTime(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleString("zh-CN", { hour12: false });
}

function mediaUrl(value) {
  if (!value) return "";
  return apiUrl(value);
}

function diarySessionLabel(post) {
  const session = post.session || post.Session || {};
  return session.sessionNo || session.SessionNo || post.sessionId || post.SessionId || "--";
}

function diaryAttachments(post) {
  return post.attachments || post.Attachments || [];
}

function diaryComments(post) {
  return post.comments || post.Comments || [];
}

function diaryAttachmentType(item) {
  return item.type || item.Type || "image";
}

function currency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function totalAmount(bundle) {
  return plan(bundle)?.totalPrice || plan(bundle)?.TotalPrice || 0;
}

function planDays(bundle) {
  return plan(bundle)?.days || plan(bundle)?.Days || 0;
}

function planItems(bundle) {
  return plan(bundle)?.planItems || plan(bundle)?.PlanItems || [];
}

async function ship(fulfillmentId) {
  await api(`/api/fulfillment/${fulfillmentId}/ship`, {
    method: "POST",
    body: JSON.stringify({ carrier: "顺丰" })
  });
  setFeedback("履约状态已更新为已发货");
  await loadProfile();
}

async function loadProfile() {
  if (!admin.value || !props.memberId) return;
  loading.value = true;
  try {
    const [memberProfile, dashboard] = await Promise.all([
      api(`/api/admin/member-profile/${props.memberId}`),
      api("/api/admin/dashboard")
    ]);
    profile.value = memberProfile;
    categories.value = dashboard.categories || dashboard.Categories || [];
  } finally {
    loading.value = false;
  }
}

watch(() => props.memberId, loadProfile, { immediate: true });

onMounted(loadProfile);
</script>

<template>
  <div class="profile-page">
    <section class="profile-hero">
      <div>
        <div class="hero-kicker">会员档案</div>
        <h2>{{ member.name || member.Name || "未找到会员" }}</h2>
        <p>查看单会员从健康评估、食疗方案、支付到履约发货的完整留档。</p>
      </div>
      <button class="ghost" @click="emit('back')">返回会员管理</button>
    </section>

    <div v-if="feedback" class="feedback">{{ feedback }}</div>

    <section class="summary-grid">
      <article class="summary-card">
        <span>手机号</span>
        <strong>{{ member.phone || member.Phone || "--" }}</strong>
      </article>
      <article class="summary-card">
        <span>会员编号</span>
        <strong>{{ memberCode }}</strong>
      </article>
      <article class="summary-card">
        <span>历史会话</span>
        <strong>{{ sessions.length }}</strong>
      </article>
      <article class="summary-card">
        <span>已支付次数</span>
        <strong>{{ paidSessionsCount }}</strong>
      </article>
      <article class="summary-card">
        <span>待发货</span>
        <strong>{{ pendingShipCount }}</strong>
      </article>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">随访留档</div>
          <h3>调理日记</h3>
        </div>
        <span class="status-chip">{{ therapyDiaryPosts.length }} 条动态</span>
      </div>

      <div v-if="therapyDiaryPosts.length" class="diary-profile-list">
        <article v-for="post in therapyDiaryPosts" :key="post.id || post.Id" class="diary-profile-card">
          <div class="diary-profile-head">
            <div>
              <strong>{{ diarySessionLabel(post) }}</strong>
              <span>{{ formatDateTime(post.createdAt || post.CreatedAt) }}</span>
            </div>
            <span class="status-chip soft">本人 + 顾问可见</span>
          </div>

          <p v-if="post.contentText || post.ContentText" class="diary-profile-text">
            {{ post.contentText || post.ContentText }}
          </p>

          <div v-if="diaryAttachments(post).length" class="diary-profile-media">
            <template
              v-for="attachment in diaryAttachments(post)"
              :key="attachment.id || attachment.Id"
            >
              <img
                v-if="diaryAttachmentType(attachment) === 'image'"
                :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)"
                alt="调理日记图片"
              />
              <video
                v-else-if="diaryAttachmentType(attachment) === 'video'"
                :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)"
                controls
              />
              <audio
                v-else
                :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)"
                controls
              />
            </template>
          </div>

          <div v-if="diaryComments(post).length" class="diary-profile-comments">
            <article
              v-for="comment in diaryComments(post)"
              :key="comment.id || comment.Id"
              class="diary-profile-comment"
            >
              <span>{{ comment.authorRoleLabel || comment.AuthorRoleLabel }} · {{ comment.authorName || comment.AuthorName }}</span>
              <p>{{ comment.contentText || comment.ContentText }}</p>
            </article>
          </div>
        </article>
      </div>

      <div v-else class="empty-box">当前会员还没有发布调理日记。</div>
    </section>

    <section class="panel-card">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">全链路档案</div>
          <h3>会员调理会话记录</h3>
        </div>
        <span class="status-chip">{{ loading ? "加载中" : `${sessions.length} 条记录` }}</span>
      </div>

      <div v-if="sessions.length" class="session-list">
        <article v-for="bundle in sessions" :key="sessionId(bundle)" class="session-card">
          <div class="session-top">
            <div>
              <div class="session-no">{{ sessionNo(bundle) }}</div>
              <div class="session-meta">
                <span class="status-chip accent">{{ statusLabel(sessionStatus(bundle)) }}</span>
                <span class="status-chip soft">{{ paymentLabel(paymentStatus(bundle)) }}</span>
                <span class="status-chip soft">{{ fulfillmentLabel(fulfillmentStatus(bundle)) }}</span>
              </div>
            </div>
            <div class="session-time">
              <span>会话时间</span>
              <strong>{{ formatDateTime(bundle.session?.queuedAt || bundle.Session?.QueuedAt) }}</strong>
            </div>
          </div>

          <div class="session-content">
            <section class="diagnosis-card">
              <div class="section-title">健康评估</div>
              <div v-if="symptomGroups(bundle).length" class="group-list">
                <article v-for="group in symptomGroups(bundle)" :key="group.id" class="group-card">
                  <div class="group-head">
                    <span class="group-label">调理大类</span>
                    <span class="chip primary">{{ group.primaryName }}</span>
                    <span class="group-label">二级症候</span>
                    <span class="chip accent">{{ group.secondaryName }}</span>
                  </div>
                  <div class="chip-list">
                    <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`" class="chip">
                      {{ symptom }}
                    </span>
                    <span v-if="!group.symptoms.length" class="chip soft">暂无附加症状</span>
                  </div>
                </article>
              </div>
              <div v-else class="empty-box compact-empty">当前会话暂无辨证记录</div>

              <div v-if="diagnosis(bundle).otherIssues || diagnosis(bundle).OtherIssues" class="note-card">
                综合补充：{{ diagnosis(bundle).otherIssues || diagnosis(bundle).OtherIssues }}
              </div>
              <div v-if="diagnosis(bundle).consultantNotes || diagnosis(bundle).ConsultantNotes" class="note-card">
                顾问备注：{{ diagnosis(bundle).consultantNotes || diagnosis(bundle).ConsultantNotes }}
              </div>
            </section>

            <section class="plan-card">
              <div class="section-title">方案与订单</div>
              <div class="metric-grid">
                <article class="metric-card">
                  <span>调理天数</span>
                  <strong>{{ planDays(bundle) || "--" }}<template v-if="planDays(bundle)"> 天</template></strong>
                </article>
                <article class="metric-card">
                  <span>订单总价</span>
                  <strong>{{ currency(totalAmount(bundle)) }}</strong>
                </article>
                <article class="metric-card">
                  <span>支付状态</span>
                  <strong>{{ paymentLabel(paymentStatus(bundle)) }}</strong>
                </article>
                <article class="metric-card">
                  <span>履约状态</span>
                  <strong>{{ fulfillmentLabel(fulfillmentStatus(bundle)) }}</strong>
                </article>
              </div>

              <div v-if="planItems(bundle).length" class="plan-items">
                <article
                  v-for="(item, index) in planItems(bundle)"
                  :key="item.id || item.Id || `${sessionId(bundle)}-plan-${index}`"
                  class="plan-item"
                >
                  <div>
                    <div class="plan-name">{{ item.productName || item.ProductName || `推荐产品 ${index + 1}` }}</div>
                    <div class="plan-meta">
                      数量 {{ item.quantity || item.Quantity || 1 }}
                      <template v-if="item.days || item.Days"> · 天数 {{ item.days || item.Days }}</template>
                    </div>
                  </div>
                  <strong>{{ currency(item.totalPrice || item.TotalPrice || item.price || item.Price || 0) }}</strong>
                </article>
              </div>
              <div v-else class="empty-box compact-empty">当前会话暂无已提交食疗方案</div>

              <button
                v-if="fulfillment(bundle)?.id || fulfillment(bundle)?.Id"
                :disabled="fulfillmentStatus(bundle) !== 'paid_pending_ship'"
                class="primary ship-button"
                @click="ship(fulfillment(bundle)?.id || fulfillment(bundle)?.Id)"
              >
                {{ fulfillmentStatus(bundle) === "paid_pending_ship" ? "标记发货" : "当前无需发货操作" }}
              </button>
            </section>
          </div>
        </article>
      </div>

      <div v-else class="empty-box">当前会员还没有历史会话记录。</div>
    </section>
  </div>
</template>

<style scoped>
.profile-page {
  display: grid;
  gap: 18px;
}

.profile-hero,
.summary-card,
.panel-card,
.session-card,
.group-card,
.metric-card,
.plan-item,
.note-card {
  border-radius: 24px;
  background: rgba(255, 255, 255, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 18px 36px rgba(15, 23, 42, 0.08);
}

.profile-hero,
.panel-card {
  padding: 22px;
}

.profile-hero {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 14px;
}

.hero-kicker,
.panel-kicker,
.section-title {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.profile-hero h2,
.panel-head h3 {
  margin: 8px 0 10px;
  color: #0f172a;
}

.profile-hero h2 {
  font-size: 34px;
}

.profile-hero p,
.plan-meta,
.empty-box,
.note-card {
  color: #64748b;
  line-height: 1.7;
}

.feedback {
  padding: 14px 16px;
  border-radius: 18px;
  background: #ecfdf5;
  color: #047857;
  font-weight: 800;
}

.summary-grid,
.metric-grid {
  display: grid;
  gap: 14px;
}

.summary-grid {
  grid-template-columns: repeat(5, minmax(0, 1fr));
}

.summary-card,
.metric-card,
.group-card,
.plan-item,
.note-card {
  padding: 16px;
}

.summary-card span,
.metric-card span,
.session-time span,
.group-label {
  display: block;
  font-size: 13px;
  color: #64748b;
}

.summary-card strong,
.metric-card strong,
.session-time strong,
.session-no,
.plan-name {
  display: block;
  margin-top: 8px;
  font-size: 24px;
  font-weight: 900;
  color: #0f172a;
}

.panel-head,
.session-top,
.group-head,
.plan-item {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.status-chip,
.chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 36px;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 800;
  background: #f8fafc;
  color: #334155;
}

.status-chip.accent,
.chip.accent {
  background: #dcfce7;
  color: #166534;
}

.status-chip.soft,
.chip.soft {
  background: #eff6ff;
  color: #1d4ed8;
}

.chip.primary {
  background: #ecfeff;
  color: #0f766e;
}

.session-list,
.session-content,
.diagnosis-card,
.plan-card,
.group-list,
.metric-grid,
.plan-items,
.diary-profile-list,
.diary-profile-comments {
  display: grid;
  gap: 14px;
}

.session-card {
  padding: 18px;
}

.diary-profile-card {
  padding: 18px;
  border-radius: 22px;
  border: 1px solid rgba(226, 232, 240, 0.9);
  background:
    radial-gradient(circle at top right, rgba(220, 252, 231, 0.78), transparent 34%),
    #ffffff;
}

.diary-profile-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.diary-profile-head strong {
  display: block;
  font-size: 20px;
  color: #0f172a;
}

.diary-profile-head span,
.diary-profile-comment span {
  color: #64748b;
  font-weight: 700;
}

.diary-profile-text {
  margin: 14px 0 0;
  color: #334155;
  line-height: 1.8;
  white-space: pre-wrap;
}

.diary-profile-media {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
  gap: 10px;
  margin-top: 14px;
}

.diary-profile-media img,
.diary-profile-media video {
  width: 100%;
  height: 132px;
  object-fit: cover;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.diary-profile-media audio {
  width: 100%;
}

.diary-profile-comments {
  margin-top: 14px;
}

.diary-profile-comment {
  padding: 12px 14px;
  border-radius: 16px;
  background: rgba(248, 250, 252, 0.95);
  border: 1px solid #e2e8f0;
}

.diary-profile-comment p {
  margin: 6px 0 0;
  color: #334155;
  line-height: 1.7;
}

.session-meta,
.chip-list {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 10px;
}

.session-time {
  text-align: right;
}

.session-content {
  grid-template-columns: minmax(0, 1.05fr) minmax(320px, 0.95fr);
  margin-top: 16px;
}

.diagnosis-card,
.plan-card {
  padding: 18px;
  border-radius: 20px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.ship-button {
  margin-top: 8px;
}

.primary,
.ghost {
  border: none;
  cursor: pointer;
  font-size: 15px;
  font-weight: 800;
  border-radius: 16px;
  padding: 12px 16px;
}

.primary {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.ghost {
  background: #ffffff;
  color: #334155;
  border: 1px solid #dbe2ea;
}

.empty-box {
  display: grid;
  place-items: center;
  min-height: 120px;
  border: 1px dashed #cbd5e1;
  background: #f8fafc;
  border-radius: 20px;
  padding: 18px;
  text-align: center;
}

.compact-empty {
  min-height: 96px;
}

@media (max-width: 1320px) {
  .summary-grid {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .session-content {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 860px) {
  .profile-hero,
  .session-top,
  .group-head,
  .plan-item {
    flex-direction: column;
    align-items: flex-start;
  }

  .summary-grid,
  .metric-grid {
    grid-template-columns: 1fr;
  }

  .session-time {
    text-align: left;
  }
}
</style>
