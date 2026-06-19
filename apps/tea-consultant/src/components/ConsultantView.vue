<script setup>
import * as signalR from "@microsoft/signalr";
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from "vue";
import { apiOrigin, apiUrl } from "../lib/api";

const props = defineProps({
  moduleMode: {
    type: String,
    default: "online_chat"
  }
});

const moduleServiceMode = computed(() => (props.moduleMode === "live_video" ? "live_video" : "online_chat"));
const isVideoModule = computed(() => moduleServiceMode.value === "live_video");
const isOnlineChatModule = computed(() => moduleServiceMode.value === "online_chat");
const consultantSessionRestoreKey = "tea-consultant-live-video-restore";
const consultant = ref(JSON.parse(localStorage.getItem("tea-consultant") || "null"));
const queue = ref([]);
const consultantQueueLoaded = ref(false);
const categories = ref([]);
const searchedProducts = ref([]);
const recommendedProducts = ref([]);
const selected = ref([]);
const activeSession = ref(null);
const feedback = ref("");
const activeWorkspaceTab = ref("workbench");
const diaryData = ref({
  items: [],
  pagination: {
    page: 1,
    pageSize: 20,
    totalCount: 0,
    totalPages: 0
  }
});
const diaryFilters = reactive({
  query: "",
  unrepliedOnly: false
});
const diaryReplyDrafts = ref({});
const diaryLoading = ref(false);
const uploadingImage = ref(false);
const realtimeConnection = ref(null);
const realtimeRetryHandle = ref(null);
const joinedSessionId = ref("");
const joinedOnlineChatSessionIds = ref([]);
const realtimeState = ref("disconnected");
const memberHistoryRecords = ref([]);
const memberHistoryLoading = ref(false);
const selectedExtraSymptoms = ref([]);
const commonSymptomOptions = ref([]);
const extraSymptomOptions = ref([]);
const diagnosisDraftDirty = ref(false);
const hydratingDiagnosisForm = ref(false);
const symptomSubmissionMap = ref({});
const capturedMediaAssets = ref({});
const completionDialog = reactive({
  visible: false,
  title: "结束接诊",
  message: "",
  description: "",
  tone: "success"
});
const consultantRemoteVideoRef = ref(null);
const consultantPeerConnection = ref(null);
const consultantLocalAudioStream = ref(null);
const consultantRemoteMediaStream = ref(null);
const consultantCallState = ref("idle");
const consultantMuted = ref(false);
const consultantPendingIceCandidates = ref([]);
const consultantRtcStageStartedAt = ref(0);
const consultantFirstIceCandidateLogged = ref(false);
const consultantChatMessages = ref([]);
const consultantChatText = ref("");
const consultantChatDrafts = ref({});
const consultantChatUnread = ref({});
const consultantChatLoading = ref(false);
const consultantChatBusy = ref(false);
const consultantChatFileInput = ref(null);
const consultationSettings = ref({
  liveVideoEnabled: true
});

function readConsultantSessionRestoreState() {
  try {
    return JSON.parse(sessionStorage.getItem(consultantSessionRestoreKey) || "null");
  } catch {
    return null;
  }
}

function clearConsultantSessionRestoreState() {
  sessionStorage.removeItem(consultantSessionRestoreKey);
}

function persistConsultantSessionRestoreState(session = activeSession.value) {
  const consultantId = consultant.value?.id || consultant.value?.Id || "";
  const sessionId = session?.session?.id || session?.Session?.Id || "";
  const serviceMode = session?.session?.serviceMode || session?.Session?.ServiceMode || "";
  const status = session?.session?.status || session?.Session?.Status || "";
  const assignedConsultantId = session?.session?.consultantId || session?.Session?.ConsultantId || "";
  if (!consultantId || !sessionId || serviceMode !== "live_video" || status !== "active" || String(assignedConsultantId) !== String(consultantId)) {
    clearConsultantSessionRestoreState();
    return;
  }

  sessionStorage.setItem(consultantSessionRestoreKey, JSON.stringify({
    consultantId,
    sessionId,
    serviceMode,
    sessionStatus: status,
    consultantAcceptedSessionId: sessionId,
    updatedAt: Date.now()
  }));
}
const consultantRtcConfig = ref(null);
const catalogSearchPerformed = ref(false);

const diagnosisForm = reactive({
  primaryCategoryId: "",
  secondaryCategoryId: "",
  extraSymptoms: "",
  otherIssues: "",
  consultantNotes: ""
});
const planForm = reactive({ query: "", line: "", days: 7, precautions: "" });

const fallbackTypes = [
  { name: "气虚调理", children: ["乏力倦怠", "少气懒言", "自汗易感"] },
  { name: "血虚调理", children: ["面色萎黄", "头晕心悸", "睡眠不佳"] },
  { name: "阴虚调理", children: ["口干舌燥", "五心烦热", "睡眠浅"] },
  { name: "阳虚调理", children: ["畏寒怕冷", "四肢不温", "精神不足"] },
  { name: "湿热调理", children: ["口苦口黏", "舌苔黄腻", "容易上火"] },
  { name: "痰湿调理", children: ["体倦困重", "食欲不振", "舌苔厚腻"] },
  { name: "肝郁调理", children: ["情绪波动", "胸闷胁胀", "食欲不佳"] },
  { name: "脾胃调理", children: ["饭后困倦", "腹胀便溏", "气血不足"] }
];

const visibleQueue = computed(() =>
  queue.value.filter((item) =>
    String(item.session?.serviceMode || item.Session?.ServiceMode || "") === moduleServiceMode.value
  )
);
const moduleTitle = computed(() => (isVideoModule.value ? "视频接诊" : "在线接诊"));
const moduleSubtitle = computed(() =>
  isVideoModule.value ? "实时视频 · 舌诊 / 面诊观察" : "多会员在线沟通 · 文字 / 图片 / 视频 / 语音"
);
const videoModuleDisabled = computed(() =>
  isVideoModule.value && !consultationSettings.value.liveVideoEnabled && visibleQueue.value.length === 0
);
const activeSessionId = computed(() => activeSession.value?.session?.id || activeSession.value?.Session?.Id || "");
const activeConsultantChatText = computed({
  get() {
    return consultantChatDrafts.value[activeSessionId.value] ?? consultantChatText.value;
  },
  set(value) {
    const sessionId = activeSessionId.value;
    consultantChatText.value = value;
    if (!sessionId) return;
    consultantChatDrafts.value = {
      ...consultantChatDrafts.value,
      [sessionId]: value
    };
  }
});
const consultantChatTimelineItems = computed(() => buildChatTimelineItems(consultantChatMessages.value));
const activeMember = computed(() => activeSession.value?.member || activeSession.value?.Member || null);
const activeMemberName = computed(() => activeMember.value?.name || activeMember.value?.Name || "未选择会员");
const activeMemberPhone = computed(() => activeMember.value?.phone || activeMember.value?.Phone || "--");
const activeMemberAge = computed(() => activeMember.value?.age || activeMember.value?.Age || "--");
const activeSessionNo = computed(() => activeSession.value?.session?.sessionNo || activeSession.value?.Session?.SessionNo || "--");
const activeServiceMode = computed(() => activeSession.value?.session?.serviceMode || activeSession.value?.Session?.ServiceMode || moduleServiceMode.value);
const activeIntakeNotes = computed(() => activeSession.value?.session?.intakeNotes || activeSession.value?.Session?.IntakeNotes || "");
const activeSavedDiagnosis = computed(() => activeSession.value?.diagnosis || activeSession.value?.Diagnosis || null);
const activeSymptomSubmissions = computed(() => symptomSubmissionMap.value[activeSessionId.value] || []);
const activeMediaAssets = computed(() => {
  const sessionAssets = activeSession.value?.mediaAssets || activeSession.value?.MediaAssets || [];
  const localAssets = capturedMediaAssets.value[activeSessionId.value] || [];
  const merged = [...localAssets, ...sessionAssets];
  const unique = merged.filter((item, index, list) => {
    const storageUrl = item?.storageUrl || item?.StorageUrl || "";
    const assetId = item?.id || item?.Id || "";
    return (
      list.findIndex((candidate) => {
        const candidateUrl = candidate?.storageUrl || candidate?.StorageUrl || "";
        const candidateId = candidate?.id || candidate?.Id || "";
        if (storageUrl && candidateUrl) return candidateUrl === storageUrl;
        if (assetId && candidateId) return candidateId === assetId;
        return false;
      }) === index
    );
  });

  return unique.filter((item) => {
    const type = String(item.type || item.Type || "").toLowerCase();
    return ["screenshot", "image", "tongue", "face", "capture", "upload_image", "upload_video", "voice_note"].includes(type);
  });
});
const canShowRecommendedProducts = computed(() => {
  const diagnosis = activeSavedDiagnosis.value;
  const primaryCategoryId = diagnosis?.primaryCategoryId || diagnosis?.PrimaryCategoryId || "";
  const secondaryCategoryId = diagnosis?.secondaryCategoryId || diagnosis?.SecondaryCategoryId || "";
  return Boolean(activeSessionId.value && primaryCategoryId && secondaryCategoryId);
});
const recommendationEmptyMessage = computed(() =>
  canShowRecommendedProducts.value ? "当前病症下暂无可推荐产品" : "请先提交症状与补充，再生成匹配产品推荐"
);
const hasCatalogSearchCriteria = computed(() => Boolean(String(planForm.query || "").trim() || String(planForm.line || "").trim()));
const searchedProductIds = computed(() =>
  new Set(searchedProducts.value.map((item) => String(item.id || item.Id || "")))
);
const visibleRecommendedProducts = computed(() =>
  recommendedProducts.value.filter((item) => !searchedProductIds.value.has(String(item.id || item.Id || "")))
);

const typeCards = computed(() => {
  if (categories.value.length) {
    return categories.value.map((item) => ({
      id: item.id,
      name: item.name,
      children: (item.children || []).map((child) => ({
        id: child.id,
        name: child.name,
        tongueImageUrl: child.tongueImageUrl || child.TongueImageUrl || "",
        tongueDescription: child.tongueDescription || child.TongueDescription || ""
      }))
    }));
  }

  return fallbackTypes.map((item, index) => ({
    id: `fallback-${index}`,
    name: item.name,
    children: item.children.map((child, childIndex) => ({
      id: `fallback-${index}-${childIndex}`,
      name: child
    }))
  }));
});

const selectedTypeCard = computed(() => {
  return typeCards.value.find((item) => item.id === diagnosisForm.primaryCategoryId) || typeCards.value[0] || null;
});

const selectedSecondaryOption = computed(() => {
  return selectedTypeCard.value?.children?.find((item) => item.id === diagnosisForm.secondaryCategoryId) || null;
});

const selectedTongueReminder = computed(() => {
  const secondary = selectedSecondaryOption.value || {};
  return {
    imageUrl: secondary.tongueImageUrl || "",
    description: secondary.tongueDescription || ""
  };
});

const primaryCategoryMap = computed(() => {
  const map = new Map();
  typeCards.value.forEach((item) => map.set(item.id, item.name));
  return map;
});

const secondaryCategoryMap = computed(() => {
  const map = new Map();
  typeCards.value.forEach((item) => {
    (item.children || []).forEach((child) => {
      map.set(child.id, child.name);
    });
  });
  return map;
});

const linkedExtraSymptoms = computed(() => extraSymptomOptions.value.map((item) => item.name));
const linkedCommonSymptoms = computed(() => commonSymptomOptions.value.map((item) => item.name));

const currentLinkedSelectedSymptoms = computed(() =>
  selectedExtraSymptoms.value.filter((item) => linkedExtraSymptoms.value.includes(item))
);

const planDays = computed(() => Math.max(1, Number(planForm.days || 1)));
const teaItems = computed(() => selected.value.filter((item) => isTeaProduct(item)));
const packagedItems = computed(() => selected.value.filter((item) => !isTeaProduct(item)));
const teaDailyTotal = computed(() =>
  teaItems.value.reduce((sum, item) => sum + Number(item.price || 0) * Number(item.quantity || 1), 0)
);
const teaPlanTotal = computed(() =>
  teaItems.value.reduce(
    (sum, item) => sum + Number(item.price || 0) * Number(item.quantity || 1) * Number(item.days || planDays.value),
    0
  )
);
const packagedTotal = computed(() =>
  packagedItems.value.reduce((sum, item) => sum + Number(item.price || 0) * Number(item.quantity || 1), 0)
);
const selectedTotal = computed(() => teaPlanTotal.value + packagedTotal.value);
const selectedDaily = computed(() => (planDays.value ? selectedTotal.value / planDays.value : 0));
const manualActualTotal = ref("");
const actualSelectedTotal = computed(() => {
  const raw = String(manualActualTotal.value || "").trim();
  if (!raw) return Number(selectedTotal.value.toFixed(2));
  const parsed = Number(raw);
  if (!Number.isFinite(parsed) || parsed <= 0) return Number(selectedTotal.value.toFixed(2));
  return Number(parsed.toFixed(2));
});
const totalAdjustmentAmount = computed(() => Number((actualSelectedTotal.value - selectedTotal.value).toFixed(2)));
const hasAdjustedTotal = computed(() => Math.abs(totalAdjustmentAmount.value) >= 0.01);

function isTeaProduct(item) {
  const sku = item?.sku || item?.Sku || "";
  const line = item?.line || item?.Line || "";
  return sku.toUpperCase().startsWith("TY") || line.includes("茶饮");
}

function syncExtraSymptoms() {
  selectedExtraSymptoms.value = [...new Set(currentLinkedSelectedSymptoms.value)];
  diagnosisForm.extraSymptoms = selectedExtraSymptoms.value.join("、");
}

function markDiagnosisDirty() {
  if (!hydratingDiagnosisForm.value) {
    diagnosisDraftDirty.value = true;
  }
}

function resetDiagnosisDirty() {
  diagnosisDraftDirty.value = false;
}

async function loadExtraSymptoms(secondaryCategoryId, { preserveExisting = true } = {}) {
  if (!secondaryCategoryId) {
    commonSymptomOptions.value = [];
    extraSymptomOptions.value = [];
    selectedExtraSymptoms.value = [];
    diagnosisForm.extraSymptoms = "";
    return;
  }

  try {
    const result = await api(`/api/secondary-categories/${secondaryCategoryId}/extra-symptoms`);
    commonSymptomOptions.value = (result.commonSymptoms || result.CommonSymptoms || []).map((item) => ({
      id: item.id || item.Id,
      name: item.name || item.Name,
      active: typeof (item.active ?? item.Active) === "boolean" ? (item.active ?? item.Active) : true,
      sortOrder: Number(item.sortOrder || item.SortOrder || 0),
      remark: item.remark || item.Remark || ""
    }));
    extraSymptomOptions.value = (result.extraSymptoms || result.ExtraSymptoms || []).map((item) => ({
      id: item.id || item.Id,
      name: item.name || item.Name,
      active: typeof (item.active ?? item.Active) === "boolean" ? (item.active ?? item.Active) : true,
      sortOrder: Number(item.sortOrder || item.SortOrder || 0),
      remark: item.remark || item.Remark || ""
    }));
  } catch {
    commonSymptomOptions.value = [];
    extraSymptomOptions.value = [];
  }

  if (preserveExisting && diagnosisForm.extraSymptoms) {
    hydrateExtraSymptoms(diagnosisForm.extraSymptoms);
    return;
  }

  selectedExtraSymptoms.value = selectedExtraSymptoms.value.filter((item) => linkedExtraSymptoms.value.includes(item));
  diagnosisForm.extraSymptoms = selectedExtraSymptoms.value.join("、");
}

function hydrateExtraSymptoms(rawText = "") {
  const values = rawText
    .split(/[、,，\n]+/)
    .map((item) => item.trim())
    .filter(Boolean);

  const linked = new Set(linkedExtraSymptoms.value);
  selectedExtraSymptoms.value = values.filter((item) => linked.has(item));
  syncExtraSymptoms();
}

function toggleExtraSymptom(symptom) {
  markDiagnosisDirty();
  if (selectedExtraSymptoms.value.includes(symptom)) {
    selectedExtraSymptoms.value = selectedExtraSymptoms.value.filter((item) => item !== symptom);
  } else {
    selectedExtraSymptoms.value = [...selectedExtraSymptoms.value, symptom];
  }
  syncExtraSymptoms();
}

async function api(path, options = {}) {
  const requestUrl = path.startsWith("/api/") ? apiUrl(path) : path;
  const response = await fetch(requestUrl, {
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
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

function mediaUrl(value) {
  const url = String(value || "");
  if (!url) return "";
  return url.startsWith("http://") || url.startsWith("https://") ? url : `${apiOrigin()}${url}`;
}

async function blobToDataUrl(blob) {
  return await new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result || ""));
    reader.onerror = () => reject(reader.error || new Error("文件读取失败"));
    reader.readAsDataURL(blob);
  });
}

function normalizeChatAttachment(item = {}) {
  const storageUrl = item.storageUrl || item.StorageUrl || "";
  return {
    id: item.id || item.Id || "",
    type: item.type || item.Type || "",
    storageUrl,
    url: mediaUrl(storageUrl),
    thumbnailUrl: mediaUrl(item.thumbnailUrl || item.ThumbnailUrl || storageUrl),
    durationSeconds: Number(item.durationSeconds || item.DurationSeconds || 0),
    fileSizeBytes: Number(item.fileSizeBytes || item.FileSizeBytes || 0),
    sortOrder: Number(item.sortOrder || item.SortOrder || 0)
  };
}

