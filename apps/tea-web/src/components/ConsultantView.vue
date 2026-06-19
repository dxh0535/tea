<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";

const consultant = ref(JSON.parse(localStorage.getItem("tea-consultant") || "null"));
const queue = ref([]);
const categories = ref([]);
const products = ref([]);
const selected = ref([]);
const activeSession = ref(null);
const feedback = ref("");
const imageUploadInput = ref(null);
const uploadingImage = ref(false);
const selectedExtraSymptoms = ref([]);
const symptomSubmissionMap = ref({});
const completionDialog = reactive({
  visible: false,
  title: "结束接诊",
  message: ""
});

const loginForm = reactive({ account: "consultant01", password: "123456" });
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

const symptomTemplateMap = {
  "cat-secondary-1": ["饭后困倦", "腹胀隐隐", "食欲偏弱", "舌边齿痕", "大便偏溏"],
  "cat-secondary-2": ["面色偏淡", "头晕心悸", "午后乏力", "指甲色淡", "恢复较慢"],
  "cat-secondary-3": ["下午口干", "咽喉偏干", "睡眠偏浅", "手足心热", "舌红少津"],
  "cat-secondary-4": ["手脚偏冷", "腰膝酸软", "晨起困顿", "喜热饮", "精神不足"],
  "cat-secondary-5": ["口气偏重", "大便黏滞", "小便偏黄", "面部出油", "咽喉不爽"],
  "cat-secondary-6": ["身体困重", "头面出油", "胃口一般", "胸闷痰多", "舌苔厚腻"],
  "cat-secondary-7": ["情绪低落", "胸口发闷", "肩颈发紧", "睡眠变浅", "食欲下降"],
  "cat-secondary-8": ["饭后发困", "腹胀便溏", "肠鸣较多", "胃口偏弱", "气血不足"],
  "乏力倦怠": ["饭后困倦", "气短无力", "稍动即累", "语声偏低", "恢复较慢"],
  "少气懒言": ["不愿多说话", "气短懒动", "午后困倦", "体力恢复慢", "易出虚汗"],
  "自汗易感": ["白天自汗", "怕风易感", "晨起疲乏", "偶有心慌", "精神不足"],
  "面色萎黄": ["唇色偏淡", "眼睑少华", "头晕乏力", "经后更弱", "肤色偏黄"],
  "头晕心悸": ["站起眼花", "心慌明显", "注意力差", "午后疲乏", "记忆下降"],
  "睡眠不佳": ["夜间易醒", "多梦心烦", "醒后不解乏", "白天犯困", "心神不宁"],
  "口干舌燥": ["下午口干", "咽喉偏干", "饮水不解渴", "嘴唇发干", "舌红少津"],
  "五心烦热": ["手足心热", "晚间烦热", "情绪烦躁", "夜间盗汗", "睡眠不稳"],
  "睡眠浅": ["浅睡易醒", "多梦", "晨起口干", "睡眠不足", "心烦难安"],
  "畏寒怕冷": ["手脚偏冷", "腰腹发凉", "晨起怕冷", "喜热饮", "遇冷不适"],
  "四肢不温": ["腰膝酸软", "晨起困顿", "精神偏弱", "活动欲低", "面色偏白"],
  "精神不足": ["说话无力", "久坐犯困", "恢复较慢", "容易疲劳", "专注度差"],
  "口苦口黏": ["胸口发闷", "口气偏重", "大便黏滞", "小便偏黄", "咽喉不爽"],
  "舌苔黄腻": ["面部出油", "食后胸闷", "身体发热", "口中黏腻", "舌苔厚腻"],
  "容易上火": ["面部冒痘", "咽喉发干", "脾气偏急", "睡眠不稳", "口气较重"],
  "体倦困重": ["起床困难", "头脑昏沉", "懒于活动", "四肢乏力", "身体沉重"],
  "食欲不振": ["饭后不香", "腹部发满", "嗳气较多", "喜吃重口", "胃口不佳"],
  "舌苔厚腻": ["痰多黏腻", "胸闷不畅", "油脂分泌多", "精神发沉", "大便黏滞"],
  "情绪波动": ["情绪低落", "喜欢叹气", "睡眠变浅", "注意力不集中", "胸口发堵"],
  "胸闷胁胀": ["乳房胀感", "经前不适", "压力偏大", "肩颈发紧", "胸口压抑"],
  "饭后困倦": ["食后发困", "胃口一般", "晨起不饿", "白天乏力", "饭后胸闷"],
  "腹胀便溏": ["排便不成形", "肠鸣较多", "腹部怕凉", "进食后胀", "脾胃虚弱"],
  "气血不足": ["面色少华", "手脚无力", "头昏易疲", "恢复较慢", "语声偏低"]
};

