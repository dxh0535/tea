const consultantStoreKey = "tea-consultant";
let currentConsultant = restore(consultantStoreKey);
let activeSession = null;
let consultantPc = null;
let consultantAudioStream = null;
let queuePoller = null;
let signalPoller = null;
let sessionPoller = null;
let lastSignalSeq = 0;
let recordingStream = null;
let mediaRecorder = null;
let recordingChunks = [];
let productCache = [];
const selectedItems = [];

const queueBoxEl = document.getElementById("queueBox");
const consultantStatusEl = document.getElementById("consultantStatus");
const currentSessionTagEl = document.getElementById("currentSessionTag");
const mediaStatusBoxEl = document.getElementById("mediaStatusBox");
const remoteVideoEl = document.getElementById("remoteMemberVideo");
const selectedProductsBoxEl = document.getElementById("selectedProductsBox");
const planSummaryEl = document.getElementById("planSummary");

function renderConsultantStatus() {
  if (!currentConsultant) {
    consultantStatusEl.className = "status";
    consultantStatusEl.textContent = "未登录";
    return;
  }
  consultantStatusEl.className = "status good";
  consultantStatusEl.textContent = `${currentConsultant.name} 在线`;
}

function stopTimers() {
  clearInterval(queuePoller);
  clearInterval(signalPoller);
  clearInterval(sessionPoller);
}

function resetRtc() {
  if (mediaRecorder && mediaRecorder.state !== "inactive") mediaRecorder.stop();
  mediaRecorder = null;
  recordingChunks = [];
  if (consultantPc) consultantPc.close();
  consultantPc = null;
  recordingStream = null;
  lastSignalSeq = 0;
}

async function ensureConsultantAudio() {
  if (consultantAudioStream) return consultantAudioStream;
  consultantAudioStream = await navigator.mediaDevices.getUserMedia({ audio: true, video: false });
  return consultantAudioStream;
}

async function loginConsultant() {
  const result = await api.post("/api/auth/login", {
    role: "consultant",
    account: document.getElementById("consultantAccount").value.trim(),
    password: document.getElementById("consultantPassword").value.trim()
  });
  currentConsultant = result.user;
  persist(consultantStoreKey, currentConsultant);
  renderConsultantStatus();
  await refreshQueue();
  queuePoller = setInterval(refreshQueue, 2500);
}

function logoutConsultant() {
  currentConsultant = null;
  activeSession = null;
  localStorage.removeItem(consultantStoreKey);
  renderConsultantStatus();
  stopTimers();
  resetRtc();
  queueBoxEl.innerHTML = "登录后可查看待接线会员。";
  mediaStatusBoxEl.innerHTML = "当前未进入连线。";
  currentSessionTagEl.textContent = "未接单";
}

async function refreshQueue() {
  if (!currentConsultant) {
    queueBoxEl.innerHTML = "登录后可查看待接线会员。";
    return;
  }
  const data = await api.get("/api/sessions/queue");
  const mine = data.queue.find((item) => item.consultantId === currentConsultant.id && item.status === "active");
  if (mine) {
    activeSession = mine;
    currentSessionTagEl.textContent = mine.sessionNo;
    startActivePolling();
  }
  queueBoxEl.innerHTML = data.queue.length ? `<div class="list">${data.queue.map((session) => `
    <div class="list-item">
      <header>
        <div>
          <strong>${session.member ? session.member.name : "会员"} / ${session.sessionNo}</strong>
          <div class="hint">${session.member ? session.member.phone : ""}</div>
        </div>
        ${createStatusLabel(session.status)}
      </header>
      <div class="meta">
        <span>排队时间：${formatTime(session.queuedAt)}</span>
        <span>录像：${session.recordingStatus}</span>
      </div>
      ${session.status === "queued" ? `<button data-accept="${session.id}">接受连线</button>` : `<button class="secondary" data-open="${session.id}">进入会话</button>`}
    </div>`).join("")}</div>` : `<div class="empty">当前没有待接线会员。</div>`;

  queueBoxEl.querySelectorAll("[data-accept]").forEach((button) => {
    button.addEventListener("click", async () => {
      try {
        await api.post(`/api/sessions/${button.dataset.accept}/accept`, { consultantId: currentConsultant.id });
        await refreshQueue();
      } catch (error) { alert(error.message); }
    });
  });
  queueBoxEl.querySelectorAll("[data-open]").forEach((button) => {
    button.addEventListener("click", async () => {
      activeSession = (await api.get(`/api/sessions/${button.dataset.open}`)).session;
      startActivePolling();
      await renderActiveSession();
    });
  });
}