function normalizeChatMessage(item = {}) {
  const message = item.message || item.Message || item;
  return {
    id: message.id || message.Id || "",
    seq: Number(message.seq || message.Seq || 0),
    sessionId: message.sessionId || message.SessionId || "",
    senderRole: message.senderRole || message.SenderRole || "",
    senderId: message.senderId || message.SenderId || "",
    messageType: message.messageType || message.MessageType || "text",
    textContent: message.textContent || message.TextContent || "",
    planId: message.planId || message.PlanId || "",
    paymentId: message.paymentId || message.PaymentId || "",
    status: message.status || message.Status || "sent",
    createdAt: message.createdAt || message.CreatedAt || "",
    attachments: (message.attachments || message.Attachments || []).map(normalizeChatAttachment)
  };
}

function consultantChatPlanSession(message = {}) {
  const sessionId = message.sessionId || "";
  if (sessionId && sessionId === activeSessionId.value) return activeSession.value;
  return null;
}

function consultantChatPlanRecord(message = {}) {
  const bundle = consultantChatPlanSession(message);
  if (!bundle) return null;
  const session = bundle.session || bundle.Session || {};
  const plan = bundle.plan || bundle.Plan || {};
  const payment = bundle.payment || bundle.Payment || {};
  const planItems = plan.planItems || plan.PlanItems || [];
  const payableAmount = Number(payment.payableAmount || payment.PayableAmount || plan.totalPrice || plan.TotalPrice || 0);
  const actualAmount = Number(payment.amount || payment.Amount || payableAmount || 0);
  return {
    sessionNo: session.sessionNo || session.SessionNo || "--",
    planItems,
    days: Number(plan.days || plan.Days || 0),
    amount: actualAmount,
    paymentStatus: payment.status || payment.Status || ""
  };
}

function consultantChatPlanStatusLabel(message = {}) {
  const record = consultantChatPlanRecord(message);
  if (!record?.planItems?.length) return "方案已发送";
  return record.paymentStatus === "paid" ? "会员已支付" : "等待会员支付";
}

function consultantChatPlanMoney(message = {}) {
  return `¥${Number(consultantChatPlanRecord(message)?.amount || 0).toFixed(2)}`;
}

function upsertConsultantChatMessage(rawMessage) {
  const message = normalizeChatMessage(rawMessage);
  if (!message.id) return;
  const index = consultantChatMessages.value.findIndex((item) => item.id === message.id);
  if (index >= 0) {
    consultantChatMessages.value.splice(index, 1, message);
  } else {
    consultantChatMessages.value.push(message);
    consultantChatMessages.value.sort((left, right) => left.seq - right.seq);
  }
}

async function loadConsultantChatMessages() {
  if (!activeSessionId.value || activeServiceMode.value !== "online_chat") return;
  consultantChatLoading.value = true;
  try {
    const result = await api(`/api/sessions/${activeSessionId.value}/chat/messages?page=1&pageSize=80`);
    consultantChatMessages.value = (result.items || result.Items || []).map(normalizeChatMessage);
    await markConsultantChatRead();
  } catch (error) {
    setFeedback(error.message || "客服聊天记录加载失败");
  } finally {
    consultantChatLoading.value = false;
  }
}

async function markConsultantChatRead() {
  if (!activeSessionId.value || !consultant.value) return;
  const sessionId = activeSessionId.value;
  await api(`/api/sessions/${sessionId}/chat/read`, {
    method: "POST",
    body: JSON.stringify({
      readerRole: "consultant",
      readerId: consultant.value.id || consultant.value.Id
    })
  }).catch(() => {});
  consultantChatUnread.value = {
    ...consultantChatUnread.value,
    [sessionId]: 0
  };
}

async function ensureConsultantChatSessionReady() {
  const consultantId = consultant.value?.id || consultant.value?.Id || "";
  const sessionId = activeSessionId.value;
  const serviceMode = activeServiceMode.value;
  const sessionStatus = activeSession.value?.session?.status || activeSession.value?.Session?.Status || "";
  const assignedConsultantId = activeSession.value?.session?.consultantId || activeSession.value?.Session?.ConsultantId || "";

  if (!consultantId) {
    setFeedback("请先登录顾问账号。");
    return false;
  }

  if (!sessionId) {
    setFeedback("请先选择一个在线客服会话。");
    return false;
  }

  if (serviceMode !== "online_chat") {
    setFeedback("当前不是在线客服会话，不能发送客服消息。");
    return false;
  }

  if (sessionStatus === "queued") {
    const acceptedResult = await api(`/api/sessions/${sessionId}/accept`, {
      method: "POST",
      body: JSON.stringify({
        consultantId,
        ConsultantId: consultantId
      })
    });
    const acceptedSession = acceptedResult.session || acceptedResult.Session || acceptedResult;
    activeSession.value = acceptedSession;
    await syncRealtimeSessionGroup();
    return true;
  }

  if (sessionStatus !== "active") {
    setFeedback("当前客服会话已结束，不能继续发送消息。");
    return false;
  }

  if (assignedConsultantId && String(assignedConsultantId) !== String(consultantId)) {
    setFeedback("当前客服会话已由其他顾问接入。");
    return false;
  }

  return true;
}

async function sendConsultantChatText() {
  const content = activeConsultantChatText.value.trim();
  if (!content) {
    setFeedback("请先输入回复内容。");
    return;
  }
  consultantChatBusy.value = true;
  try {
    const ready = await ensureConsultantChatSessionReady();
    if (!ready) return;

    const result = await api(`/api/sessions/${activeSessionId.value}/chat/messages`, {
      method: "POST",
      body: JSON.stringify({
        senderRole: "consultant",
        senderId: consultant.value.id || consultant.value.Id,
        messageType: "text",
        textContent: content,
        attachments: []
      })
    });
    activeConsultantChatText.value = "";
    upsertConsultantChatMessage(result.message || result.Message);
    await markConsultantChatRead();
  } catch (error) {
    setFeedback(error.message || "消息发送失败");
  } finally {
    consultantChatBusy.value = false;
  }
}

function consultantChatTypeFromFile(file) {
  const type = String(file?.type || "").toLowerCase();
  if (type.startsWith("image/")) return "image";
  if (type.startsWith("video/")) return "video";
  if (type.startsWith("audio/")) return "voice";
  return "";
}

async function uploadConsultantChatFile(file, messageType) {
  const dataUrl = await blobToDataUrl(file);
  const result = await api(`/api/sessions/${activeSessionId.value}/assets`, {
    method: "POST",
    body: JSON.stringify({
      type: `chat-${messageType}`,
      dataUrl,
      operatorId: consultant.value?.id || consultant.value?.Id || ""
    })
  });
  const asset = result.mediaAsset || result.MediaAsset || {};
  return {
    type: messageType,
    storageUrl: asset.storageUrl || asset.StorageUrl || "",
    thumbnailUrl: "",
    durationSeconds: null,
    fileSizeBytes: file.size || 0,
    sortOrder: 1
  };
}

async function sendConsultantChatFile(file) {
  const messageType = consultantChatTypeFromFile(file);
  if (!messageType) {
    setFeedback("请选择图片、小视频或语音文件");
    return;
  }
  consultantChatBusy.value = true;
  try {
    const ready = await ensureConsultantChatSessionReady();
    if (!ready) return;

    const attachment = await uploadConsultantChatFile(file, messageType);
    const result = await api(`/api/sessions/${activeSessionId.value}/chat/messages`, {
      method: "POST",
      body: JSON.stringify({
        senderRole: "consultant",
        senderId: consultant.value.id || consultant.value.Id,
        messageType,
        textContent: "",
        attachments: [attachment]
      })
    });
    upsertConsultantChatMessage(result.message || result.Message);
    await markConsultantChatRead();
  } catch (error) {
    setFeedback(error.message || "媒体消息发送失败");
  } finally {
    consultantChatBusy.value = false;
  }
}

async function onConsultantChatFilesSelected(event) {
  const files = Array.from(event.target.files || []);
  event.target.value = "";
  for (const file of files.slice(0, 3)) {
    await sendConsultantChatFile(file);
  }
}

function formatDiaryDate(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "--";
  return `${date.getFullYear()}-${`${date.getMonth() + 1}`.padStart(2, "0")}-${`${date.getDate()}`.padStart(2, "0")}`;
}

function formatChatTimelineTime(value) {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return `${date.getFullYear()}年${`${date.getMonth() + 1}`.padStart(2, "0")}月${`${date.getDate()}`.padStart(2, "0")}日 ${`${date.getHours()}`.padStart(2, "0")}:${`${date.getMinutes()}`.padStart(2, "0")}`;
}

function buildChatTimelineItems(messages = []) {
  const items = [];
  let previousTime = 0;

  for (const message of messages) {
    const time = new Date(message.createdAt).getTime();
    const hasValidTime = !Number.isNaN(time);
    const shouldShowTimeline = hasValidTime && (!previousTime || time - previousTime > 5 * 60 * 1000);
    if (shouldShowTimeline) {
      items.push({
        type: "time",
        key: `time-${message.id || message.seq || time}`,
        label: formatChatTimelineTime(message.createdAt)
      });
    }

    items.push({
      type: "message",
      key: `message-${message.id || message.seq}`,
      message
    });

    if (hasValidTime) {
      previousTime = time;
    }
  }

  return items;
}

function formatDiarySessionLabel(session) {
  const raw = session || {};
  const sessionNo = raw.sessionNo || raw.SessionNo || raw.id || raw.Id || "--";
  const date = formatDiaryDate(raw.endedAt || raw.EndedAt || raw.acceptedAt || raw.AcceptedAt || raw.queuedAt || raw.QueuedAt);
  return `${sessionNo} · ${date}`;
}

function notifyConsultantAuthChanged() {
  window.dispatchEvent(new CustomEvent("tea-consultant-auth-changed", {
    detail: { consultant: consultant.value || null }
  }));
}

function notifyConsultantStatusChanged() {
  window.dispatchEvent(new CustomEvent("tea-consultant-status-changed", {
    detail: {
      queueCount: visibleQueue.value.length,
      realtimeState: realtimeState.value
    }
  }));
}

function sessionStatus(session) {
  const status = session.session?.status || session.Session?.Status;
  return (
    {
      queued: "新接入",
      active: "接诊中",
      completed: "待出方案",
      plan_ready: "待支付",
      paid: "已支付"
    }[status] || status || "未知"
  );
}

function queueLevel(session, index) {
  const mode = session.session?.serviceMode || session.Session?.ServiceMode;
  if (mode === "uploaded_media") return "图视类";
  if (mode === "online_chat") return "在线客服";
  const status = session.session?.status || session.Session?.Status;
  if (status === "active") return "接诊中";
  return ["新接入", "复诊", "加急"][index % 3];
}

function serviceModeLabel(session) {
  const mode = session.session?.serviceMode || session.Session?.ServiceMode;
  if (mode === "uploaded_media") return "图视类";
  if (mode === "online_chat") return "在线客服";
  return "视频类";
}

function queueActionLabel(session) {
  const mode = session.session?.serviceMode || session.Session?.ServiceMode;
  if (mode === "uploaded_media") return "查看图视";
  if (mode === "online_chat") return "接入客服";
  return "接入视频";
}

function assetKind(asset) {
  const type = String(asset?.type || asset?.Type || "").toLowerCase();
  if (type === "upload_video" || type === "recording") return "video";
  if (type === "voice_note") return "audio";
  return "image";
}

function stageTitle() {
  if (activeServiceMode.value === "online_chat") return "在线客服 · 文字 / 语音 / 图片";
  return activeServiceMode.value === "uploaded_media" ? "图视资料 · 顾问查看中" : "实时视频 · 舌诊 / 面诊观察中";
}

function stageDescription() {
  if (activeServiceMode.value === "online_chat") {
    return "会员正在等待在线沟通，可先查看历史留言并实时回复。";
  }
  if (activeServiceMode.value === "uploaded_media") {
    return activeIntakeNotes.value || "会员已上传图片、视频或语音资料，等待顾问查看并辨证。";
  }
  return diagnosisForm.extraSymptoms || "近期口苦口黏、容易上火、睡眠一般";
}

function consultantCallStatusLabel() {
  return (
    {
      idle: "未建立通话",
      ready: "等待会员建链",
      connecting: "正在建立连接",
      connected: "音视频已连通",
      reconnecting: "重连中",
      ended: "本次接诊已结束",
      failed: "通话连接失败"
    }[consultantCallState.value] || "未建立通话"
  );
}

async function getConsultantRtcConfig() {
  if (consultantRtcConfig.value) return consultantRtcConfig.value;
  consultantRtcConfig.value = await api("/api/realtime/rtc-config");
  return consultantRtcConfig.value;
}

function buildConsultantRtcPeerConfig(config = {}) {
  const iceCandidatePoolSize = Number(config.iceCandidatePoolSize ?? config.IceCandidatePoolSize ?? 4);
  return {
    iceServers: config.iceServers || config.IceServers || [],
    iceCandidatePoolSize: Number.isFinite(iceCandidatePoolSize) ? Math.max(0, Math.min(10, iceCandidatePoolSize)) : 4,
    iceTransportPolicy: "all"
  };
}

function markConsultantRtcStage(stage) {
  const now = typeof performance !== "undefined" ? performance.now() : Date.now();
  if (!consultantRtcStageStartedAt.value || stage === "ready") {
    consultantRtcStageStartedAt.value = now;
  }
  const elapsed = Math.round(now - consultantRtcStageStartedAt.value);
  console.info(`[consultant rtc] ${stage} +${elapsed}ms`);
}

async function prewarmConsultantRtcResources() {
  await Promise.allSettled([getConsultantRtcConfig(), ensureConsultantAudio()]);
}

function parseConsultantSignalEnvelope(payload) {
  const message = payload?.message || payload?.Message || null;
  if (!message) return null;
  return {
    sessionId: payload?.sessionId || payload?.SessionId || message.sessionId || message.SessionId || "",
    type: message.type || message.Type || "",
    fromRole: message.fromRole || message.FromRole || "",
    payload: message.payload || message.Payload || {}
  };
}

function attachConsultantRemoteVideo() {
  if (consultantRemoteVideoRef.value) {
    consultantRemoteVideoRef.value.srcObject = consultantRemoteMediaStream.value;
  }
}

async function ensureConsultantAudio() {
  if (consultantLocalAudioStream.value) return consultantLocalAudioStream.value;
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true, video: false });
  consultantMuted.value = false;
  consultantLocalAudioStream.value = stream;
  return stream;
}

async function sendConsultantSignal(type, payload = {}, toRole = "member") {
  const sessionId = activeSessionId.value;
  if (!sessionId) return;

  const request = {
    fromRole: "consultant",
    toRole,
    type,
    payload
  };

  if (realtimeConnection.value?.state === signalR.HubConnectionState.Connected) {
    await realtimeConnection.value.invoke("SendSignal", sessionId, request);
    return;
  }

  await api(`/api/sessions/${sessionId}/signaling`, {
    method: "POST",
    body: JSON.stringify(request)
  });
}

async function cleanupConsultantPeer({ stopLocal = false } = {}) {
  consultantPendingIceCandidates.value = [];
  consultantFirstIceCandidateLogged.value = false;
  const peer = consultantPeerConnection.value;
  consultantPeerConnection.value = null;
  if (peer) {
    peer.onicecandidate = null;
    peer.ontrack = null;
    peer.onconnectionstatechange = null;
    peer.close();
  }

  consultantRemoteMediaStream.value = null;
  if (consultantRemoteVideoRef.value) {
    consultantRemoteVideoRef.value.srcObject = null;
  }

  if (stopLocal && consultantLocalAudioStream.value) {
    consultantLocalAudioStream.value.getTracks().forEach((track) => track.stop());
    consultantLocalAudioStream.value = null;
  }
}

async function ensureConsultantPeerConnection() {
  if (consultantPeerConnection.value) return consultantPeerConnection.value;

  const config = await getConsultantRtcConfig();
  const peer = new RTCPeerConnection(buildConsultantRtcPeerConfig(config));
  const localAudio = await ensureConsultantAudio();
  localAudio.getTracks().forEach((track) => peer.addTrack(track, localAudio));

  peer.onicecandidate = async (event) => {
    if (!event.candidate) return;
    if (!consultantFirstIceCandidateLogged.value) {
      consultantFirstIceCandidateLogged.value = true;
      markConsultantRtcStage("first-candidate");
    }
    await sendConsultantSignal("webrtc-ice-candidate", { candidate: event.candidate });
  };

  peer.ontrack = (event) => {
    if (!consultantRemoteMediaStream.value) {
      consultantRemoteMediaStream.value = new MediaStream();
    }
    event.streams.forEach((stream) => {
      stream.getTracks().forEach((track) => {
        const existing = consultantRemoteMediaStream.value.getTracks().some((item) => item.id === track.id);
        if (!existing) consultantRemoteMediaStream.value.addTrack(track);
      });
    });
    attachConsultantRemoteVideo();
  };

  peer.onconnectionstatechange = () => {
    if (peer.connectionState === "connected") {
      markConsultantRtcStage("connected");
      consultantCallState.value = "connected";
      void sendConsultantSignal("webrtc-state", { state: "connected" }).catch(() => {});
    } else if (peer.connectionState === "failed") {
      consultantCallState.value = "failed";
      void sendConsultantSignal("webrtc-state", { state: "failed" }).catch(() => {});
    } else if (peer.connectionState === "disconnected") {
      consultantCallState.value = "reconnecting";
      void sendConsultantSignal("webrtc-state", { state: "reconnecting" }).catch(() => {});
    } else if (peer.connectionState === "closed") {
      consultantCallState.value = "ended";
    }
  };

  consultantPeerConnection.value = peer;
  return peer;
}

async function flushConsultantPendingIceCandidates() {
  const peer = consultantPeerConnection.value;
  if (!peer || !peer.remoteDescription) return;
  const candidates = consultantPendingIceCandidates.value.splice(0);
  for (const candidate of candidates) {
    try {
      await peer.addIceCandidate(candidate);
    } catch {
      // Candidate may belong to an old negotiation; ignore stale entries.
    }
  }
}