const visibleQueue = computed(() => queue.value);
const activeSessionId = computed(() => activeSession.value?.session?.id || activeSession.value?.Session?.Id || "");
const activeMember = computed(() => activeSession.value?.member || activeSession.value?.Member || null);
const activeMemberName = computed(() => activeMember.value?.name || activeMember.value?.Name || "未选择会员");
const activeMemberPhone = computed(() => activeMember.value?.phone || activeMember.value?.Phone || "--");
const activeMemberAge = computed(() => activeMember.value?.age || activeMember.value?.Age || "--");
const activeSessionNo = computed(() => activeSession.value?.session?.sessionNo || activeSession.value?.Session?.SessionNo || "--");
const activeSymptomSubmissions = computed(() => symptomSubmissionMap.value[activeSessionId.value] || []);
const activeMediaAssets = computed(() => {
  const assets = activeSession.value?.mediaAssets || activeSession.value?.MediaAssets || [];
  return assets.filter((item) => {
    const type = String(item.type || item.Type || "").toLowerCase();
    return ["screenshot", "image", "tongue", "face", "capture"].includes(type);
  });
});

const typeCards = computed(() => {
  if (categories.value.length) {
    return categories.value.map((item) => ({
      id: item.id,
      name: item.name,
      children: (item.children || []).map((child) => ({
        id: child.id,
        name: child.name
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

const linkedExtraSymptoms = computed(() => {
  const secondaryId = diagnosisForm.secondaryCategoryId;
  const secondaryName = selectedSecondaryOption.value?.name || "";
  return symptomTemplateMap[secondaryId] || symptomTemplateMap[secondaryName] || [];
});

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

function isTeaProduct(item) {
  const sku = item?.sku || item?.Sku || "";
  const line = item?.line || item?.Line || "";
  return sku.toUpperCase().startsWith("TY") || line.includes("茶饮");
}

function syncExtraSymptoms() {
  selectedExtraSymptoms.value = [...new Set(currentLinkedSelectedSymptoms.value)];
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

function seedLinkedSymptoms() {
  if (!linkedExtraSymptoms.value.length) {
    selectedExtraSymptoms.value = [];
    syncExtraSymptoms();
    return;
  }

  selectedExtraSymptoms.value = linkedExtraSymptoms.value.slice(0, 2);
  syncExtraSymptoms();
}

function toggleExtraSymptom(symptom) {
  if (selectedExtraSymptoms.value.includes(symptom)) {
    selectedExtraSymptoms.value = selectedExtraSymptoms.value.filter((item) => item !== symptom);
  } else {
    selectedExtraSymptoms.value = [...selectedExtraSymptoms.value, symptom];
  }
  syncExtraSymptoms();
}

async function api(path, options = {}) {
  const response = await fetch(path, {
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
  const status = session.session?.status || session.Session?.Status;
  if (status === "active") return "接诊中";
  return ["新接入", "复诊", "加急"][index % 3];
}

function queueWait(index) {
  return ["02:18", "05:42", "08:06", "11:20"][index % 4];
}

function productMatch(product) {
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

async function login() {
  const result = await api("/api/auth/login", {
    method: "POST",
    body: JSON.stringify({ role: "consultant", ...loginForm })
  });
  consultant.value = result.user || result.User;
  localStorage.setItem("tea-consultant", JSON.stringify(consultant.value));
  setFeedback("顾问已登录工作台。");
  await refresh();
}

function logout() {
  consultant.value = null;
  queue.value = [];
  activeSession.value = null;
  selected.value = [];
  symptomSubmissionMap.value = {};
  localStorage.removeItem("tea-consultant");
  setFeedback("已退出顾问账号。");
}

async function loadBootstrap() {
  const result = await api("/api/bootstrap");
  categories.value = result.categories || result.Categories || [];
  const first = categories.value[0];
  diagnosisForm.primaryCategoryId = first?.id || "fallback-0";
  diagnosisForm.secondaryCategoryId = first?.children?.[0]?.id || "fallback-0-0";
  seedLinkedSymptoms();
}

function fillDiagnosisFromSession(session) {
  const diagnosis = session?.diagnosis || session?.Diagnosis;
  if (!diagnosis) {
    symptomSubmissionMap.value = {
      ...symptomSubmissionMap.value,
      [activeSessionId.value]: []
    };
    diagnosisForm.otherIssues = "";
    diagnosisForm.consultantNotes = "";
    diagnosisForm.extraSymptoms = "";
    seedLinkedSymptoms();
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

  if (diagnosisForm.extraSymptoms) {
    hydrateExtraSymptoms(diagnosisForm.extraSymptoms);
  } else {
    seedLinkedSymptoms();
  }
}

async function refresh() {
  if (!consultant.value) return;

  const result = await api("/api/sessions/queue");
  queue.value = result.queue || result.Queue || [];

  const sourceQueue = queue.value;
  const current =
    sourceQueue.find((item) => (item.session?.id || item.Session?.Id) === activeSessionId.value) ||
    sourceQueue.find(
      (item) =>
        (item.session?.consultantId || item.Session?.ConsultantId) === (consultant.value.id || consultant.value.Id) &&
        (item.session?.status || item.Session?.Status) === "active"
    ) ||
    sourceQueue[0] ||
    null;

  activeSession.value = current;
  fillDiagnosisFromSession(current);
}

function openSession(session) {
  activeSession.value = session;
  fillDiagnosisFromSession(session);
}

async function accept(id) {
  if (!consultant.value) {
    setFeedback("请先登录顾问账号。");
    return;
  }

  await api(`/api/sessions/${id}/accept`, {
    method: "POST",
    body: JSON.stringify({
      consultantId: consultant.value.id || consultant.value.Id,
      ConsultantId: consultant.value.id || consultant.value.Id
    })
  });
  setFeedback("已接入当前会员的视频评估。");
  await refresh();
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

  setFeedback(`${memberName} 成功结束接诊。`);
  window.alert(`${memberName} 成功结束接诊。`);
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
}

async function finishSessionAction() {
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

  setFeedback(`${memberName} 成功结束接诊。`);
  completionDialog.title = "结束接诊";
  completionDialog.message = `${memberName} 成功结束接诊。`;
  completionDialog.visible = true;
  await refresh();
}

function closeCompletionDialog() {
  completionDialog.visible = false;
}

function openImageUpload() {
  if (!activeSessionId.value) {
    setFeedback("请先接入一个会话，再上传诊断图片。");
    return;
  }
  imageUploadInput.value?.click();
}

function mediaAssetUrl(asset) {
  return asset?.storageUrl || asset?.StorageUrl || "";
}

function mediaAssetLabel(asset, index) {
  const capturedAt = asset?.capturedAt || asset?.CapturedAt;
  if (!capturedAt) return `诊断图片 ${index + 1}`;

  const date = new Date(capturedAt);
  if (Number.isNaN(date.getTime())) return `诊断图片 ${index + 1}`;

  return `截图 ${date.toLocaleString("zh-CN", { hour12: false })}`;
}

function fileExtension(file) {
  const fromName = file.name?.includes(".") ? file.name.split(".").pop() : "";
  if (fromName) return fromName.toLowerCase();
  if (file.type === "image/png") return "png";
  if (file.type === "image/jpeg") return "jpg";
  if (file.type === "image/webp") return "webp";
  return "png";
}

async function onImageSelected(event) {
  const [file] = event.target.files || [];
  event.target.value = "";

  if (!file || !activeSessionId.value) return;

  uploadingImage.value = true;

  try {
    const extension = fileExtension(file);
    const tokenResult = await api("/api/storage/qiniu/upload-token", {
      method: "POST",
      body: JSON.stringify({
        sessionId: activeSessionId.value,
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
    formData.append("file", file);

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

    await api(`/api/sessions/${activeSessionId.value}/assets/external`, {
      method: "POST",
      body: JSON.stringify({
        type: "screenshot",
        storageUrl: publicUrl,
        operatorId: consultant.value?.id || consultant.value?.Id || "consultant"
      })
    });

    await refresh();
    setFeedback("诊断图片已直传七牛云，并保存到当前会话。");
  } catch (error) {
    setFeedback(error.message || "图片上传失败，请稍后重试。");
  } finally {
    uploadingImage.value = false;
  }
}

async function searchProducts() {
  const result = await api(
    `/api/products?query=${encodeURIComponent(planForm.query)}&line=${encodeURIComponent(planForm.line)}`
  );
  products.value = result.products || result.Products || [];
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
    quantity: 1,
    days: isTeaProduct(product) ? planDays.value : null,
    customDays: false
  });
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
  if (!activeSessionId.value) {
    setFeedback("请先从接诊队列中接入一个会员。");
    return;
  }

  syncExtraSymptoms();
  const symptoms = [...currentLinkedSelectedSymptoms.value];

  if (!symptoms.length) {
    setFeedback("请先选择至少一项附加症状。");
    return;
  }

  const record = {
    id: `${activeSessionId.value}-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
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
    [activeSessionId.value]: [...activeSymptomSubmissions.value, record]
  };

  setFeedback("当前症状已加入待提交列表。");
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

  await saveDiagnosis();
  await refresh();
  setFeedback("症状与综合补充已保存到数据库。");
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
      precautions: planForm.precautions
    })
  });

  setFeedback("食疗方案已提交给会员端。");
  await refresh();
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
  () => {
    if (diagnosisForm.extraSymptoms) {
      hydrateExtraSymptoms(diagnosisForm.extraSymptoms);
    } else {
      seedLinkedSymptoms();
    }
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
  () => planDays.value,
  (days) => {
    selected.value.forEach((item) => {
      if (isTeaProduct(item) && !item.customDays) {
        item.days = days;
      }
    });
  }
);

onMounted(async () => {
  await loadBootstrap();
  await refresh();
  await searchProducts();
});
</script>

<template>
  <div class="operator-shell">
    <section class="operator-hero">
      <div class="brand-block">
        <div class="brand-mark">食</div>
        <div>
          <div class="brand-title">食疗养生平台</div>
          <div class="brand-subtitle">一人一方 · 舌诊面诊 · 对症养生</div>
        </div>
      </div>

      <div class="hero-actions">
        <div class="login-strip">
          <input v-model="loginForm.account" placeholder="顾问账号" />
          <input v-model="loginForm.password" type="password" placeholder="密码" />
          <button @click="login">登录工作台</button>
          <button class="ghost" @click="logout">退出</button>
        </div>
        <div class="hero-badges">
          <span class="badge soft">{{ consultant ? `当前顾问：${consultant.name || consultant.Name}` : "未登录" }}</span>
          <span class="badge accent">在线 {{ visibleQueue.length }} 人</span>
        </div>
      </div>
    </section>

    <div v-if="feedback" class="feedback-banner">{{ feedback }}</div>

    <section class="overview-grid">
      <section class="queue-panel">
        <div class="section-head">
          <div>
            <h3>接诊队列</h3>
            <p>待接入会员</p>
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
            <div class="queue-meta">等待时长 {{ queueWait(index) }} · 状态 {{ sessionStatus(session) }}</div>
            <div class="queue-actions">
              <button class="ghost" @click.stop="openSession(session)">查看详情</button>
              <button class="dark" @click.stop="accept(session.session?.id || session.Session?.Id)">接入视频</button>
            </div>
          </article>
        </div>
        <div v-else class="empty-box queue-empty">暂无数据</div>
      </section>

      <aside class="reminder-panel">
        <div class="section-head">
          <div>
            <h3>当前接诊提醒</h3>
            <p>正在处理的会员信息</p>
          </div>
        </div>

        <div class="reminder-list">
          <div class="reminder-row">
            <span>会员</span>
            <strong>{{ activeMemberName }}</strong>
          </div>
          <div class="reminder-row">
            <span>电话</span>
            <strong>{{ activeMemberPhone }}</strong>
          </div>
          <div class="reminder-row">
            <span>会话</span>
            <strong>{{ activeSessionNo }}</strong>
          </div>
          <div class="reminder-row">
            <span>状态</span>
            <strong>{{ activeSession ? sessionStatus(activeSession) : "待接入" }}</strong>
          </div>
        </div>

        <button class="dark wide" :disabled="!activeSessionId" @click="accept(activeSessionId)">优先接入视频</button>
      </aside>
    </section>

    <section class="workspace">
      <div class="workspace-main">
        <section class="video-card">
          <div class="section-head">
            <div>
              <h3>视频接诊区</h3>
              <p>支持全程录制、实时截图、留档回看</p>
            </div>
            <div class="video-actions">
              <button class="dark end-session-button" :disabled="!activeSessionId" @click="endSession">结束接诊</button>
              <span class="recording-pill"><span class="dot"></span>录制中 18:26</span>
              <button class="ghost">静音</button>
              <button class="ghost" :disabled="uploadingImage" @click="openImageUpload">
                {{ uploadingImage ? "上传中..." : "上传诊断图片" }}
              </button>
              <button class="dark">结束问诊</button>
            </div>
          </div>

          <div class="video-grid">
            <div class="video-main-column">
              <div class="video-stage">
                <div class="video-badge">实时视频 · 舌诊 / 面诊观察中</div>
                <div class="face-ring"></div>
                <div class="video-member-card">
                  <div class="member-title">{{ activeMemberName }} / {{ activeMemberAge }} 岁</div>
                  <div class="member-desc">主诉：{{ diagnosisForm.extraSymptoms || "近期口苦口黏、容易上火、睡眠一般" }}</div>
                </div>
              </div>
            </div>

            <div class="thumb-panel">
              <div class="thumb-head">
                <strong>截图留档</strong>
                <span>自动云端保存</span>
              </div>
              <input
                ref="imageUploadInput"
                type="file"
                accept="image/png,image/jpeg,image/webp"
                class="hidden-file-input"
                @change="onImageSelected"
              />
              <div class="thumb-grid">
                <article v-for="(asset, index) in activeMediaAssets" :key="asset.id || asset.Id || index" class="thumb-item">
                  <img class="thumb-image real-thumb" :src="mediaAssetUrl(asset)" :alt="mediaAssetLabel(asset, index)" />
                  <div class="thumb-label">{{ mediaAssetLabel(asset, index) }}</div>
                </article>
                <div v-if="!activeMediaAssets.length" class="empty-box thumb-empty">暂未上传诊断图片</div>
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
              :class="['type-pill', { active: item.id === diagnosisForm.primaryCategoryId }]"
              @click="diagnosisForm.primaryCategoryId = item.id"
            >
              {{ item.name }}
            </button>
          </div>
        </div>

        <div class="diagnosis-section">
          <div class="section-label">二级症候</div>
          <div class="check-list">
            <label v-for="item in selectedTypeCard?.children || []" :key="item.id" class="check-item">
              <input v-model="diagnosisForm.secondaryCategoryId" type="radio" :value="item.id" />
              <span>{{ item.name }}</span>
            </label>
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
              :class="['symptom-chip', { active: selectedExtraSymptoms.includes(symptom) }]"
              @click="toggleExtraSymptom(symptom)"
            >
              {{ symptom }}
            </button>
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
          <button @click="searchProducts">立即检索</button>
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
          <article v-for="product in products" :key="product.id || product.Id" class="product-card">
            <div class="product-top">
              <div>
                <strong>{{ product.name || product.Name }}</strong>
                <div class="product-sub">编号 {{ product.productNumber || product.ProductNumber || "--" }} · {{ product.line || product.Line }}</div>
              </div>
              <span class="product-match">{{ productMatch(product) }}</span>
            </div>

            <div class="product-bottom">
              <span class="price">{{ productPriceLabel(product) }}</span>
              <button class="ghost" @click="addProduct(product)">{{ isTeaProduct(product) ? "加入日方" : "加入方案" }}</button>
            </div>
          </article>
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

          <div class="summary-totals summary-stack">
            <div><span>茶饮日价</span><strong>¥{{ teaDailyTotal.toFixed(2) }}/天</strong></div>
            <div><span>茶饮合计</span><strong>¥{{ teaPlanTotal.toFixed(2) }}</strong></div>
            <div><span>其他商品</span><strong>¥{{ packagedTotal.toFixed(2) }}</strong></div>
            <div><span>应付总价</span><strong>¥{{ selectedTotal.toFixed(2) }}</strong></div>
          </div>

          <button class="submit wide" @click="submitPlan">生成并提交食疗方案</button>
        </div>
      </div>
    </section>
  </div>
</template>

<style scoped>
.operator-shell {
  display: grid;
  gap: 22px;
}

.operator-hero,
.queue-panel,
.reminder-panel,
.video-card,
.symptom-log-card,
.diagnosis-card,
.plan-board,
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


.overview-grid {
  display: grid;
  grid-template-columns: minmax(0, 2.5fr) minmax(340px, 0.9fr);
  gap: 22px;
}

.queue-panel,
.reminder-panel,
.video-card,
.symptom-log-card,
.diagnosis-card,
.plan-board {
  padding: 22px;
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

.queue-actions {
  margin-top: 14px;
}

.reminder-list {
  display: grid;
  gap: 14px;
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
.symptom-chip-grid {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 12px;
}

.symptom-tag,
.symptom-chip {
  padding: 10px 14px;
  border-radius: 999px;
  background: #ecfdf5;
  color: #0f766e;
  font-weight: 700;
  border: 1px solid transparent;
}

.symptom-chip {
  cursor: pointer;
}

.symptom-chip.active {
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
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
}

.product-card {
  padding: 18px;
  border-radius: 22px;
  border: 1px solid #e2e8f0;
  background: #ffffff;
}

.product-sub,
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
  .workspace {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 960px) {
  .operator-hero,
  .section-head,
  .board-head,
  .login-strip,
  .video-actions {
    flex-direction: column;
    align-items: stretch;
  }

  .queue-grid,
  .thumb-grid {
    grid-template-columns: 1fr;
  }
}
</style>