function fillCategories(categories) {
  const primarySelect = document.getElementById("primaryCategory");
  primarySelect.innerHTML = categories.map((category) => `<option value="${category.id}">${category.name}</option>`).join("");
  fillSecondary(categories[0].id);
  primarySelect.addEventListener("change", () => fillSecondary(primarySelect.value));
}

function fillSecondary(primaryId) {
  const primary = window.bootstrapData.categories.find((item) => item.id === primaryId);
  document.getElementById("secondaryCategory").innerHTML = primary.children.map((item) => `<option value="${item.id}">${item.name}</option>`).join("");
}

function startActivePolling() {
  clearInterval(signalPoller);
  clearInterval(sessionPoller);
  signalPoller = setInterval(pullConsultantSignals, 1200);
  sessionPoller = setInterval(refreshActiveSession, 2000);
}

async function refreshActiveSession() {
  if (!activeSession) return;
  activeSession = (await api.get(`/api/sessions/${activeSession.id}`)).session;
  await renderActiveSession();
}

async function renderActiveSession() {
  if (!activeSession) {
    mediaStatusBoxEl.innerHTML = "当前未进入连线。";
    return;
  }
  currentSessionTagEl.textContent = `${activeSession.sessionNo} / ${activeSession.member ? activeSession.member.name : "会员"}`;
  mediaStatusBoxEl.innerHTML = `
    <div class="stack">
      <div class="meta">
        <span>会员：${activeSession.member ? activeSession.member.name : "未知"}</span>
        <span>状态：${activeSession.status}</span>
        <span>录像：${activeSession.recordingStatus}</span>
        <span>截图数：${activeSession.mediaAssets.length}</span>
      </div>
      <div>附加症状：${activeSession.diagnosis ? activeSession.diagnosis.extraSymptoms || "未填写" : "未填写"}</div>
    </div>
  `;
  if (activeSession.status === "active") await ensureConsultantRtc();
}

async function ensureConsultantRtc() {
  await ensureConsultantAudio();
  if (consultantPc) return;
  consultantPc = new RTCPeerConnection();
  consultantAudioStream.getTracks().forEach((track) => consultantPc.addTrack(track, consultantAudioStream));
  consultantPc.onicecandidate = async (event) => {
    if (event.candidate && activeSession) {
      await api.post(`/api/sessions/${activeSession.id}/signaling`, {
        fromRole: "consultant", toRole: "member", type: "candidate", payload: event.candidate
      });
    }
  };
  consultantPc.ontrack = (event) => {
    const remoteStream = event.streams[0];
    remoteVideoEl.srcObject = remoteStream;
    maybeStartRecording(remoteStream);
  };
}

function maybeStartRecording(remoteStream) {
  if (!window.MediaRecorder || mediaRecorder || !activeSession) return;
  recordingStream = new MediaStream();
  remoteStream.getTracks().forEach((track) => recordingStream.addTrack(track));
  consultantAudioStream.getAudioTracks().forEach((track) => recordingStream.addTrack(track));
  mediaRecorder = new MediaRecorder(recordingStream, { mimeType: "video/webm" });
  mediaRecorder.ondataavailable = (event) => {
    if (event.data && event.data.size > 0) recordingChunks.push(event.data);
  };
  mediaRecorder.onstop = async () => {
    if (!recordingChunks.length || !activeSession) return;
    const blob = new Blob(recordingChunks, { type: "video/webm" });
    const dataUrl = await blobToDataUrl(blob);
    await api.post(`/api/sessions/${activeSession.id}/assets`, {
      type: "recording",
      operatorId: currentConsultant.id,
      dataUrl
    });
    recordingChunks = [];
  };
  mediaRecorder.start(1000);
}