async function addConsultantIceCandidate(candidate) {
  const peer = consultantPeerConnection.value;
  if (!peer || !peer.remoteDescription) {
    consultantPendingIceCandidates.value.push(candidate);
    return;
  }
  try {
    await peer.addIceCandidate(candidate);
  } catch {
    consultantPendingIceCandidates.value.push(candidate);
  }
}

async function prepareConsultantRtcReady() {
  if (!activeSessionId.value || activeServiceMode.value !== "live_video") return;
  await cleanupConsultantPeer({ stopLocal: false });
  await prewarmConsultantRtcResources();
  await ensureConsultantPeerConnection();
  consultantCallState.value = "ready";
  markConsultantRtcStage("ready");
  await sendConsultantSignal("webrtc-ready", { role: "consultant" });
  void sendConsultantSignal("webrtc-state", { state: "ready" }).catch(() => {});
}

async function handleConsultantSignal(payload) {
  const signal = parseConsultantSignalEnvelope(payload);
  if (!signal || signal.sessionId !== joinedSessionId.value || activeServiceMode.value !== "live_video") return;

  if (signal.type === "webrtc-offer") {
    markConsultantRtcStage("offer");
    const peer = await ensureConsultantPeerConnection();
    consultantCallState.value = "connecting";
    await peer.setRemoteDescription({ type: "offer", sdp: signal.payload?.sdp || "" });
    await flushConsultantPendingIceCandidates();
    const answer = await peer.createAnswer();
    await peer.setLocalDescription(answer);
    markConsultantRtcStage("answer");
    await sendConsultantSignal("webrtc-answer", { sdp: answer.sdp });
    return;
  }

  if (signal.type === "webrtc-ice-candidate") {
    if (!signal.payload?.candidate) return;
    await addConsultantIceCandidate(signal.payload.candidate);
    return;
  }

  if (signal.type === "webrtc-hangup") {
    consultantCallState.value = "ended";
    await cleanupConsultantPeer({ stopLocal: true });
  }
}

function toggleConsultantMute() {
  if (!consultantLocalAudioStream.value) return;
  consultantMuted.value = !consultantMuted.value;
  consultantLocalAudioStream.value.getAudioTracks().forEach((track) => {
    track.enabled = !consultantMuted.value;
  });
}

function queueWait(index) {
  return ["02:18", "05:42", "08:06", "11:20"][index % 4];
}

function resolveProductRoleValue(product) {
  return String(
    product.productRole ||
      product.ProductRole ||
      ((product.extraSymptomIds || product.ExtraSymptomIds || []).length ? "addon" : "primary")
  ).toLowerCase();
}

function isAddonProduct(product) {
  return resolveProductRoleValue(product) === "addon";
}

function productMatch(product) {
  if (isAddonProduct(product)) return "附品";
  if (isTeaProduct(product)) return "按天轻养";
  const line = product.line || product.Line || "";
  if (line.includes("滋补")) return "滋补辅助";
  if (line.includes("美食")) return "搭配补充";
  return "食疗推荐";
}

function productPriceLabel(product) {
  const price = Number(product.price || product.Price || 0).toFixed(2);
  return isTeaProduct(product) ? `¥${price}/天` : `¥${price}`;
}

function currentSelectedExtraSymptomIds() {
  const selectedNames = new Set(currentLinkedSelectedSymptoms.value);
  return extraSymptomOptions.value
    .filter((item) => selectedNames.has(item.name))
    .map((item) => item.id);
}

function sortSelectedProducts() {
  selected.value = [...selected.value].sort((left, right) => {
    const leftRank = isAddonProduct(left) ? 1 : 0;
    const rightRank = isAddonProduct(right) ? 1 : 0;
    if (leftRank !== rightRank) return leftRank - rightRank;
    return String(left.name || "").localeCompare(String(right.name || ""), "zh-CN");
  });
}

function formatHistoryDate(value) {
  if (!value) return "--";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "--";
  return `${date.getFullYear()}-${`${date.getMonth() + 1}`.padStart(2, "0")}-${`${date.getDate()}`.padStart(2, "0")}`;
}

function mapHistoryRecord(item, currentSessionId) {
  const bundle = item.session ? item : {
    session: item.session || item.Session,
    diagnosis: item.diagnosis || item.Diagnosis,
    payment: item.payment || item.Payment
  };
  const session = bundle.session || bundle.Session || {};
  const diagnosis = bundle.diagnosis || bundle.Diagnosis || {};
  const submittedSymptoms = diagnosis.submittedSymptoms || diagnosis.SubmittedSymptoms || [];
  const primaryId = diagnosis.primaryCategoryId || diagnosis.PrimaryCategoryId || "";
  const secondaryId = diagnosis.secondaryCategoryId || diagnosis.SecondaryCategoryId || "";
  const extraSymptoms = String(diagnosis.extraSymptoms || diagnosis.ExtraSymptoms || "")
    .split(/[、，,\n]/)
    .map((itemText) => itemText.trim())
    .filter(Boolean);

  return {
    id: session.id || session.Id || "",
    sessionNo: session.sessionNo || session.SessionNo || "--",
    queuedAt: session.queuedAt || session.QueuedAt || "",
    isCurrent: (session.id || session.Id || "") === currentSessionId,
    title: `${primaryCategoryMap.value.get(primaryId) || "调理分类"} / ${secondaryCategoryMap.value.get(secondaryId) || "具体症候"}`,
    symptomGroups: submittedSymptoms.length
      ? submittedSymptoms.map((record) => ({
          id: record.id || record.Id || Math.random().toString(36).slice(2),
          title: `${record.primaryName || record.PrimaryName || primaryCategoryMap.value.get(primaryId) || "调理分类"} / ${
            record.secondaryName || record.SecondaryName || secondaryCategoryMap.value.get(secondaryId) || "具体症候"
          }`,
          symptoms: record.symptoms || record.Symptoms || []
        }))
      : [
          {
            id: `${session.id || session.Id || "fallback"}-base`,
            title: `${primaryCategoryMap.value.get(primaryId) || "调理分类"} / ${secondaryCategoryMap.value.get(secondaryId) || "具体症候"}`,
            symptoms: extraSymptoms
          }
        ],
    supplement: diagnosis.otherIssues || diagnosis.OtherIssues || "",
    paymentStatus: bundle.payment?.status || bundle.Payment?.Status || ""
  };
}

async function loadMemberHistory(session) {
  const memberId = session?.member?.id || session?.Member?.Id || session?.session?.memberId || session?.Session?.MemberId;
  const currentSessionId = session?.session?.id || session?.Session?.Id || "";

  if (!memberId) {
    memberHistoryRecords.value = [];
    return;
  }

  memberHistoryLoading.value = true;
  try {
    const result = await api(`/api/member/${memberId}/dashboard`);
    const rawSessions = result.sessions || result.Sessions || [];
    memberHistoryRecords.value = rawSessions
      .map((item) => mapHistoryRecord(item, currentSessionId))
      .filter((item) => !item.isCurrent && (item.symptomGroups.some((group) => group.symptoms.length) || item.supplement))
      .sort((left, right) => String(right.queuedAt).localeCompare(String(left.queuedAt)))
      .slice(0, 1);
  } catch {
    memberHistoryRecords.value = [];
  } finally {
    memberHistoryLoading.value = false;
  }
}

async function logout() {
  await stopRealtime();
  try {
    await fetch(apiUrl("/api/auth/logout"), { method: "POST" });
  } catch {
    // Local logout should still complete if the network is unavailable.
  }

  consultant.value = null;
  queue.value = [];
  consultantQueueLoaded.value = false;
  activeSession.value = null;
  selected.value = [];
  memberHistoryRecords.value = [];
  symptomSubmissionMap.value = {};
  localStorage.removeItem("tea-consultant");
  clearConsultantSessionRestoreState();
  notifyConsultantAuthChanged();
  notifyConsultantStatusChanged();
  setFeedback("已退出顾问账号。");
}

function handleLogoutRequest() {
  logout().catch((error) => {
    setFeedback(error?.message || "退出失败，请稍后重试。");
  });
}

async function loadBootstrap() {
  const result = await api("/api/bootstrap");
  categories.value = result.categories || result.Categories || [];
  const settings = result.consultationSettings || result.ConsultationSettings || {};
  consultationSettings.value = {
    liveVideoEnabled: settings.liveVideoEnabled ?? settings.LiveVideoEnabled ?? true
  };
  const first = categories.value[0];
  diagnosisForm.primaryCategoryId = first?.id || "fallback-0";
  diagnosisForm.secondaryCategoryId = first?.children?.[0]?.id || "fallback-0-0";
  await loadExtraSymptoms(diagnosisForm.secondaryCategoryId, { preserveExisting: false });
}

async function fillDiagnosisFromSession(session) {
  const diagnosis = session?.diagnosis || session?.Diagnosis;
  hydratingDiagnosisForm.value = true;

  try {
  if (!diagnosis) {
    symptomSubmissionMap.value = {
      ...symptomSubmissionMap.value,
      [activeSessionId.value]: []
    };
    diagnosisForm.otherIssues = "";
    diagnosisForm.consultantNotes = "";
    diagnosisForm.extraSymptoms = "";
    await loadExtraSymptoms(diagnosisForm.secondaryCategoryId, { preserveExisting: false });
    resetDiagnosisDirty();
    return;
  }

  diagnosisForm.primaryCategoryId = diagnosis.primaryCategoryId || diagnosis.PrimaryCategoryId || diagnosisForm.primaryCategoryId;
  diagnosisForm.secondaryCategoryId = diagnosis.secondaryCategoryId || diagnosis.SecondaryCategoryId || diagnosisForm.secondaryCategoryId;
  diagnosisForm.extraSymptoms = diagnosis.extraSymptoms || diagnosis.ExtraSymptoms || "";
  diagnosisForm.otherIssues = diagnosis.otherIssues || diagnosis.OtherIssues || "";
  diagnosisForm.consultantNotes = diagnosis.consultantNotes || diagnosis.ConsultantNotes || "";

  const submittedSymptoms = diagnosis.submittedSymptoms || diagnosis.SubmittedSymptoms || [];
  symptomSubmissionMap.value = {
    ...symptomSubmissionMap.value,
    [(session?.session?.id || session?.Session?.Id || activeSessionId.value)]: submittedSymptoms.map((item) => ({
      id: item.id || item.Id,
      primaryCategoryId: item.primaryCategoryId || item.PrimaryCategoryId,
      primaryName: item.primaryName || item.PrimaryName,
      secondaryCategoryId: item.secondaryCategoryId || item.SecondaryCategoryId,
      secondaryName: item.secondaryName || item.SecondaryName,
      symptoms: item.symptoms || item.Symptoms || [],
      submittedAt: item.submittedAt || item.SubmittedAt
    }))
  };

  await loadExtraSymptoms(diagnosisForm.secondaryCategoryId, { preserveExisting: Boolean(diagnosisForm.extraSymptoms) });
  resetDiagnosisDirty();
  } finally {
    hydratingDiagnosisForm.value = false;
  }
}

async function refresh() {
  if (!consultant.value) return;

  const result = await api(`/api/sessions/queue?serviceMode=${encodeURIComponent(moduleServiceMode.value)}`);
  queue.value = result.queue || result.Queue || [];
  consultantQueueLoaded.value = true;

  const sourceQueue = visibleQueue.value;
  const restoreState = readConsultantSessionRestoreState();
  const restoredSessionId =
    String(restoreState?.consultantId || "") === String(consultant.value?.id || consultant.value?.Id || "")
      ? restoreState?.consultantAcceptedSessionId || restoreState?.sessionId || ""
      : "";
  const current =
    sourceQueue.find((item) => {
      return (
        restoredSessionId &&
        (item.session?.id || item.Session?.Id) === restoredSessionId &&
        (item.session?.serviceMode || item.Session?.ServiceMode) === moduleServiceMode.value &&
        (item.session?.status || item.Session?.Status) === "active" &&
        String(item.session?.consultantId || item.Session?.ConsultantId || "") === String(consultant.value?.id || consultant.value?.Id || "")
      );
    }) ||
    sourceQueue.find((item) => (item.session?.id || item.Session?.Id) === activeSessionId.value) ||
    sourceQueue.find(
      (item) =>
        (item.session?.consultantId || item.Session?.ConsultantId) === (consultant.value.id || consultant.value.Id) &&
        (item.session?.status || item.Session?.Status) === "active"
    ) ||
    sourceQueue[0] ||
    null;

  activeSession.value = current;
  await syncRealtimeSessionGroup();
  if (!current || (current.session?.serviceMode || current.Session?.ServiceMode) !== "live_video" || (current.session?.status || current.Session?.Status) !== "active") {
    clearConsultantSessionRestoreState();
  }
  const currentSessionId = current?.session?.id || current?.Session?.Id || "";
  if (currentSessionId && currentSessionId === activeSessionId.value && diagnosisDraftDirty.value) {
    return;
  }
  await fillDiagnosisFromSession(current);
}

async function refreshDiary(page = 1) {
  if (!consultant.value) return;
  diaryLoading.value = true;
  try {
    const consultantId = consultant.value.id || consultant.value.Id;
    const params = new URLSearchParams({
      consultantId,
      page: String(page),
      pageSize: String(diaryData.value.pagination.pageSize || 20),
      unrepliedOnly: diaryFilters.unrepliedOnly ? "true" : "false"
    });
    if (diaryFilters.query.trim()) {
      params.set("query", diaryFilters.query.trim());
    }

    const result = await api(`/api/consultant/therapy-diary?${params.toString()}`);
    diaryData.value = {
      items: result.items || result.Items || [],
      pagination: result.pagination || result.Pagination || {
        page,
        pageSize: 20,
        totalCount: 0,
        totalPages: 0
      }
    };
  } catch (error) {
    setFeedback(error.message || "随访动态加载失败，请稍后重试。");
  } finally {
    diaryLoading.value = false;
  }
}

async function submitDiaryReply(postId) {
  const contentText = String(diaryReplyDrafts.value[postId] || "").trim();
  if (!contentText) {
    setFeedback("请先填写回复内容。");
    return;
  }

  try {
    await api(`/api/consultant/therapy-diary/${postId}/comments`, {
      method: "POST",
      body: JSON.stringify({
        authorRole: "consultant",
        authorId: consultant.value.id || consultant.value.Id,
        contentText
      })
    });
    diaryReplyDrafts.value = {
      ...diaryReplyDrafts.value,
      [postId]: ""
    };
    await refreshDiary(diaryData.value.pagination.page || 1);
    setFeedback("随访回复已发送。");
  } catch (error) {
    setFeedback(error.message || "回复失败，请稍后重试。");
  }
}

async function stopRealtime() {
  if (realtimeRetryHandle.value) {
    window.clearTimeout(realtimeRetryHandle.value);
    realtimeRetryHandle.value = null;
  }
  if (realtimeConnection.value) {
    await realtimeConnection.value.stop();
    realtimeConnection.value = null;
  }
  joinedSessionId.value = "";
  joinedOnlineChatSessionIds.value = [];
  realtimeState.value = "disconnected";
}

function scheduleRealtimeRetry() {
  if (realtimeRetryHandle.value || !consultant.value) return;
  realtimeRetryHandle.value = window.setTimeout(async () => {
    realtimeRetryHandle.value = null;
    if (!consultant.value) return;
    try {
      await startRealtime();
    } catch {
      scheduleRealtimeRetry();
    }
  }, 3000);
}

async function syncRealtimeSessionGroup() {
  const connection = realtimeConnection.value;
  if (!connection || connection.state !== signalR.HubConnectionState.Connected) return;

  if (isOnlineChatModule.value) {
    if (joinedSessionId.value) {
      await connection.invoke("LeaveSession", joinedSessionId.value);
      joinedSessionId.value = "";
    }

    const nextSessionIds = visibleQueue.value
      .map((item) => item.session?.id || item.Session?.Id || "")
      .filter(Boolean);
    const nextSet = new Set(nextSessionIds);
    for (const sessionId of joinedOnlineChatSessionIds.value) {
      if (!nextSet.has(sessionId)) {
        await connection.invoke("LeaveSession", sessionId);
      }
    }
    for (const sessionId of nextSessionIds) {
      if (!joinedOnlineChatSessionIds.value.includes(sessionId)) {
        await connection.invoke("JoinSession", sessionId);
      }
    }
    joinedOnlineChatSessionIds.value = nextSessionIds;
    return;
  }

  for (const sessionId of joinedOnlineChatSessionIds.value) {
    await connection.invoke("LeaveSession", sessionId);
  }
  joinedOnlineChatSessionIds.value = [];

  const nextSessionId = activeSessionId.value;
  if (joinedSessionId.value && joinedSessionId.value !== nextSessionId) {
    await connection.invoke("LeaveSession", joinedSessionId.value);
    joinedSessionId.value = "";
  }

  if (nextSessionId && joinedSessionId.value !== nextSessionId) {
    await connection.invoke("JoinSession", nextSessionId);
    joinedSessionId.value = nextSessionId;
  }
}

async function startRealtime() {
  if (realtimeConnection.value?.state === signalR.HubConnectionState.Connected) {
    realtimeState.value = "connected";
    await syncRealtimeSessionGroup();
    return;
  }

  await stopRealtime();
  if (!consultant.value) return;

  const connection = new signalR.HubConnectionBuilder()
    .withUrl(`${apiOrigin()}/hubs/realtime`, { withCredentials: false })
    .withAutomaticReconnect()
    .build();

  realtimeState.value = "connecting";

  connection.on("queueChanged", async () => {
    await refresh();
  });

  connection.on("sessionChanged", async () => {
    await refresh();
  });

  connection.on("signalReceived", async (payload) => {
    const sessionId = payload?.sessionId || payload?.SessionId || payload?.message?.sessionId || payload?.Message?.SessionId || "";
    if (!payload || !sessionId || sessionId === joinedSessionId.value) {
      const signal = parseConsultantSignalEnvelope(payload);
      await handleConsultantSignal(payload);
      if (signal?.type === "webrtc-hangup") {
        await refresh();
      }
    }
  });

  connection.on("chatMessageReceived", async (payload) => {
    const sessionId = payload?.sessionId || payload?.SessionId || payload?.message?.sessionId || payload?.Message?.SessionId || "";
    if (sessionId && sessionId === activeSessionId.value) {
      upsertConsultantChatMessage(payload?.message || payload?.Message || payload);
      if (activeServiceMode.value === "online_chat") {
        await markConsultantChatRead();
      }
    } else if (sessionId && isOnlineChatModule.value) {
      consultantChatUnread.value = {
        ...consultantChatUnread.value,
        [sessionId]: Number(consultantChatUnread.value[sessionId] || 0) + 1
      };
    }
  });

  connection.onreconnected(async () => {
    realtimeState.value = "connected";
    await connection.invoke("JoinConsultants");
    await syncRealtimeSessionGroup();
    await refresh();
    if (activeServiceMode.value === "live_video" && (activeSession.value?.session?.status || activeSession.value?.Session?.Status) === "active") {
      await prepareConsultantRtcReady();
    }
  });

  connection.onreconnecting(() => {
    realtimeState.value = "reconnecting";
  });

  connection.onclose(() => {
    realtimeConnection.value = null;
    joinedSessionId.value = "";
    joinedOnlineChatSessionIds.value = [];
    realtimeState.value = "disconnected";
    scheduleRealtimeRetry();
  });

  await connection.start();
  await connection.invoke("JoinConsultants");
  realtimeConnection.value = connection;
  realtimeState.value = "connected";
  await syncRealtimeSessionGroup();
  await refresh();
}

function openSession(session) {
  activeSession.value = session;
  syncRealtimeSessionGroup().catch(() => {});
  if ((session.session?.serviceMode || session.Session?.ServiceMode) === "online_chat") {
    loadConsultantChatMessages().catch(() => {});
  }
  fillDiagnosisFromSession(session).catch(() => {});
  loadMemberHistory(session).catch(() => {});
}

async function openOnlineChatSession(session) {
  if (!session) return;
  const sessionId = session.session?.id || session.Session?.Id || "";
  const status = session.session?.status || session.Session?.Status || "";
  activeSession.value = session;
  await syncRealtimeSessionGroup().catch(() => {});
  await fillDiagnosisFromSession(session).catch(() => {});
  await loadMemberHistory(session).catch(() => {});

  if (sessionId && status === "queued") {
    await accept(sessionId);
    return;
  }

  await loadConsultantChatMessages().catch(() => {});
}

async function accept(id) {
  if (!consultant.value) {
    setFeedback("请先登录顾问账号。");
    return;
  }

  const current = queue.value.find((item) => (item.session?.id || item.Session?.Id) === id);
  const currentMode = current?.session?.serviceMode || current?.Session?.ServiceMode || "live_video";
  const actionLabel = currentMode === "uploaded_media"
    ? "已打开当前会员的图视资料。"
    : currentMode === "online_chat"
      ? "已接入当前会员的在线客服。"
      : "已接入当前会员的视频评估。";
  const shouldPrewarmRtc = currentMode === "live_video";
  const prewarmPromise = shouldPrewarmRtc ? prewarmConsultantRtcResources().catch(() => {}) : Promise.resolve();
  const acceptedResult = await api(`/api/sessions/${id}/accept`, {
    method: "POST",
    body: JSON.stringify({
      consultantId: consultant.value.id || consultant.value.Id,
      ConsultantId: consultant.value.id || consultant.value.Id
    })
  });
  const acceptedSession = acceptedResult.session || acceptedResult.Session || acceptedResult;
  await prewarmPromise;

  activeSession.value = acceptedSession;
  await fillDiagnosisFromSession(acceptedSession);
  setFeedback(actionLabel);
  await syncRealtimeSessionGroup();
  if ((acceptedSession?.session?.serviceMode || acceptedSession?.Session?.ServiceMode || currentMode) === "online_chat") {
    await loadConsultantChatMessages();
  }
  if ((acceptedSession?.session?.serviceMode || acceptedSession?.Session?.ServiceMode || current?.session?.serviceMode || current?.Session?.ServiceMode) === "live_video") {
    await prepareConsultantRtcReady();
  }
  await Promise.allSettled([loadMemberHistory(acceptedSession), searchProducts(), refresh()]);
}

async function endSession() {
  if (!consultant.value) {
    setFeedback("请先登录顾问账号。");
    return;
  }

  if (!activeSessionId.value) {
    setFeedback("请先接入一个正在接诊的会员。");
    return;
  }

  const memberName = activeMemberName.value || "当前会员";

  await api(`/api/sessions/${activeSessionId.value}/end`, {
    method: "POST",
    body: JSON.stringify({
      consultantId: consultant.value.id || consultant.value.Id,
      ConsultantId: consultant.value.id || consultant.value.Id
    })
  });

  await sendConsultantSignal("webrtc-hangup", { reason: "consultant-ended" });
  await cleanupConsultantPeer({ stopLocal: true });
  setFeedback(`${memberName} 成功结束接诊。`);
  completionDialog.title = "结束接诊";
  completionDialog.message = `${memberName} 成功结束接诊。`;
  completionDialog.description = "本次接诊已经完成，当前页面数据也已同步更新。";
  completionDialog.tone = "success";
  completionDialog.visible = true;
  await refresh();
}

async function saveDiagnosis() {
  if (!activeSessionId.value) return;
  syncExtraSymptoms();

  await api(`/api/sessions/${activeSessionId.value}/diagnosis`, {
    method: "POST",
    body: JSON.stringify({
      ...diagnosisForm,
      submittedSymptoms: activeSymptomSubmissions.value.map((item) => ({
        id: item.id,
        primaryCategoryId: item.primaryCategoryId || "",
        primaryName: item.primaryName || "",
        secondaryCategoryId: item.secondaryCategoryId || "",
        secondaryName: item.secondaryName || "",
        symptoms: item.symptoms || [],
        submittedAt: item.submittedAt || ""
      }))
    })
  });
  resetDiagnosisDirty();
}

function closeCompletionDialog() {
  completionDialog.visible = false;
}

function mediaAssetUrl(asset) {
  return asset?.previewUrl || asset?.PreviewUrl || asset?.storageUrl || asset?.StorageUrl || "";
}

function mediaAssetLabel(asset, index) {
  const capturedAt = asset?.capturedAt || asset?.CapturedAt;
  const kind = assetKind(asset);
  const prefix = kind === "video" ? "诊断视频" : kind === "audio" ? "语音描述" : "诊断图片";
  if (!capturedAt) return `${prefix} ${index + 1}`;

  const date = new Date(capturedAt);
  if (Number.isNaN(date.getTime())) return `${prefix} ${index + 1}`;

  return `${prefix} ${date.toLocaleString("zh-CN", { hour12: false })}`;
}

function imageExtension(mimeType) {
  if (mimeType === "image/jpeg") return "jpg";
  if (mimeType === "image/webp") return "webp";
  return "png";
}

async function uploadScreenshotBlob(sessionId, blob) {
  if (!sessionId) {
    throw new Error("当前会话不存在，无法保存视频截屏。");
  }

  const extension = imageExtension(blob.type);
  const localAssetId = `local-screenshot-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
  const previewUrl = URL.createObjectURL(blob);

  capturedMediaAssets.value = {
    ...capturedMediaAssets.value,
    [sessionId]: [
      {
        id: localAssetId,
        type: "screenshot",
        previewUrl,
        capturedAt: new Date().toISOString(),
        operatorId: consultant.value?.id || consultant.value?.Id || "consultant",
        uploadState: "local"
      },
      ...(capturedMediaAssets.value[sessionId] || [])
    ]
  };

  try {
    const tokenResult = await api("/api/storage/qiniu/upload-token", {
      method: "POST",
      body: JSON.stringify({
        sessionId,
        type: "screenshot",
        extension
      })
    });

    const uploadHost = tokenResult.uploadHost || tokenResult.UploadHost;
    const uploadKey = tokenResult.key || tokenResult.Key;
    const uploadToken = tokenResult.token || tokenResult.Token;

    const formData = new FormData();
    formData.append("key", uploadKey);
    formData.append("token", uploadToken);
    formData.append("file", blob, `screenshot-${Date.now()}.${extension}`);

    const uploadResponse = await fetch(uploadHost, {
      method: "POST",
      body: formData
    });

    if (!uploadResponse.ok) {
      throw new Error("七牛云上传失败，请稍后重试。");
    }

    const publicUrl =
      tokenResult.publicUrl ||
      tokenResult.PublicUrl ||
      `${tokenResult.domain || tokenResult.Domain}/${uploadKey}`;

    capturedMediaAssets.value = {
      ...capturedMediaAssets.value,
      [sessionId]: (capturedMediaAssets.value[sessionId] || []).map((item) =>
        (item.id || item.Id) === localAssetId
          ? {
              ...item,
              storageUrl: publicUrl,
              uploadState: "uploaded"
            }
          : item
      )
    };

    await api(`/api/sessions/${sessionId}/assets/external`, {
      method: "POST",
      body: JSON.stringify({
        type: "screenshot",
        storageUrl: publicUrl,
        operatorId: consultant.value?.id || consultant.value?.Id || "consultant"
      })
    });

    await refresh();
    setFeedback("视频截屏已保存到当前会话。");
  } catch (error) {
    capturedMediaAssets.value = {
      ...capturedMediaAssets.value,
      [sessionId]: (capturedMediaAssets.value[sessionId] || []).map((item) =>
        (item.id || item.Id) === localAssetId
          ? {
              ...item,
              uploadState: "failed"
            }
          : item
      )
    };
    setFeedback(error.message || "视频截屏上传失败，已保留本地截屏预览。");
  }
}

async function captureVideoScreenshot() {
  const sessionId = activeSessionId.value;
  if (!sessionId) {
    setFeedback("请先接入一个会话，再进行视频截屏。");
    return;
  }

  if (activeServiceMode.value !== "live_video") {
    setFeedback("图视类接诊不支持视频截屏。");
    return;
  }

  const video = consultantRemoteVideoRef.value;
  if (!video || !consultantRemoteMediaStream.value) {
    setFeedback("当前没有可截取的视频画面。");
    return;
  }

  const width = video.videoWidth || video.clientWidth || 0;
  const height = video.videoHeight || video.clientHeight || 0;
  if (!width || !height) {
    setFeedback("视频画面尚未准备完成，请稍后再试。");
    return;
  }

  uploadingImage.value = true;
  try {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    if (!context) {
      throw new Error("当前浏览器不支持视频截屏。");
    }

    context.drawImage(video, 0, 0, width, height);
    const blob = await new Promise((resolve, reject) => {
      canvas.toBlob((result) => {
        if (result) {
          resolve(result);
          return;
        }
        reject(new Error("截屏生成失败，请稍后重试。"));
      }, "image/png");
    });

    await uploadScreenshotBlob(sessionId, blob);
  } catch (error) {
    setFeedback(error.message || "视频截屏失败，请稍后重试。");
  } finally {
    uploadingImage.value = false;
  }
}

async function searchCatalogProducts() {
  const memberId = activeMember.value?.id || activeMember.value?.Id || "";
  const result = await api(
    `/api/products?query=${encodeURIComponent(planForm.query)}&line=${encodeURIComponent(planForm.line)}&memberId=${encodeURIComponent(memberId)}&sessionId=${encodeURIComponent(activeSessionId.value)}&applyDiagnosisFilter=false`
  );
  searchedProducts.value = result.products || result.Products || [];
  catalogSearchPerformed.value = true;
}

async function searchProducts() {
  if (!activeSessionId.value || !canShowRecommendedProducts.value) {
    recommendedProducts.value = [];
    return;
  }

  const memberId = activeMember.value?.id || activeMember.value?.Id || "";
  const result = await api(
    `/api/products?line=${encodeURIComponent(planForm.line)}&memberId=${encodeURIComponent(memberId)}&sessionId=${encodeURIComponent(activeSessionId.value)}`
  );
  recommendedProducts.value = result.products || result.Products || [];
}

function addProduct(product) {
  const productId = product.id || product.Id;
  const existed = selected.value.find((item) => item.productId === productId);
  if (existed) {
    if (!isTeaProduct(existed)) existed.quantity += 1;
    return;
  }

  selected.value.push({
    productId,
    sku: product.sku || product.Sku,
    productNumber: product.productNumber || product.ProductNumber || "",
    name: product.name || product.Name,
    line: product.line || product.Line,
    price: Number(product.price || product.Price || 0),
    productRole: resolveProductRoleValue(product),
    productRoleLabel: product.productRoleLabel || product.ProductRoleLabel || (isAddonProduct(product) ? "附品" : "主产品"),
    extraSymptomNames: product.extraSymptomNames || product.ExtraSymptomNames || [],
    quantity: 1,
    days: isTeaProduct(product) ? planDays.value : null,
    customDays: false
  });

  sortSelectedProducts();
}

function changeQuantity(productId, delta) {
  const target = selected.value.find((item) => item.productId === productId);
  if (!target || isTeaProduct(target)) return;
  target.quantity = Math.max(1, target.quantity + delta);
}

function removeProduct(productId) {
  selected.value = selected.value.filter((item) => item.productId !== productId);
}

function itemSubtotal(item) {
  if (isTeaProduct(item)) {
    return Number(item.price || 0) * Number(item.quantity || 1) * Number(item.days || planDays.value);
  }
  return Number(item.price || 0) * Number(item.quantity || 1);
}

function setTeaItemDays(item, value) {
  const nextDays = Math.max(1, Number(value || planDays.value));
  item.days = nextDays;
  item.customDays = nextDays !== planDays.value;
}

function appendSymptomRecord() {
  const sessionId = activeSessionId.value;
  if (!sessionId) {
    const message = "请先从接诊队列中接入一个会员。";
    setFeedback(message);
    completionDialog.title = "无法加入";
    completionDialog.message = "当前还没有可用的接诊会话。";
    completionDialog.description = message;
    completionDialog.tone = "error";
    completionDialog.visible = true;
    return;
  }

  syncExtraSymptoms();
  const symptoms = [...currentLinkedSelectedSymptoms.value];

  const currentRecords = symptomSubmissionMap.value[sessionId] || [];
  const record = {
    id: `${sessionId}-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
    primaryCategoryId: diagnosisForm.primaryCategoryId,
    primaryName: selectedTypeCard.value?.name || "未分类",
    secondaryCategoryId: diagnosisForm.secondaryCategoryId,
    secondaryName: selectedSecondaryOption.value?.name || "未选择症候",
    symptoms,
    submittedAt: new Date().toLocaleTimeString("zh-CN", {
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit"
    })
  };

  symptomSubmissionMap.value = {
    ...symptomSubmissionMap.value,
    [sessionId]: [...currentRecords, record]
  };

  const message = symptoms.length
    ? `${record.secondaryName} 的症状已加入待提交列表。`
    : `${record.secondaryName} 已加入待提交列表，可稍后再补充附加症状。`;
  setFeedback(message);
  completionDialog.title = "症状列表";
  completionDialog.message = "当前症状已加入列表。";
  completionDialog.description = `${message} 你可以继续补充其他症状，或在左侧统一提交症状与补充。`;
  completionDialog.tone = "success";
  completionDialog.visible = true;
}

function removeSymptomRecord(recordId) {
  if (!activeSessionId.value) return;

  symptomSubmissionMap.value = {
    ...symptomSubmissionMap.value,
    [activeSessionId.value]: activeSymptomSubmissions.value.filter((item) => item.id !== recordId)
  };

  setFeedback("已删除这条症状记录，可重新选择后再提交。");
}

async function saveSubmittedSymptoms() {
  if (!activeSessionId.value) {
    setFeedback("请先从接诊队列中接入一个会员。");
    return;
  }

  if (!activeSymptomSubmissions.value.length && !diagnosisForm.otherIssues.trim()) {
    setFeedback("请先添加症状记录或填写综合补充。");
    return;
  }

  if (!diagnosisForm.primaryCategoryId || !diagnosisForm.secondaryCategoryId) {
    setFeedback("请先完成调理大类和二级症候选择。");
    return;
  }

  try {
    await saveDiagnosis();
    await refresh();
    await searchProducts();
    if (catalogSearchPerformed.value || hasCatalogSearchCriteria.value) {
      await searchCatalogProducts();
    }
    setFeedback("症状与综合补充已保存到数据库。");
    completionDialog.title = "症状与补充";
    completionDialog.message = "症状与综合补充已保存。";
    completionDialog.description = "当前会员的症状记录和综合补充内容已经同步到数据库。";
    completionDialog.tone = "success";
    completionDialog.visible = true;
  } catch (error) {
    const message = error?.message || "症状与综合补充保存失败，请稍后重试。";
    setFeedback(message);
    completionDialog.title = "保存失败";
    completionDialog.message = "症状与综合补充未能成功保存。";
    completionDialog.description = message;
    completionDialog.tone = "error";
    completionDialog.visible = true;
  }
}