async function pullConsultantSignals() {
  if (!activeSession || activeSession.status !== "active") return;
  const result = await api.get(`/api/sessions/${activeSession.id}/signaling?role=consultant&afterSeq=${lastSignalSeq}`);
  for (const message of result.messages) {
    lastSignalSeq = Math.max(lastSignalSeq, message.seq);
    await ensureConsultantRtc();
    if (message.type === "offer") {
      await consultantPc.setRemoteDescription(new RTCSessionDescription(message.payload));
      const answer = await consultantPc.createAnswer();
      await consultantPc.setLocalDescription(answer);
      await api.post(`/api/sessions/${activeSession.id}/signaling`, {
        fromRole: "consultant", toRole: "member", type: "answer", payload: answer
      });
    }
    if (message.type === "candidate") {
      try { await consultantPc.addIceCandidate(new RTCIceCandidate(message.payload)); } catch (_error) {}
    }
  }
}

async function saveDiagnosis() {
  if (!activeSession) throw new Error("请先接受一个会话");
  await api.post(`/api/sessions/${activeSession.id}/diagnosis`, {
    primaryCategoryId: document.getElementById("primaryCategory").value,
    secondaryCategoryId: document.getElementById("secondaryCategory").value,
    extraSymptoms: document.getElementById("extraSymptoms").value,
    otherIssues: document.getElementById("otherIssues").value,
    consultantNotes: document.getElementById("consultantNotes").value
  });
  await refreshActiveSession();
}

async function searchProducts() {
  const query = document.getElementById("productQuery").value.trim();
  const line = document.getElementById("productLine").value;
  productCache = (await api.get(`/api/products?query=${encodeURIComponent(query)}&line=${encodeURIComponent(line)}`)).products;
  const box = document.getElementById("productResultBox");
  box.innerHTML = productCache.length ? `<div class="list">${productCache.map((product) => `
    <div class="list-item">
      <header>
        <div><strong>${product.name}</strong><div class="hint">${product.sku} · ${product.line}</div></div>
        <strong>${formatMoney(product.price)}</strong>
      </header>
      <div class="meta">${product.tags.map((tag) => `<span>${tag}</span>`).join("")}</div>
      <div style="margin-top:10px"><button class="secondary" data-add="${product.id}">加入方案</button></div>
    </div>`).join("")}</div>` : `<div class="empty">未检索到匹配商品。</div>`;
  box.querySelectorAll("[data-add]").forEach((button) => button.addEventListener("click", () => addProduct(button.dataset.add)));
}

function addProduct(productId) {
  const product = productCache.find((item) => item.id === productId);
  if (!product) return;
  const existed = selectedItems.find((item) => item.productId === product.id);
  if (existed) existed.quantity += 1;
  else selectedItems.push({ productId: product.id, quantity: 1, product });
  renderSelectedProducts();
}

function renderSelectedProducts() {
  if (!selectedItems.length) {
    selectedProductsBoxEl.innerHTML = `<div class="empty">尚未加入推荐商品。</div>`;
    planSummaryEl.textContent = "总价 ¥0.00";
    return;
  }
  const days = Math.max(1, Number(document.getElementById("planDays").value || 1));
  const total = selectedItems.reduce((sum, item) => sum + item.product.price * item.quantity, 0);
  selectedProductsBoxEl.innerHTML = `
    <table class="plan-table">
      <thead><tr><th>商品</th><th>单价</th><th>数量</th><th>小计</th><th></th></tr></thead>
      <tbody>
        ${selectedItems.map((item) => `
          <tr>
            <td>${item.product.name}</td>
            <td>${formatMoney(item.product.price)}</td>
            <td><input style="max-width:90px" type="number" min="1" value="${item.quantity}" data-qty="${item.productId}" /></td>
            <td>${formatMoney(item.product.price * item.quantity)}</td>
            <td><button class="ghost" data-remove="${item.productId}">移除</button></td>
          </tr>`).join("")}
      </tbody>
    </table>`;
  planSummaryEl.textContent = `总价 ${formatMoney(total)} / ${days} 天 / 日均 ${formatMoney(total / days)}`;
  selectedProductsBoxEl.querySelectorAll("[data-qty]").forEach((input) => {
    input.addEventListener("change", () => {
      const item = selectedItems.find((selected) => selected.productId === input.dataset.qty);
      item.quantity = Math.max(1, Number(input.value || 1));
      renderSelectedProducts();
    });
  });
  selectedProductsBoxEl.querySelectorAll("[data-remove]").forEach((button) => {
    button.addEventListener("click", () => {
      const index = selectedItems.findIndex((item) => item.productId === button.dataset.remove);
      if (index >= 0) selectedItems.splice(index, 1);
      renderSelectedProducts();
    });
  });
}