async function submitPlan() {
  if (!activeSessionId.value) {
    setFeedback("请先选择一个会话。");
    return;
  }

  if (!selected.value.length) {
    setFeedback("请至少加入一个推荐商品。");
    return;
  }

  try {
    await saveDiagnosis();
    await api(`/api/sessions/${activeSessionId.value}/plan`, {
      method: "POST",
      body: JSON.stringify({
        planItems: selected.value.map((item) => ({
          productId: item.productId,
          quantity: item.quantity,
          days: isTeaProduct(item) ? Number(item.days || planDays.value) : null
        })),
        days: planDays.value,
        actualTotalPrice: actualSelectedTotal.value,
        precautions: planForm.precautions
      })
    });

    setFeedback("食疗方案已提交给会员端。");
    completionDialog.title = "食疗方案";
    completionDialog.message = "食疗方案已提交给会员端。";
    completionDialog.description = "会员端将实时收到调理方案、订单金额和后续支付信息。";
    completionDialog.tone = "success";
    completionDialog.visible = true;
    await refresh();
  } catch (error) {
    const message = error?.message || "食疗方案提交失败，请稍后重试。";
    setFeedback(message);
    completionDialog.title = "提交失败";
    completionDialog.message = "食疗方案未能成功提交。";
    completionDialog.description = message;
    completionDialog.tone = "error";
    completionDialog.visible = true;
  }
}

watch(
  () => diagnosisForm.primaryCategoryId,
  () => {
    const firstChild = selectedTypeCard.value?.children?.[0];
    if (firstChild) diagnosisForm.secondaryCategoryId = firstChild.id;
  }
);

watch(
  () => diagnosisForm.secondaryCategoryId,
  async () => {
    await loadExtraSymptoms(diagnosisForm.secondaryCategoryId, { preserveExisting: Boolean(diagnosisForm.extraSymptoms) });
  }
);

watch(
  () => diagnosisForm.extraSymptoms,
  (value) => {
    if (!value) {
      selectedExtraSymptoms.value = [];
    }
  }
);

watch(
  () => [diagnosisForm.otherIssues, diagnosisForm.consultantNotes].join("|"),
  () => {
    markDiagnosisDirty();
  }
);

watch(
  () => activeSessionId.value,
  () => {
    manualActualTotal.value = "";
  }
);

  watch(
    () => planDays.value,
    (days) => {
      selected.value.forEach((item) => {
        if (isTeaProduct(item) && !item.customDays) {
        item.days = days;
      }
      });
    }
  );

watch(
  () => consultant.value?.id || consultant.value?.Id,
  async (value) => {
    if (!value) {
      consultantQueueLoaded.value = false;
      await stopRealtime();
    }
    notifyConsultantAuthChanged();
    notifyConsultantStatusChanged();
  }
);

watch(
  () => activeSessionId.value,
  async () => {
    await syncRealtimeSessionGroup();
    if (activeSession.value) {
      await loadMemberHistory(activeSession.value);
      if (activeServiceMode.value === "online_chat") {
        await loadConsultantChatMessages();
      } else {
        await searchProducts();
        if (catalogSearchPerformed.value || hasCatalogSearchCriteria.value) {
          await searchCatalogProducts();
        }
      }
    } else {
      memberHistoryRecords.value = [];
      memberHistoryLoading.value = false;
      consultantChatMessages.value = [];
      recommendedProducts.value = [];
      searchedProducts.value = [];
      catalogSearchPerformed.value = false;
    }
  }
);

watch(
  () => [
    consultant.value?.id || consultant.value?.Id || "",
    activeSessionId.value,
    activeServiceMode.value,
    activeSession.value?.session?.status || activeSession.value?.Session?.Status || ""
  ].join("|"),
  () => {
    if (consultant.value && !consultantQueueLoaded.value) {
      return;
    }
    const consultantId = consultant.value?.id || consultant.value?.Id || "";
    const session = activeSession.value;
    const assignedConsultantId = session?.session?.consultantId || session?.Session?.ConsultantId || "";
    const serviceMode = session?.session?.serviceMode || session?.Session?.ServiceMode || "";
    const status = session?.session?.status || session?.Session?.Status || "";
    if (!consultantId || !activeSessionId.value || serviceMode !== "live_video" || status !== "active" || String(assignedConsultantId) !== String(consultantId)) {
      clearConsultantSessionRestoreState();
      return;
    }

    persistConsultantSessionRestoreState(session);
  },
  { immediate: true }
);

watch(
  () => [activeSessionId.value, activeServiceMode.value, activeSession.value?.session?.status || activeSession.value?.Session?.Status || ""].join("|"),
  async () => {
    const status = activeSession.value?.session?.status || activeSession.value?.Session?.Status || "";
    if (!activeSessionId.value || activeServiceMode.value !== "live_video") {
      consultantCallState.value = "idle";
      await cleanupConsultantPeer({ stopLocal: true });
      return;
    }

    if (status === "active") {
      if (["idle", "ended", "failed"].includes(consultantCallState.value)) {
        await prepareConsultantRtcReady();
      }
      return;
    }

    if (["completed", "plan_ready", "paid"].includes(status)) {
      consultantCallState.value = "ended";
      await cleanupConsultantPeer({ stopLocal: true });
    }
  },
  { immediate: true }
);

watch(
  () => [visibleQueue.value.length, realtimeState.value].join("|"),
  () => {
    notifyConsultantStatusChanged();
  },
  { immediate: true }
);

onMounted(async () => {
  await loadBootstrap();
  await refresh();
  await refreshDiary(1);
  await searchProducts();
  if (catalogSearchPerformed.value || hasCatalogSearchCriteria.value) {
    await searchCatalogProducts();
  }
  window.addEventListener("tea-consultant-request-logout", handleLogoutRequest);
  notifyConsultantAuthChanged();
  notifyConsultantStatusChanged();
  if (consultant.value) {
    try {
      await startRealtime();
    } catch {
      scheduleRealtimeRetry();
    }
  }
});

onBeforeUnmount(() => {
  window.removeEventListener("tea-consultant-request-logout", handleLogoutRequest);
  stopRealtime().catch(() => {});
  cleanupConsultantPeer({ stopLocal: true }).catch(() => {});
});
</script>

<template>
  <div class="operator-shell">
    <div v-if="feedback" class="feedback-banner">{{ feedback }}</div>

    <section class="module-hero">
      <div>
        <div class="hero-kicker">顾问端模块</div>
        <h2>{{ moduleTitle }}</h2>
        <p>{{ moduleSubtitle }}</p>
      </div>
      <span v-if="isVideoModule && !consultationSettings.liveVideoEnabled" class="badge soft">视频接诊已关闭</span>
      <span v-else class="badge accent">模块运行中</span>
    </section>

    <div class="consultant-work-tabs">
      <button :class="{ active: activeWorkspaceTab === 'workbench' }" @click="activeWorkspaceTab = 'workbench'">接诊工作台</button>
      <button :class="{ active: activeWorkspaceTab === 'diary' }" @click="activeWorkspaceTab = 'diary'; refreshDiary(1)">调理日记 / 随访动态</button>
    </div>

    <template v-if="activeWorkspaceTab === 'workbench'">
    <section v-if="videoModuleDisabled" class="disabled-module-panel">
      <div class="empty-box">
        <h3>视频接诊暂未开启</h3>
        <p>后台已关闭新的视频接诊申请；如果已有排队或接诊中的视频会话，会继续显示在本模块中。</p>
      </div>
    </section>
    <template v-else>
    <section v-if="isOnlineChatModule" class="wechat-chat-shell">
      <aside class="wechat-session-list">
        <div class="wechat-session-head">
          <div>
            <h3>在线接诊</h3>
            <p>当前 {{ visibleQueue.length }} 个会话</p>
          </div>
          <span class="badge accent">实时</span>
        </div>

        <div v-if="visibleQueue.length" class="wechat-session-scroll">
          <article
            v-for="(session, index) in visibleQueue"
            :key="session.session?.id || session.Session?.Id"
            :class="['wechat-session-item', { active: (session.session?.id || session.Session?.Id) === activeSessionId }]"
            @click="openOnlineChatSession(session)"
          >
            <div class="wechat-avatar">{{ (session.member?.name || session.Member?.Name || '会').slice(0, 1) }}</div>
            <div class="wechat-session-copy">
              <div class="wechat-session-title">
                <strong>{{ session.member?.name || session.Member?.Name || "待分配会员" }}</strong>
                <span>{{ queueWait(index) }}</span>
              </div>
              <p>{{ session.member?.phone || session.Member?.Phone || "--" }} · {{ sessionStatus(session) }}</p>
              <small>{{ session.session?.sessionNo || session.Session?.SessionNo }}</small>
            </div>
            <em v-if="consultantChatUnread[session.session?.id || session.Session?.Id]">
              {{ consultantChatUnread[session.session?.id || session.Session?.Id] }}
            </em>
          </article>
        </div>
        <div v-else class="empty-box queue-empty">暂无在线接诊会话</div>
      </aside>

      <section class="wechat-chat-panel">
        <div class="wechat-chat-head">
          <div>
            <h3>{{ activeMemberName }}</h3>
            <p>{{ activeSessionId ? `${activeSessionNo} · ${sessionStatus(activeSession || {})}` : "请选择左侧会话开始沟通" }}</p>
          </div>
          <div class="video-actions">
            <button class="dark end-session-button" :disabled="!activeSessionId" @click="endSession">结束客服</button>
            <span class="recording-pill"><span class="dot"></span>实时在线</span>
          </div>
        </div>

        <div v-if="!activeSessionId" class="wechat-chat-empty">
          <strong>选择一个会员会话</strong>
          <span>点击左侧列表后会自动接入并加载聊天记录。</span>
        </div>
        <div v-else class="wechat-chat-body">
          <div class="consultant-chat-window">
            <div v-if="consultantChatLoading" class="empty-box">正在加载聊天记录...</div>
            <div v-else-if="!consultantChatMessages.length" class="empty-box">会员还没有留言，接入后可以主动问候。</div>
            <div v-else class="consultant-chat-list">
              <template v-for="item in consultantChatTimelineItems" :key="item.key">
                <div v-if="item.type === 'time'" class="consultant-chat-time-line">{{ item.label }}</div>
                <article
                  v-else
                  class="consultant-chat-row"
                  :class="{ mine: item.message.senderRole === 'consultant' }"
                >
                  <div v-if="item.message.messageType === 'plan_card'" class="consultant-plan-card">
                    <div class="consultant-plan-card-head">
                      <span>方案通知</span>
                      <em :class="{ paid: consultantChatPlanStatusLabel(item.message) === '会员已支付' }">
                        {{ consultantChatPlanStatusLabel(item.message) }}
                      </em>
                    </div>
                    <strong>调理方案已发送给会员</strong>
                    <p v-if="consultantChatPlanRecord(item.message)?.planItems?.length">
                      共 {{ consultantChatPlanRecord(item.message).planItems.length }} 项，
                      {{ consultantChatPlanRecord(item.message).days || "--" }} 天，
                      合计 {{ consultantChatPlanMoney(item.message) }}
                    </p>
                    <p v-else>会员端会收到可点击查看和支付的方案卡片。</p>
                  </div>
                  <div v-else class="consultant-chat-bubble">
                    <p v-if="item.message.messageType === 'text'">{{ item.message.textContent }}</p>
                    <template v-else>
                      <div
                        v-for="attachment in item.message.attachments"
                        :key="attachment.id || attachment.storageUrl"
                        class="consultant-chat-attachment"
                      >
                        <img v-if="item.message.messageType === 'image'" :src="attachment.url" alt="客服图片" />
                        <video v-else-if="item.message.messageType === 'video'" :src="attachment.url" controls playsinline />
                        <audio v-else :src="attachment.url" controls />
                      </div>
                    </template>
                  </div>
                </article>
              </template>
            </div>
          </div>

          <div class="consultant-chat-composer">
            <textarea
              v-model="activeConsultantChatText"
              class="consultant-chat-input"
              rows="3"
              placeholder="输入回复内容，可按 Enter 发送"
              @keydown.enter.exact.prevent="sendConsultantChatText"
            ></textarea>
            <div class="consultant-chat-actions">
              <input ref="consultantChatFileInput" type="file" class="hidden-file-input" accept="image/*,video/*,audio/*" multiple @change="onConsultantChatFilesSelected" />
              <button class="ghost" type="button" @click="consultantChatFileInput?.click()">上传图片/视频</button>
              <button class="dark" type="button" :disabled="consultantChatBusy" @click="sendConsultantChatText">发送回复</button>
            </div>
          </div>
        </div>
      </section>
    </section>

    <section v-else class="overview-grid">
      <section class="queue-panel">
        <div class="section-head">
          <div>
            <h3>{{ moduleTitle }}队列</h3>
            <p>{{ isOnlineChatModule ? "在线咨询会员" : "待接入视频会员" }}</p>
          </div>
          <span class="badge accent">当前显示 {{ visibleQueue.length }} 人</span>
        </div>

        <div v-if="visibleQueue.length" class="queue-grid">
          <article
            v-for="(session, index) in visibleQueue"
            :key="session.session?.id || session.Session?.Id"
            :class="['queue-item', { active: (session.session?.id || session.Session?.Id) === activeSessionId }]"
            @click="openSession(session)"
          >
            <div class="queue-head">
              <strong>{{ session.session?.sessionNo || session.Session?.SessionNo }}</strong>
              <span class="mini-tag">{{ queueLevel(session, index) }}</span>
            </div>
            <div class="queue-name">{{ session.member?.name || session.Member?.Name || "待分配会员" }}</div>
            <div class="queue-meta">{{ session.member?.age || session.Member?.Age || "--" }} 岁 · {{ session.member?.phone || session.Member?.Phone || "--" }}</div>
            <div class="queue-meta">等待时长 {{ queueWait(index) }} · {{ serviceModeLabel(session) }} · 状态 {{ sessionStatus(session) }}</div>
            <div v-if="isOnlineChatModule && consultantChatUnread[session.session?.id || session.Session?.Id]" class="queue-unread">
              {{ consultantChatUnread[session.session?.id || session.Session?.Id] }} 条新消息
            </div>
            <div class="queue-actions">
              <button class="ghost" @click.stop="openSession(session)">查看详情</button>
              <button class="dark" @click.stop="accept(session.session?.id || session.Session?.Id)">{{ queueActionLabel(session) }}</button>
            </div>
          </article>
        </div>
        <div v-else class="empty-box queue-empty">暂无数据</div>
      </section>

      <aside class="reminder-panel">
        <div class="section-head">
          <div>
            <h3>调理历史记录</h3>
            <p>{{ activeMemberName }} 的历次病症记录</p>
          </div>
        </div>

        <div v-if="memberHistoryLoading" class="empty-box queue-empty">正在加载历史记录...</div>
        <div v-else-if="memberHistoryRecords.length" class="history-list">
          <article v-for="record in memberHistoryRecords" :key="record.id" class="history-item">
            <div class="history-top">
              <strong>{{ formatHistoryDate(record.queuedAt) }}</strong>
              <span class="mini-tag">{{ record.paymentStatus === "paid" ? "已支付" : "已留档" }}</span>
            </div>
            <div v-for="group in record.symptomGroups" :key="group.id" class="history-group">
              <div class="history-group-title">{{ group.title }}</div>
              <div v-if="group.symptoms.length" class="history-tags">
                <span v-for="symptom in group.symptoms" :key="`${group.id}-${symptom}`" class="history-tag">{{ symptom }}</span>
              </div>
            </div>
            <div v-if="record.supplement" class="history-note">{{ record.supplement }}</div>
          </article>
        </div>
        <div v-else class="empty-box queue-empty">暂无数据</div>
      </aside>
    </section>

    <section v-if="!isOnlineChatModule" class="workspace">
      <div class="workspace-main">
        <section v-if="activeServiceMode === 'online_chat'" class="video-card chat-workbench-card">
          <div class="section-head">
            <div>
              <h3>在线客服工作台</h3>
              <p>支持文字、图片、小视频和语音消息，聊天记录实时留存。</p>
            </div>
            <div class="video-actions">
              <button class="dark end-session-button" :disabled="!activeSessionId" @click="endSession">结束客服</button>
              <span class="recording-pill"><span class="dot"></span>实时在线</span>
            </div>
          </div>

          <div class="consultant-chat-layout">
            <div class="consultant-chat-window">
              <div v-if="consultantChatLoading" class="empty-box">正在加载聊天记录...</div>
              <div v-else-if="!consultantChatMessages.length" class="empty-box">会员还没有留言，接入后可以主动问候。</div>
              <div v-else class="consultant-chat-list">
                <template v-for="item in consultantChatTimelineItems" :key="item.key">
                  <div v-if="item.type === 'time'" class="consultant-chat-time-line">{{ item.label }}</div>
                  <article
                    v-else
                    class="consultant-chat-row"
                    :class="{ mine: item.message.senderRole === 'consultant' }"
                  >
                    <div v-if="item.message.messageType === 'plan_card'" class="consultant-plan-card">
                      <div class="consultant-plan-card-head">
                        <span>方案通知</span>
                        <em :class="{ paid: consultantChatPlanStatusLabel(item.message) === '会员已支付' }">
                          {{ consultantChatPlanStatusLabel(item.message) }}
                        </em>
                      </div>
                      <strong>调理方案已发送给会员</strong>
                      <p v-if="consultantChatPlanRecord(item.message)?.planItems?.length">
                        共 {{ consultantChatPlanRecord(item.message).planItems.length }} 项，
                        {{ consultantChatPlanRecord(item.message).days || "--" }} 天，
                        合计 {{ consultantChatPlanMoney(item.message) }}
                      </p>
                      <p v-else>会员端会收到可点击查看和支付的方案卡片。</p>
                    </div>
                    <div v-else class="consultant-chat-bubble">
                      <p v-if="item.message.messageType === 'text'">{{ item.message.textContent }}</p>
                      <template v-else>
                        <div
                          v-for="attachment in item.message.attachments"
                          :key="attachment.id || attachment.storageUrl"
                          class="consultant-chat-attachment"
                        >
                          <img v-if="item.message.messageType === 'image'" :src="attachment.url" alt="客服图片" />
                          <video v-else-if="item.message.messageType === 'video'" :src="attachment.url" controls playsinline />
                          <audio v-else :src="attachment.url" controls />
                        </div>
                      </template>
                    </div>
                  </article>
                </template>
              </div>
            </div>

            <div class="consultant-chat-composer">
              <textarea
                v-model="activeConsultantChatText"
                class="consultant-chat-input"
                rows="3"
                placeholder="输入回复内容，可按 Enter 发送"
                @keydown.enter.exact.prevent="sendConsultantChatText"
              ></textarea>
              <div class="consultant-chat-actions">
                <input ref="consultantChatFileInput" type="file" class="hidden-file-input" accept="image/*,video/*,audio/*" multiple @change="onConsultantChatFilesSelected" />
                <button class="ghost" type="button" @click="consultantChatFileInput?.click()">上传图片/视频</button>
                <button class="dark" type="button" :disabled="consultantChatBusy" @click="sendConsultantChatText">发送回复</button>
              </div>
            </div>
          </div>
        </section>

        <section v-else class="video-card">
          <div class="section-head">
            <div>
              <h3>视频接诊区</h3>
              <p>支持全程录制、实时截图、留档回看</p>
            </div>
            <div class="video-actions">
              <button class="dark end-session-button" :disabled="!activeSessionId" @click="endSession">结束接诊</button>
              <span class="recording-pill"><span class="dot"></span>{{ consultantCallStatusLabel() }}</span>
              <button class="ghost" :disabled="!consultantLocalAudioStream" @click="toggleConsultantMute">
                {{ consultantMuted ? "取消静音" : "静音" }}
              </button>
              <button
                class="ghost"
                :disabled="uploadingImage || activeServiceMode !== 'live_video' || !consultantRemoteMediaStream"
                @click="captureVideoScreenshot"
              >
                {{ uploadingImage ? "截屏上传中..." : "视频截屏" }}
              </button>
              <button class="dark">结束问诊</button>
            </div>
          </div>

          <div class="video-grid">
            <div class="video-main-column">
              <div class="video-stage">
                <div class="video-badge">{{ stageTitle() }}</div>
                <video
                  v-if="activeServiceMode === 'live_video'"
                  ref="consultantRemoteVideoRef"
                  class="consultant-remote-video"
                  autoplay
                  playsinline
                ></video>
                <div v-if="activeServiceMode !== 'live_video' || !consultantRemoteMediaStream" class="face-ring"></div>
                <div class="video-member-card">
                  <div class="member-title">{{ activeMemberName }} / {{ activeMemberAge }} 岁</div>
                  <div class="member-desc">主诉：{{ stageDescription() }}</div>
                </div>
              </div>
            </div>

            <div class="thumb-panel">
              <div class="thumb-head">
                <strong>截图留档</strong>
                <span>{{ activeServiceMode === "uploaded_media" ? "会员上传资料已同步" : "自动云端保存" }}</span>
              </div>
              <div class="thumb-grid">
                <article v-for="(asset, index) in activeMediaAssets" :key="asset.id || asset.Id || index" class="thumb-item">
                  <img v-if="assetKind(asset) === 'image'" class="thumb-image real-thumb" :src="mediaAssetUrl(asset)" :alt="mediaAssetLabel(asset, index)" />
                  <video
                    v-else-if="assetKind(asset) === 'video'"
                    class="thumb-image real-thumb"
                    :src="mediaAssetUrl(asset)"
                    controls
                    playsinline
                    preload="metadata"
                  ></video>
                  <audio v-else class="thumb-audio" :src="mediaAssetUrl(asset)" controls preload="metadata"></audio>
                  <div class="thumb-label">{{ mediaAssetLabel(asset, index) }}</div>
                </article>
                <div v-if="!activeMediaAssets.length" class="empty-box thumb-empty">暂无资料</div>
              </div>
            </div>
          </div>
        </section>

        <section class="symptom-log-card">
          <div class="section-head">
            <div>
              <h3>已提交症状</h3>
              <p>支持多次提交，同一会员可累计多组症状类型</p>
            </div>
          </div>

          <div class="symptom-log-panel">
            <div v-if="activeSymptomSubmissions.length" class="symptom-log-list">
              <article v-for="item in activeSymptomSubmissions" :key="item.id" class="symptom-log-item">
                <div class="symptom-log-top">
                  <div>
                    <div class="symptom-log-title">{{ item.primaryName }} / {{ item.secondaryName }}</div>
                    <div class="symptom-log-time">提交时间：{{ item.submittedAt }}</div>
                  </div>
                  <button class="ghost icon danger symptom-delete" @click="removeSymptomRecord(item.id)">×</button>
                </div>

                <div class="symptom-tag-list">
                  <span v-for="symptom in item.symptoms" :key="`${item.id}-${symptom}`" class="symptom-tag">
                    {{ symptom }}
                  </span>
                </div>
              </article>
            </div>

            <div v-else class="empty-box">还没有加入症状记录，先在右侧选择附加症状并加入列表。</div>
          </div>

          <div class="symptom-entry-form">
            <div class="section-label">综合补充</div>
            <textarea
              v-model="diagnosisForm.otherIssues"
              placeholder="例如：长期熬夜、工作压力较大、饮食偏辛辣，作为这个会员当前整体情况的综合补充"
            ></textarea>
            <button class="submit wide symptom-submit" @click="saveSubmittedSymptoms">提交症状与补充</button>
          </div>
        </section>
      </div>

      <aside class="diagnosis-card">
        <div class="section-head">
          <div>
            <h3>辨证录入</h3>
            <p>结构化录入附加症状与症候判断</p>
          </div>
          <span class="badge cyan">自动生成推荐</span>
        </div>

        <div class="diagnosis-section">
          <div class="section-label">调理大类</div>
          <div class="type-grid">
            <button
              v-for="item in typeCards"
              :key="item.id"
              type="button"
              :class="['type-pill', { active: item.id === diagnosisForm.primaryCategoryId }]"
              @click="diagnosisForm.primaryCategoryId = item.id; markDiagnosisDirty()"
            >
              {{ item.name }}
            </button>
          </div>
        </div>

        <div class="diagnosis-section">
          <div class="section-label">二级症候</div>
          <div class="check-list">
            <label v-for="item in selectedTypeCard?.children || []" :key="item.id" class="check-item">
              <input v-model="diagnosisForm.secondaryCategoryId" type="radio" :value="item.id" @change="markDiagnosisDirty()" />
              <span>{{ item.name }}</span>
            </label>
          </div>
        </div>

        <div v-if="selectedTongueReminder.imageUrl || selectedTongueReminder.description" class="diagnosis-section tongue-reminder-card">
          <div class="section-label section-row">
            <span>舌象提醒</span>
            <span class="section-tip">仅作顾问辨证参考</span>
          </div>

          <div :class="['tongue-reminder-content', { textOnly: !selectedTongueReminder.imageUrl }]">
            <img v-if="selectedTongueReminder.imageUrl" :src="selectedTongueReminder.imageUrl" alt="舌象参考照片" />
            <p v-if="selectedTongueReminder.description">{{ selectedTongueReminder.description }}</p>
            <p v-else>请结合会员当前舌象与视频/图视资料综合判断。</p>
          </div>
        </div>

        <div class="diagnosis-section">
          <div class="section-label section-row">
            <span>常见症状</span>
            <span class="section-tip">随二级症候联动，仅作参考</span>
          </div>

          <div class="common-symptom-chip-grid">
            <span v-for="symptom in linkedCommonSymptoms" :key="symptom" class="common-symptom-chip">
              {{ symptom }}
            </span>
            <div v-if="!linkedCommonSymptoms.length" class="empty-inline">暂无常见症状</div>
          </div>
        </div>

        <div class="diagnosis-section">
          <div class="section-label section-row">
            <span>附加症状</span>
            <span class="section-tip">随二级症候联动，可多选</span>
          </div>

          <div class="symptom-chip-grid">
            <button
              v-for="symptom in linkedExtraSymptoms"
              :key="symptom"
              type="button"
              :class="['symptom-chip', { active: selectedExtraSymptoms.includes(symptom) }]"
              @click="toggleExtraSymptom(symptom)"
            >
              {{ symptom }}
            </button>
            <div v-if="!linkedExtraSymptoms.length" class="empty-inline">暂无附加症状</div>
          </div>

          <button class="submit wide symptom-submit symptom-submit-inline" @click="appendSymptomRecord">加入症状列表</button>
        </div>
      </aside>
    </section>

    <section class="plan-board">
      <div class="board-head">
        <div>
          <h3>商品检索与方案报价</h3>
          <p>养生茶饮按天计费，开几天就在日价基础上累加；滋补与药膳美食继续按件计费。</p>
        </div>
        <div class="board-search">
          <input v-model="planForm.query" placeholder="搜索产品名、产品编号、SKU、功效标签" />
          <select v-model="planForm.line">
            <option value="">全部产品线</option>
            <option value="药膳茶饮">药膳茶饮</option>
            <option value="药膳滋补">药膳滋补</option>
            <option value="药膳美食">药膳美食</option>
          </select>
          <button @click="searchCatalogProducts">搜索商品</button>
        </div>
      </div>

      <div class="pricing-banner">
        <div class="pricing-rule">
          <span class="rule-chip">茶饮按天</span>
          <strong>¥{{ teaDailyTotal.toFixed(2) }}/天</strong>
          <span>统一 {{ planDays }} 天</span>
        </div>
        <div class="pricing-rule muted-rule">
          <span class="rule-chip soft-chip">其他商品</span>
          <strong>¥{{ packagedTotal.toFixed(2) }}</strong>
          <span>按件计费</span>
        </div>
      </div>

      <div class="board-grid">
        <div class="board-products">
          <section v-if="catalogSearchPerformed" class="product-group product-group-search">
            <div class="product-group-head">
              <strong>搜索商品</strong>
              <span>{{ searchedProducts.length }} 项</span>
            </div>
            <div v-if="!searchedProducts.length" class="empty-box recommendation-empty">未找到符合条件的商品</div>
            <article v-for="product in searchedProducts" :key="`search-${product.id || product.Id}`" class="product-card">
              <div class="product-main">
                <div class="product-copy">
                  <div class="product-top">
                    <strong>{{ product.name || product.Name }}</strong>
                    <span class="product-match" :class="{ addon: isAddonProduct(product) }">{{ productMatch(product) }}</span>
                  </div>
                  <div class="product-sub">
                    编号 {{ product.productNumber || product.ProductNumber || "--" }} · {{ product.line || product.Line }}
                    <span v-if="isAddonProduct(product)"> · 附品</span>
                  </div>
                  <div class="product-fit">
                    <template v-if="isAddonProduct(product) && (product.extraSymptomNames || product.ExtraSymptomNames || []).length">
                      适配附加症状：{{ (product.extraSymptomNames || product.ExtraSymptomNames || []).join("、") }}
                    </template>
                    <template v-else>
                      来自全库商品检索结果
                    </template>
                  </div>
                </div>
                <div class="product-actions">
                  <span class="price">{{ productPriceLabel(product) }}</span>
                  <button class="ghost" @click="addProduct(product)">{{ isTeaProduct(product) ? "加入日方" : "加入方案" }}</button>
                </div>
              </div>
            </article>
          </section>

          <section class="product-group product-group-recommended">
            <div class="product-group-head">
              <strong>匹配商品</strong>
              <span>{{ visibleRecommendedProducts.length }} 项</span>
            </div>
            <div v-if="!visibleRecommendedProducts.length" class="empty-box recommendation-empty">{{ recommendationEmptyMessage }}</div>
            <article v-for="product in visibleRecommendedProducts" :key="`matched-${product.id || product.Id}`" class="product-card">
              <div class="product-main">
                <div class="product-copy">
                  <div class="product-top">
                    <strong>{{ product.name || product.Name }}</strong>
                    <span class="product-match" :class="{ addon: isAddonProduct(product) }">{{ productMatch(product) }}</span>
                  </div>
                  <div class="product-sub">
                    编号 {{ product.productNumber || product.ProductNumber || "--" }} · {{ product.line || product.Line }}
                    <span v-if="isAddonProduct(product)"> · 附品</span>
                  </div>
                  <div class="product-fit">
                    <template v-if="isAddonProduct(product) && (product.extraSymptomNames || product.ExtraSymptomNames || []).length">
                      适配附加症状：{{ (product.extraSymptomNames || product.ExtraSymptomNames || []).join("、") }}
                    </template>
                    <template v-else>
                      适配当前已提交的调理大类与二级症候
                    </template>
                  </div>
                </div>
                <div class="product-actions">
                  <span class="price">{{ productPriceLabel(product) }}</span>
                  <button class="ghost" @click="addProduct(product)">{{ isTeaProduct(product) ? "加入日方" : "加入方案" }}</button>
                </div>
              </div>
            </article>
          </section>
        </div>

        <div class="summary-panel">
          <div class="summary-head">
            <strong>方案汇总</strong>
            <span>{{ selected.length }} 项</span>
          </div>

          <div class="days-card">
            <label>
              统一调理天数
              <input v-model="planForm.days" type="number" min="1" />
            </label>
            <div class="days-hint">每款茶饮默认继承这里的天数，也可以在下方单独调整。</div>
          </div>

          <div class="selected-list">
            <article v-for="item in selected" :key="item.productId" class="selected-row">
              <div>
                <div class="selected-name">{{ item.name }}</div>
                <div class="selected-sub">
                  {{ item.line }}
                  <span v-if="isAddonProduct(item)"> · 附品</span>
                  <span v-if="isTeaProduct(item)"> · 按天计费</span>
                  <span v-else> · 按件计费</span>
                </div>
              </div>

              <div class="selected-controls">
                <span class="selected-price">
                  {{ isTeaProduct(item) ? `¥${Number(item.price).toFixed(2)}/天` : `¥${Number(item.price).toFixed(2)}` }}
                </span>
                <div v-if="!isTeaProduct(item)" class="control-buttons">
                  <button class="ghost icon" @click="changeQuantity(item.productId, -1)">-</button>
                  <span>{{ item.quantity }}</span>
                  <button class="ghost icon" @click="changeQuantity(item.productId, 1)">+</button>
                </div>
                <div v-else class="tea-days-editor">
                  <span class="daily-tag">单独天数</span>
                  <input
                    :value="item.days || planDays"
                    type="number"
                    min="1"
                    @input="setTeaItemDays(item, $event.target.value)"
                  />
                </div>
                <button class="ghost icon danger" @click="removeProduct(item.productId)">×</button>
              </div>

              <div class="selected-total">
                <span v-if="isTeaProduct(item)">日价 × {{ item.days || planDays }} 天</span>
                <span v-else>按件合计</span>
                <strong>¥{{ itemSubtotal(item).toFixed(2) }}</strong>
              </div>
            </article>

            <div v-if="!selected.length" class="empty-box">尚未加入推荐商品。</div>
          </div>

          <div class="summary-form">
            <label>
              注意事项
              <input v-model="planForm.precautions" placeholder="例如：避免辛辣、规律作息、多饮温水" />
            </label>
          </div>

          <div class="pricing-focus">
            <div class="pricing-focus-card payable">
              <span class="pricing-focus-label">应支付价格</span>
              <strong>¥{{ selectedTotal.toFixed(2) }}</strong>
              <small>按产品组合自动计算</small>
            </div>
            <div class="pricing-focus-card actual">
              <span class="pricing-focus-label">实际支付价格</span>
              <strong>¥{{ actualSelectedTotal.toFixed(2) }}</strong>
              <small>提交方案后会员端看到的支付金额</small>
            </div>
            <div class="pricing-focus-card adjustment" :class="{ changed: hasAdjustedTotal }">
              <span class="pricing-focus-label">调价差额</span>
              <strong>{{ totalAdjustmentAmount >= 0 ? "+" : "" }}¥{{ totalAdjustmentAmount.toFixed(2) }}</strong>
              <small>{{ hasAdjustedTotal ? "已记录本次顾问调价" : "未调价，默认与应支付一致" }}</small>
            </div>
          </div>

          <div class="summary-form price-adjust-form">
            <label>
              修改实际支付价格
              <input
                v-model="manualActualTotal"
                type="number"
                min="0.01"
                step="0.01"
                :placeholder="selectedTotal.toFixed(2)"
              />
            </label>
            <span class="days-hint">留空默认等于应支付价格；顾问手工修改后，系统会同时记录应支付价格与实际支付价格。</span>
          </div>

          <div class="summary-totals summary-stack">
            <div><span>茶饮日价</span><strong>¥{{ teaDailyTotal.toFixed(2) }}/天</strong></div>
            <div><span>茶饮合计</span><strong>¥{{ teaPlanTotal.toFixed(2) }}</strong></div>
            <div><span>其他商品</span><strong>¥{{ packagedTotal.toFixed(2) }}</strong></div>
          </div>

          <button class="submit wide" @click="submitPlan">生成并提交食疗方案</button>
        </div>
      </div>
    </section>
    </template>
    </template>

    <section v-else class="diary-follow-panel">
      <div class="section-head">
        <div>
          <h3>调理日记 / 随访动态</h3>
          <p>只展示你接诊过的会员动态，可按会员、会话或未回复筛选。</p>
        </div>
        <span class="badge accent">{{ diaryData.pagination.totalCount || 0 }} 条动态</span>
      </div>

      <div class="diary-filter-row">
        <input v-model="diaryFilters.query" placeholder="搜索会员姓名、手机号、会话号或动态内容" @keyup.enter="refreshDiary(1)" />
        <label class="diary-check">
          <input v-model="diaryFilters.unrepliedOnly" type="checkbox" @change="refreshDiary(1)" />
          只看未回复
        </label>
        <button class="dark" @click="refreshDiary(1)">筛选</button>
      </div>

      <div v-if="diaryLoading" class="empty-box queue-empty">正在加载随访动态...</div>
      <div v-else-if="diaryData.items.length" class="consultant-diary-list">
        <article v-for="post in diaryData.items" :key="post.id || post.Id" class="consultant-diary-card">
          <div class="diary-card-head">
            <div>
              <strong>{{ post.member?.name || post.Member?.Name || "会员" }}</strong>
              <span>{{ post.member?.phone || post.Member?.Phone || "--" }} · {{ formatDiarySessionLabel(post.session || post.Session || {}) }}</span>
            </div>
            <span class="mini-tag" :class="{ warning: !(post.consultantReplied || post.ConsultantReplied) }">
              {{ post.consultantReplied || post.ConsultantReplied ? "已回复" : "待回复" }}
            </span>
          </div>

          <p v-if="post.contentText || post.ContentText" class="diary-card-text">{{ post.contentText || post.ContentText }}</p>

          <div v-if="(post.attachments || post.Attachments || []).length" class="consultant-diary-media">
            <div v-for="attachment in (post.attachments || post.Attachments || [])" :key="attachment.id || attachment.Id" class="consultant-diary-attachment">
              <img v-if="(attachment.type || attachment.Type) === 'image'" :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)" alt="调理日记图片" />
              <video v-else-if="(attachment.type || attachment.Type) === 'video'" :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)" controls playsinline></video>
              <audio v-else :src="mediaUrl(attachment.storageUrl || attachment.StorageUrl)" controls></audio>
            </div>
          </div>

          <div class="diary-comment-list">
            <div v-for="comment in (post.comments || post.Comments || [])" :key="comment.id || comment.Id" class="diary-comment-item" :class="comment.authorRole || comment.AuthorRole">
              <span>{{ comment.authorName || comment.AuthorName || comment.authorRoleLabel || comment.AuthorRoleLabel }}</span>
              <p>{{ comment.contentText || comment.ContentText }}</p>
            </div>
          </div>

          <div class="diary-reply-box">
            <textarea v-model="diaryReplyDrafts[post.id || post.Id]" placeholder="给会员回复随访建议..."></textarea>
            <button class="submit" @click="submitDiaryReply(post.id || post.Id)">发送回复</button>
          </div>
        </article>
      </div>
      <div v-else class="empty-box queue-empty">暂无随访动态</div>
    </section>
  </div>

  <div v-if="completionDialog.visible" class="completion-dialog-backdrop">
    <div class="completion-dialog-card" :class="{ error: completionDialog.tone === 'error' }">
      <div class="completion-dialog-badge" :class="{ error: completionDialog.tone === 'error' }">{{ completionDialog.title }}</div>
      <h3>{{ completionDialog.message }}</h3>
      <p>{{ completionDialog.description }}</p>
      <button class="submit wide" @click="closeCompletionDialog">我知道了</button>
    </div>
  </div>