async function submitPlan() {
  if (!activeSession) throw new Error("请先接受一个会话");
  if (!selectedItems.length) throw new Error("请至少添加一个商品");
  await saveDiagnosis();
  await api.post(`/api/sessions/${activeSession.id}/plan`, {
    planItems: selectedItems.map((item) => ({ productId: item.productId, quantity: item.quantity })),
    days: Math.max(1, Number(document.getElementById("planDays").value || 1)),
    precautions: document.getElementById("planPrecautions").value,
    paymentDeadline: new Date(Date.now() + 60 * 60 * 1000).toISOString()
  });
  await refreshActiveSession();
  alert("方案已提交，用户端已可见并可发起支付。");
}

async function captureScreenshot() {
  if (!activeSession || !remoteVideoEl.videoWidth) throw new Error("当前没有可截图的视频画面");
  const canvas = document.createElement("canvas");
  canvas.width = remoteVideoEl.videoWidth;
  canvas.height = remoteVideoEl.videoHeight;
  canvas.getContext("2d").drawImage(remoteVideoEl, 0, 0, canvas.width, canvas.height);
  await api.post(`/api/sessions/${activeSession.id}/assets`, {
    type: "screenshot",
    operatorId: currentConsultant.id,
    dataUrl: canvas.toDataURL("image/png")
  });
  await refreshActiveSession();
}

async function endSession() {
  if (!activeSession) throw new Error("当前没有进行中的会话");
  if (mediaRecorder && mediaRecorder.state !== "inactive") {
    mediaRecorder.stop();
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  await api.post(`/api/sessions/${activeSession.id}/end`, { consultantId: currentConsultant.id });
  await refreshQueue();
  await refreshActiveSession();
}

document.getElementById("consultantLoginBtn").addEventListener("click", async () => { try { await loginConsultant(); } catch (error) { alert(error.message); } });
document.getElementById("consultantLogoutBtn").addEventListener("click", logoutConsultant);
document.getElementById("refreshQueueBtn").addEventListener("click", refreshQueue);
document.getElementById("saveDiagnosisBtn").addEventListener("click", async () => { try { await saveDiagnosis(); alert("辨证信息已保存"); } catch (error) { alert(error.message); } });
document.getElementById("searchProductsBtn").addEventListener("click", async () => { try { await searchProducts(); } catch (error) { alert(error.message); } });
document.getElementById("submitPlanBtn").addEventListener("click", async () => { try { await submitPlan(); } catch (error) { alert(error.message); } });
document.getElementById("captureBtn").addEventListener("click", async () => { try { await captureScreenshot(); } catch (error) { alert(error.message); } });
document.getElementById("endSessionBtn").addEventListener("click", async () => { try { await endSession(); } catch (error) { alert(error.message); } });
document.getElementById("planDays").addEventListener("input", renderSelectedProducts);

(async function init() {
  window.bootstrapData = await api.get("/api/bootstrap");
  fillCategories(window.bootstrapData.categories);
  renderConsultantStatus();
  renderSelectedProducts();
  if (currentConsultant) {
    await refreshQueue();
    queuePoller = setInterval(refreshQueue, 2500);
  }
})();