</template>

<style scoped>
.operator-shell {
  display: grid;
  gap: 22px;
}

.operator-hero,
.module-hero,
.disabled-module-panel,
.queue-panel,
.reminder-panel,
.video-card,
.symptom-log-card,
.diagnosis-card,
.plan-board,
.diary-follow-panel,
.feedback-banner {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 20px 42px rgba(15, 23, 42, 0.08);
}

.operator-hero {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 24px;
  padding: 18px 24px;
}

.brand-block {
  display: flex;
  align-items: center;
  gap: 14px;
}

.brand-mark {
  display: grid;
  place-items: center;
  width: 46px;
  height: 46px;
  border-radius: 18px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 20px;
  font-weight: 900;
  box-shadow: 0 14px 24px rgba(16, 185, 129, 0.3);
}

.brand-title {
  font-size: 20px;
  font-weight: 800;
  color: #0f172a;
}

.brand-subtitle {
  margin-top: 4px;
  font-size: 12px;
  color: #64748b;
}

.hero-actions {
  display: grid;
  gap: 10px;
}

.login-strip,
.hero-badges,
.section-head,
.queue-head,
.queue-actions,
.video-actions,
.board-head,
.board-search,
.product-top,
.product-bottom,
.selected-controls,
.control-buttons,
.summary-head,
.summary-totals,
.pricing-banner,
.pricing-rule,
.section-row,
.thumb-head,
.symptom-log-top {
  display: flex;
  align-items: center;
  gap: 10px;
}

.video-actions > .dark:not(.end-session-button) {
  display: none;
}

.login-strip input,
.board-search input,
.board-search select,
.summary-form input,
.summary-panel input,
.symptom-entry-form textarea,
.tea-days-editor input {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 11px 13px;
  background: #f8fafc;
  color: #0f172a;
}

.symptom-entry-form textarea {
  min-height: 110px;
  resize: vertical;
}

.tea-days-editor input {
  width: 82px;
  padding: 8px 10px;
  border-radius: 12px;
}

button {
  border: none;
  border-radius: 16px;
  padding: 11px 16px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-weight: 700;
  cursor: pointer;
}

button:disabled {
  opacity: 0.6;
  cursor: not-allowed;
}

button.ghost {
  background: #ffffff;
  color: #0f172a;
  border: 1px solid rgba(148, 163, 184, 0.2);
}

button.dark {
  background: #0f172a;
  color: #ffffff;
}

button.submit,
button.wide {
  width: 100%;
}

button.icon {
  width: 38px;
  min-width: 38px;
  padding: 0;
  justify-content: center;
}

.danger {
  color: #dc2626;
}

.badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 8px 12px;
  border-radius: 999px;
  font-size: 12px;
  font-weight: 700;
}

.badge.soft {
  background: #eff6ff;
  color: #1d4ed8;
}

.badge.accent {
  background: #ecfeff;
  color: #0f766e;
}

.badge.cyan {
  background: #ecfeff;
  color: #0f766e;
}

.feedback-banner {
  padding: 14px 18px;
  font-weight: 700;
  color: #0f766e;
}

.module-hero {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  padding: 20px 24px;
}

.module-hero h2 {
  margin: 6px 0;
  color: #0f172a;
  font-size: 28px;
}

.hero-kicker {
  color: #0f766e;
  font-size: 13px;
  font-weight: 900;
}

.module-hero p {
  margin: 0;
  color: #64748b;
}

.disabled-module-panel {
  padding: 24px;
}

.disabled-module-panel .empty-box {
  text-align: center;
}

.disabled-module-panel h3 {
  margin: 0 0 8px;
  color: #0f172a;
}

.disabled-module-panel p {
  margin: 0;
  color: #64748b;
}

.consultant-work-tabs {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  width: fit-content;
  padding: 8px;
  border-radius: 999px;
  background: rgba(255, 255, 255, 0.86);
  border: 1px solid rgba(148, 163, 184, 0.18);
  box-shadow: 0 14px 28px rgba(15, 23, 42, 0.08);
}

.consultant-work-tabs button {
  border: none;
  border-radius: 999px;
  padding: 12px 18px;
  color: #64748b;
  background: transparent;
  font-weight: 800;
  cursor: pointer;
}

.consultant-work-tabs button.active {
  color: #fff;
  background: linear-gradient(135deg, #0f766e, #14b8a6);
  box-shadow: 0 10px 20px rgba(20, 184, 166, 0.22);
}

.diary-follow-panel {
  padding: 24px;
  display: grid;
  gap: 18px;
}

.diary-filter-row {
  display: grid;
  grid-template-columns: minmax(260px, 1fr) auto auto;
  gap: 12px;
  align-items: center;
}

.diary-check {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  color: #475569;
  font-weight: 800;
}

.consultant-diary-list {
  display: grid;
  gap: 16px;
}

.consultant-diary-card {
  padding: 20px;
  border-radius: 24px;
  border: 1px solid rgba(148, 163, 184, 0.18);
  background:
    radial-gradient(circle at top right, rgba(204, 251, 241, 0.46), transparent 34%),
    #fff;
  display: grid;
  gap: 16px;
}

.diary-card-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
}

.diary-card-head div {
  display: grid;
  gap: 6px;
}

.diary-card-head strong {
  color: #0f172a;
  font-size: 20px;
  font-weight: 900;
}

.diary-card-head span,
.diary-comment-item span {
  color: #64748b;
  font-size: 14px;
  font-weight: 700;
}

.mini-tag.warning {
  background: #fff7ed;
  color: #c2410c;
}

.diary-card-text {
  margin: 0;
  color: #334155;
  line-height: 1.8;
  white-space: pre-wrap;
}

.consultant-diary-media {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 12px;
}

.consultant-diary-attachment {
  overflow: hidden;
  border-radius: 18px;
  background: #f8fafc;
}

.consultant-diary-attachment img,
.consultant-diary-attachment video {
  width: 100%;
  height: 150px;
  object-fit: cover;
  display: block;
}

.consultant-diary-attachment audio {
  width: 100%;
  padding: 12px;
}

.diary-comment-list {
  display: grid;
  gap: 10px;
}

.diary-comment-item {
  padding: 12px 14px;
  border-radius: 16px;
  background: #f8fafc;
}

.diary-comment-item.consultant {
  background: #ecfdf5;
}

.diary-comment-item p {
  margin: 4px 0 0;
  color: #0f172a;
  line-height: 1.6;
}

.diary-reply-box {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 132px;
  gap: 12px;
}

.diary-reply-box textarea {
  min-height: 84px;
  resize: vertical;
}

.completion-dialog-backdrop {
  position: fixed;
  inset: 0;
  display: grid;
  place-items: center;
  padding: 24px;
  background: rgba(15, 23, 42, 0.28);
  backdrop-filter: blur(10px);
  z-index: 70;
}

.completion-dialog-card {
  width: min(100%, 420px);
  display: grid;
  gap: 14px;
  padding: 26px 24px 24px;
  border-radius: 28px;
  background: linear-gradient(180deg, rgba(255, 255, 255, 0.98), rgba(243, 248, 251, 0.98));
  border: 1px solid rgba(148, 163, 184, 0.18);
  box-shadow: 0 28px 56px rgba(15, 23, 42, 0.2);
  text-align: center;
}

.completion-dialog-card.error {
  background: linear-gradient(180deg, rgba(255, 250, 250, 0.98), rgba(255, 241, 242, 0.98));
  border-color: rgba(248, 113, 113, 0.24);
}

.completion-dialog-badge {
  justify-self: center;
  padding: 7px 14px;
  border-radius: 999px;
  background: rgba(16, 185, 129, 0.12);
  color: #0f766e;
  font-size: 13px;
  font-weight: 800;
}

.completion-dialog-badge.error {
  background: rgba(220, 38, 38, 0.12);
  color: #b91c1c;
}

.completion-dialog-card h3 {
  margin: 0;
  color: #0f172a;
  font-size: 26px;
  line-height: 1.35;
}

.completion-dialog-card p {
  margin: 0;
  color: #64748b;
  font-size: 14px;
  line-height: 1.75;
}


.overview-grid {
  display: grid;
  grid-template-columns: minmax(0, 2.5fr) minmax(340px, 0.9fr);
  gap: 22px;
}

.wechat-chat-shell {
  display: grid;
  grid-template-columns: 340px minmax(0, 1fr);
  min-height: 720px;
  border-radius: 28px;
  overflow: hidden;
  background: #ffffff;
  border: 1px solid rgba(148, 163, 184, 0.18);
  box-shadow: 0 20px 42px rgba(15, 23, 42, 0.08);
}

.wechat-session-list {
  display: grid;
  grid-template-rows: auto 1fr;
  min-width: 0;
  background: #f7f8fa;
  border-right: 1px solid #e2e8f0;
}

.wechat-session-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
  padding: 20px 18px 16px;
  border-bottom: 1px solid #e2e8f0;
}

.wechat-session-head h3,
.wechat-chat-head h3 {
  margin: 0;
  color: #0f172a;
  font-size: 22px;
}

.wechat-session-head p,
.wechat-chat-head p {
  margin: 6px 0 0;
  color: #64748b;
  font-size: 14px;
}

.wechat-session-scroll {
  overflow-y: auto;
  min-height: 0;
}

.wechat-session-item {
  position: relative;
  display: grid;
  grid-template-columns: 48px minmax(0, 1fr) auto;
  gap: 12px;
  align-items: center;
  padding: 14px 16px;
  cursor: pointer;
  border-bottom: 1px solid rgba(226, 232, 240, 0.78);
  transition: background 0.16s ease;
}

.wechat-session-item:hover,
.wechat-session-item.active {
  background: #ffffff;
}

.wechat-avatar {
  display: grid;
  place-items: center;
  width: 48px;
  height: 48px;
  border-radius: 14px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 18px;
  font-weight: 900;
}

.wechat-session-copy {
  min-width: 0;
}

.wechat-session-title {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}

.wechat-session-title strong {
  overflow: hidden;
  color: #0f172a;
  font-size: 16px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.wechat-session-title span,
.wechat-session-copy small {
  color: #94a3b8;
  font-size: 12px;
}

.wechat-session-copy p {
  overflow: hidden;
  margin: 5px 0 3px;
  color: #64748b;
  font-size: 13px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.wechat-session-item em {
  min-width: 22px;
  height: 22px;
  display: grid;
  place-items: center;
  padding: 0 6px;
  border-radius: 999px;
  background: #ef4444;
  color: #ffffff;
  font-size: 12px;
  font-style: normal;
  font-weight: 900;
}

.wechat-chat-panel {
  display: grid;
  grid-template-rows: auto 1fr;
  min-width: 0;
  min-height: 0;
  background: #f3f5f7;
}

.wechat-chat-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 18px 22px;
  background: #ffffff;
  border-bottom: 1px solid #e2e8f0;
}

.wechat-chat-empty {
  display: grid;
  place-items: center;
  align-content: center;
  gap: 8px;
  min-height: 0;
  color: #64748b;
}

.wechat-chat-empty strong {
  color: #0f172a;
  font-size: 22px;
}

.wechat-chat-body {
  display: grid;
  grid-template-rows: minmax(0, 1fr) auto;
  min-height: 0;
  padding: 18px;
  gap: 14px;
}

.queue-panel,
.reminder-panel,
.video-card,
.symptom-log-card,
.diagnosis-card,
.plan-board {
  padding: 22px;
}

.queue-panel,
.reminder-panel {
  height: 520px;
  display: grid;
  grid-template-rows: auto 1fr;
}

.section-head {
  justify-content: space-between;
  margin-bottom: 18px;
}

.section-head h3 {
  margin: 0;
  font-size: 28px;
  color: #0f172a;
}

.section-head p {
  margin: 6px 0 0;
  color: #64748b;
  font-size: 15px;
}

.queue-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 14px;
  align-content: start;
  overflow: auto;
}

.queue-item {
  padding: 18px;
  border-radius: 22px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
  cursor: pointer;
  transition: 0.2s ease;
}

.queue-item.active {
  border-color: #14b8a6;
  box-shadow: 0 12px 26px rgba(20, 184, 166, 0.12);
}

.queue-head {
  justify-content: space-between;
}

.mini-tag {
  padding: 6px 10px;
  border-radius: 999px;
  background: #f8fafc;
  color: #475569;
  font-size: 12px;
  font-weight: 700;
}

.queue-name {
  margin-top: 12px;
  font-size: 20px;
  font-weight: 800;
  color: #0f172a;
}

.queue-meta {
  margin-top: 6px;
  color: #64748b;
  font-size: 15px;
}

.queue-unread {
  display: inline-flex;
  margin-top: 8px;
  padding: 5px 9px;
  border-radius: 999px;
  background: #fee2e2;
  color: #b91c1c;
  font-size: 12px;
  font-weight: 900;
}

.queue-actions {
  margin-top: 14px;
}

.reminder-list {
  display: grid;
  gap: 14px;
}

.history-list {
  display: grid;
  gap: 14px;
  align-content: start;
  overflow: auto;
}

.queue-empty {
  height: 100%;
}

.history-item {
  display: grid;
  gap: 12px;
  padding: 16px;
  border-radius: 22px;
  border: 1px solid #e2e8f0;
  background: linear-gradient(180deg, #ffffff, #f8fbfc);
}

.history-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  color: #0f172a;
}

.history-top strong {
  font-size: 15px;
}

.history-group {
  display: grid;
  gap: 10px;
}

.history-group-title {
  color: #0f172a;
  font-size: 15px;
  font-weight: 800;
}

.history-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.history-tag {
  display: inline-flex;
  align-items: center;
  min-height: 34px;
  padding: 6px 12px;
  border-radius: 999px;
  background: #eef7f3;
  color: #0f766e;
  font-size: 13px;
  font-weight: 700;
}

.history-note {
  padding: 12px 14px;
  border-radius: 18px;
  background: #f8fafc;
  color: #475569;
  font-size: 14px;
  line-height: 1.6;
}

.reminder-row {
  display: flex;
  justify-content: space-between;
  gap: 10px;
  padding-bottom: 12px;
  border-bottom: 1px solid #e2e8f0;
  color: #475569;
  font-size: 15px;
}

.reminder-row strong {
  color: #0f172a;
  font-size: 16px;
}

.workspace {
  display: grid;
  grid-template-columns: minmax(0, 2.5fr) minmax(340px, 0.9fr);
  gap: 22px;
}

.workspace-main {
  display: grid;
  gap: 22px;
}

.video-grid {
  display: grid;
  grid-template-columns: 1.25fr 360px;
  gap: 18px;
}

.video-stage {
  position: relative;
  min-height: 430px;
  border-radius: 26px;
  overflow: hidden;
  background:
    radial-gradient(circle at top, rgba(16, 185, 129, 0.25), transparent 35%),
    linear-gradient(135deg, #0f172a, #1e293b, #111827);
}

.consultant-remote-video {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  object-fit: cover;
  background: #0f172a;
}

.video-badge {
  position: absolute;
  top: 18px;
  left: 18px;
  padding: 8px 12px;
  border-radius: 999px;
  background: rgba(0, 0, 0, 0.28);
  color: #ffffff;
  font-size: 13px;
}

.face-ring {
  position: absolute;
  inset: 50% auto auto 50%;
  width: 144px;
  height: 144px;
  transform: translate(-50%, -50%);
  border-radius: 999px;
  border: 10px solid rgba(255, 255, 255, 0.18);
  background: rgba(255, 255, 255, 0.08);
  box-shadow: 0 20px 46px rgba(0, 0, 0, 0.22);
}

.video-member-card {
  position: absolute;
  left: 18px;
  bottom: 18px;
  padding: 16px 18px;
  border-radius: 22px;
  background: rgba(0, 0, 0, 0.34);
  color: #ffffff;
  max-width: 70%;
}

.member-title {
  font-size: 18px;
  font-weight: 800;
}

.member-desc {
  margin-top: 6px;
  line-height: 1.7;
  color: #dbeafe;
}

.recording-pill {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 8px 12px;
  border-radius: 999px;
  background: #fef2f2;
  color: #dc2626;
  font-size: 13px;
  font-weight: 800;
}

.dot {
  width: 8px;
  height: 8px;
  border-radius: 999px;
  background: #ef4444;
}

.thumb-panel {
  padding: 16px;
  border-radius: 24px;
  border: 1px solid #e2e8f0;
  background: #f8fafc;
}

.thumb-head {
  justify-content: space-between;
  margin-bottom: 14px;
}

.thumb-head strong {
  font-size: 18px;
  color: #0f172a;
}

.thumb-head span {
  color: #64748b;
  font-size: 14px;
}

.thumb-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}

.thumb-item {
  overflow: hidden;
  border-radius: 18px;
  background: #ffffff;
  border: 1px solid #e2e8f0;
}

.thumb-image.real-thumb {
  display: block;
  width: 100%;
  aspect-ratio: 4 / 3;
  object-fit: cover;
}

.thumb-audio {
  display: block;
  width: calc(100% - 24px);
  margin: 18px auto 10px;
}

.thumb-label {
  padding: 10px 12px;
  font-size: 13px;
  color: #475569;
}

.hidden-file-input {
  display: none;
}

.thumb-empty {
  grid-column: 1 / -1;
}

.symptom-log-panel {
  border-radius: 24px;
  border: 1px solid #e2e8f0;
  padding: 18px;
}

.symptom-log-list {
  display: grid;
  gap: 14px;
}

.symptom-log-item {
  border-radius: 22px;
  border: 1px solid #dbe2ea;
  padding: 16px;
}

.symptom-log-title {
  font-size: 18px;
  font-weight: 800;
  color: #0f172a;
}

.symptom-log-time {
  margin-top: 6px;
  font-size: 14px;
  color: #64748b;
}

.symptom-tag-list,
.symptom-chip-grid,
.common-symptom-chip-grid {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 12px;
}

.symptom-tag,
.symptom-chip,
.common-symptom-chip {
  padding: 10px 14px;
  border-radius: 999px;
  background: #ecfdf5;
  color: #0f766e;
  font-weight: 700;
  border: 1px solid transparent;
}

.common-symptom-chip {
  background: #f8fafc;
  border-color: #dbeafe;
  color: #475569;
  cursor: default;
}

.tongue-reminder-card {
  padding: 14px;
  border: 1px solid #dbeafe;
  border-radius: 22px;
  background: linear-gradient(135deg, #f8fafc, #eff6ff);
}

.tongue-reminder-content {
  display: grid;
  grid-template-columns: 96px minmax(0, 1fr);
  gap: 14px;
  align-items: center;
  margin-top: 12px;
}

.tongue-reminder-content.textOnly {
  grid-template-columns: 1fr;
}

.tongue-reminder-content img {
  width: 96px;
  height: 76px;
  object-fit: cover;
  border-radius: 18px;
  border: 1px solid #bfdbfe;
  background: #ffffff;
}

.tongue-reminder-content p {
  margin: 0;
  color: #475569;
  line-height: 1.7;
  font-weight: 700;
}

.symptom-chip {
  cursor: pointer;
}

.symptom-chip.active {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.empty-inline {
  color: #94a3b8;
  font-size: 14px;
  font-weight: 700;
  padding: 10px 2px;
}

.symptom-entry-form {
  display: grid;
  gap: 10px;
  margin-top: 18px;
  padding-top: 18px;
  border-top: 1px solid #e2e8f0;
}

.section-label {
  font-size: 16px;
  font-weight: 800;
  color: #334155;
}

.section-tip {
  font-size: 13px;
  color: #64748b;
}

.diagnosis-card {
  align-self: start;
}

.diagnosis-section + .diagnosis-section {
  margin-top: 18px;
}

.type-grid {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 12px;
}

.type-pill {
  min-width: 112px;
  background: #f1f5f9;
  color: #334155;
}

.type-pill.active {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
}

.check-list {
  display: grid;
  gap: 10px;
  margin-top: 12px;
}

.check-item {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 12px 14px;
  border-radius: 16px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
  color: #0f172a;
}

.plan-board {
  display: grid;
  gap: 18px;
}

.board-head {
  justify-content: space-between;
}

.board-head h3 {
  margin: 0;
  font-size: 28px;
  color: #0f172a;
}

.board-head p {
  margin: 6px 0 0;
  color: #64748b;
  font-size: 15px;
}

.pricing-banner {
  justify-content: flex-start;
  flex-wrap: wrap;
}

.pricing-rule {
  padding: 14px 16px;
  border-radius: 20px;
  background: #f8fafc;
}

.muted-rule {
  background: #f1f5f9;
}

.rule-chip {
  padding: 6px 10px;
  border-radius: 999px;
  background: #dcfce7;
  color: #166534;
  font-size: 12px;
  font-weight: 800;
}

.soft-chip {
  background: #e2e8f0;
  color: #334155;
}

.board-grid {
  display: grid;
  grid-template-columns: minmax(0, 2.5fr) minmax(340px, 0.9fr);
  gap: 18px;
}

.board-products {
  display: grid;
  gap: 14px;
  align-content: start;
}

.product-group {
  display: grid;
  gap: 14px;
}

.product-group + .product-group {
  margin-top: 18px;
}

.product-group-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 14px 16px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: linear-gradient(135deg, #f8fafc, #ffffff);
}

.product-group-head strong {
  color: #0f172a;
  font-size: 18px;
}

.product-group-head span {
  color: #64748b;
  font-size: 14px;
  font-weight: 700;
}

.product-group-search .product-group-head {
  border-color: rgba(14, 165, 233, 0.22);
  background: linear-gradient(135deg, rgba(224, 242, 254, 0.92), rgba(248, 250, 252, 0.98));
}

.product-group-search .product-group-head strong {
  color: #075985;
}

.product-group-search .product-group-head span {
  color: #0369a1;
}

.product-group-recommended .product-group-head {
  border-color: rgba(16, 185, 129, 0.22);
  background: linear-gradient(135deg, rgba(236, 253, 245, 0.94), rgba(248, 250, 252, 0.98));
}

.product-group-recommended .product-group-head strong {
  color: #065f46;
}

.product-group-recommended .product-group-head span {
  color: #047857;
}

.product-card {
  padding: 18px;
  border-radius: 22px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
}

.product-main {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 18px;
}

.product-copy {
  min-width: 0;
  display: grid;
  gap: 8px;
}

.product-sub,
.product-fit,
.selected-sub,
.days-hint,
.price,
.empty-box {
  color: #64748b;
}

.product-match {
  padding: 8px 12px;
  border-radius: 999px;
  background: #ecfdf5;
  color: #0f766e;
  font-size: 13px;
  font-weight: 800;
}

.product-match.addon {
  background: rgba(221, 107, 32, 0.14);
  color: #b45309;
}

.product-actions {
  min-width: 156px;
  display: grid;
  justify-items: end;
  gap: 10px;
  text-align: right;
}

.product-actions .price {
  font-size: 20px;
  font-weight: 800;
  color: #0f172a;
}

.product-actions .ghost {
  min-width: 118px;
}

.recommendation-empty {
  padding: 28px 20px;
  border-radius: 22px;
  border: 1px dashed #cbd5e1;
  background: #f8fafc;
}

.consultant-chat-layout {
  display: grid;
  gap: 18px;
}

.consultant-chat-window {
  min-height: 420px;
  padding: 18px;
  border-radius: 28px;
  background:
    radial-gradient(circle at top left, rgba(219, 246, 235, 0.72), transparent 34%),
    #f8fbf8;
  border: 1px solid rgba(16, 127, 106, 0.12);
  overflow-y: auto;
}

.wechat-chat-body .consultant-chat-window {
  min-height: 0;
}

.consultant-chat-list {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.consultant-chat-row {
  display: flex;
  justify-content: flex-start;
}

.consultant-chat-time-line {
  align-self: center;
  padding: 5px 10px;
  border-radius: 999px;
  background: rgba(148, 163, 184, 0.18);
  color: #64748b;
  font-size: 12px;
  font-weight: 800;
}

.consultant-chat-row.mine {
  justify-content: flex-end;
}

.consultant-chat-bubble {
  max-width: 72%;
  padding: 13px 15px;
  border-radius: 18px 18px 18px 6px;
  background: #ffffff;
  border: 1px solid #d8e8e1;
  color: #0b1b35;
  box-shadow: 0 10px 22px rgba(15, 39, 64, 0.08);
}

.consultant-chat-row.mine .consultant-chat-bubble {
  border-radius: 18px 18px 6px 18px;
  background: linear-gradient(135deg, #16b388, #0b7f73);
  color: #fff;
}

.consultant-plan-card {
  width: min(360px, 72%);
  padding: 16px;
  border-radius: 20px;
  background: linear-gradient(145deg, #f6fffb 0%, #e9f8f0 100%);
  border: 1px solid #c7eadb;
  color: #0b1b35;
  box-shadow: 0 12px 24px rgba(10, 92, 75, 0.12);
}

.consultant-plan-card-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 10px;
  margin-bottom: 10px;
}

.consultant-plan-card-head span {
  color: #0b7f73;
  font-size: 13px;
  font-weight: 900;
}

.consultant-plan-card-head em {
  padding: 5px 10px;
  border-radius: 999px;
  background: #fff7dc;
  color: #aa6a13;
  font-size: 12px;
  font-style: normal;
  font-weight: 900;
}

.consultant-plan-card-head em.paid {
  background: #daf8e6;
  color: #117a4d;
}

.consultant-plan-card strong {
  display: block;
  font-size: 18px;
  line-height: 1.25;
}

.consultant-plan-card p {
  margin: 8px 0 0;
  color: #526579;
  font-size: 13px;
  line-height: 1.55;
}

.consultant-plan-card > span {
  display: block;
  margin-top: 8px;
  color: #7b8a9c;
  font-size: 12px;
}

.consultant-chat-bubble p {
  margin: 0;
  white-space: pre-wrap;
  line-height: 1.55;
}

.consultant-chat-bubble span {
  display: block;
  margin-top: 7px;
  opacity: 0.65;
  font-size: 12px;
}

.consultant-chat-attachment img,
.consultant-chat-attachment video {
  display: block;
  width: min(260px, 34vw);
  max-height: 260px;
  object-fit: cover;
  border-radius: 14px;
}

.consultant-chat-attachment audio {
  width: min(260px, 34vw);
}

.consultant-chat-composer {
  padding: 16px;
  border-radius: 24px;
  background: #ffffff;
  border: 1px solid #d8e8e1;
  display: grid;
  gap: 12px;
}

.consultant-chat-input {
  width: 100%;
  border: 1px solid #d8e8e1;
  border-radius: 18px;
  padding: 14px;
  resize: vertical;
  min-height: 88px;
  outline: none;
  font: inherit;
}

.consultant-chat-actions {
  display: flex;
  justify-content: flex-end;
  gap: 10px;
}

.summary-panel {
  display: grid;
  gap: 12px;
  align-content: start;
  padding: 16px;
  border-radius: 24px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
  box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.8);
}

.summary-head {
  justify-content: space-between;
  align-items: center;
  margin-bottom: 0;
}

.summary-head strong {
  font-size: 22px;
  color: #0f172a;
}

.summary-head > span {
  min-width: 56px;
  padding: 8px 12px;
  border-radius: 999px;
  background: #f8fafc;
  color: #334155;
  font-size: 14px;
  font-weight: 800;
  text-align: center;
}

.days-card {
  padding: 14px;
  border-radius: 18px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
}

.days-card label {
  display: grid;
  gap: 6px;
  font-weight: 800;
  color: #334155;
}

.days-card input {
  max-width: 96px;
  min-width: 96px;
  min-height: 44px;
  padding: 8px 12px;
  border-radius: 14px;
  background: #ffffff;
  font-size: 20px;
  font-weight: 800;
  line-height: 1;
  text-align: center;
}

.days-hint {
  line-height: 1.5;
  font-size: 13px;
}

.selected-list {
  display: grid;
  gap: 12px;
  align-content: start;
  margin-top: 0;
}

.selected-row {
  display: flex;
  flex-direction: column;
  justify-content: flex-start;
  align-items: stretch;
  align-content: flex-start;
  min-height: 0;
  height: auto;
  gap: 10px;
  padding: 14px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: linear-gradient(180deg, #ffffff 0%, #f8fafc 100%);
}

.selected-name {
  font-size: 17px;
  font-weight: 800;
  color: #0f172a;
}

.selected-sub {
  margin-top: 2px;
  font-size: 13px;
}

.selected-controls {
  justify-content: flex-start;
  align-items: center;
  flex-wrap: wrap;
  flex: 0 0 auto;
  gap: 10px;
}

.selected-price {
  font-size: 15px;
  font-weight: 800;
  color: #0f172a;
}

.control-buttons {
  gap: 8px;
}

.control-buttons span {
  min-width: 18px;
  font-weight: 800;
  text-align: center;
}

.tea-days-editor {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 6px 10px;
  border-radius: 14px;
  background: #ffffff;
  border: 1px solid #dbe2ea;
}

.daily-tag {
  font-size: 12px;
  color: #64748b;
  font-weight: 700;
}

.selected-total {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex: 0 0 auto;
  gap: 12px;
  padding-top: 8px;
  border-top: 1px solid #e2e8f0;
  font-size: 14px;
  color: #475569;
}

.selected-row > :first-child,
.selected-row > .selected-controls,
.selected-row > .selected-total {
  margin: 0;
}

.selected-total strong,
.summary-totals strong,
.pricing-rule strong {
  color: #0f172a;
  font-size: 16px;
}

.summary-form {
  margin-top: 0;
}

.summary-form label {
  display: grid;
  gap: 8px;
  font-weight: 800;
  color: #334155;
}

.summary-form input {
  min-height: 46px;
  border-radius: 14px;
  background: #ffffff;
}

.pricing-focus {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 12px;
}

.pricing-focus-card {
  display: grid;
  gap: 6px;
  padding: 14px 16px;
  border-radius: 18px;
  border: 1px solid #e2e8f0;
  background: linear-gradient(180deg, #ffffff 0%, #f8fafc 100%);
}

.pricing-focus-card.payable {
  background: linear-gradient(180deg, #ffffff 0%, #eff6ff 100%);
  border-color: rgba(59, 130, 246, 0.18);
}

.pricing-focus-card.actual {
  background: linear-gradient(180deg, #ffffff 0%, #ecfdf5 100%);
  border-color: rgba(16, 185, 129, 0.2);
}

.pricing-focus-card.adjustment {
  background: linear-gradient(180deg, #ffffff 0%, #f8fafc 100%);
  border-color: rgba(148, 163, 184, 0.24);
}

.pricing-focus-card.adjustment.changed {
  background: linear-gradient(180deg, #ffffff 0%, #fff7ed 100%);
  border-color: rgba(234, 88, 12, 0.22);
}

.pricing-focus-label {
  font-size: 13px;
  font-weight: 800;
  color: #475569;
}

.pricing-focus-card strong {
  font-size: 26px;
  line-height: 1.1;
  color: #0f172a;
}

.pricing-focus-card small {
  color: #64748b;
  font-size: 12px;
  line-height: 1.5;
}

.summary-stack {
  display: grid;
  gap: 8px;
  margin-top: 0;
}

.summary-stack > div {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 12px;
  padding: 10px 12px;
  border: 1px solid #e2e8f0;
  border-radius: 14px;
  background: #f8fafc;
}

.empty-box {
  padding: 18px;
  border-radius: 18px;
  background: #f8fafc;
  text-align: center;
}

@media (max-width: 1400px) {
  .queue-grid,
  .video-grid,
  .board-grid,
  .overview-grid,
  .workspace,
  .pricing-focus {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 1100px) {
  .wechat-chat-shell {
    grid-template-columns: 1fr;
  }

  .wechat-session-list {
    max-height: 320px;
    border-right: none;
    border-bottom: 1px solid #e2e8f0;
  }
}

@media (max-width: 960px) {
  .operator-hero,
  .section-head,
  .board-head,
  .wechat-chat-head,
  .login-strip,
  .video-actions {
    flex-direction: column;
    align-items: stretch;
  }

  .queue-grid,
  .thumb-grid {
    grid-template-columns: 1fr;
  }

  .product-main {
    flex-direction: column;
  }

  .product-actions {
    width: 100%;
    justify-items: stretch;
    text-align: left;
  }

  .product-actions .ghost {
    width: 100%;
  }

  .wechat-chat-body {
    padding: 12px;
  }

  .consultant-chat-bubble,
  .consultant-plan-card {
    max-width: 88%;
    width: auto;
  }
}
</style>








