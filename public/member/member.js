const memberStoreKey = "tea-member";
let currentMember = restore(memberStoreKey);
let currentSession = null;
let localStream = null;
let memberPc = null;
let sessionPoller = null;
let signalPoller = null;
let lastSignalSeq = 0;
let offerSent = false;

const memberStatusEl = document.getElementById("memberStatus");
const sessionBoxEl = document.getElementById("sessionBox");
const dashboardBoxEl = document.getElementById("dashboardBox");
const localVideoEl = document.getElementById("localVideo");
const remoteAudioEl = document.getElementById("remoteAudio");

function setMessage(element, text) {
  element.innerHTML = `<div>${text}</div>`;
}

function updateSessionStatus(status) {
  const holder = document.getElementById("sessionStatus");
  holder.outerHTML = createStatusLabel(status).replace("<span", '<span id="sessionStatus"');
}

function stopPolling() {
  clearInterval(sessionPoller);
  clearInterval(signalPoller);
}

function cleanupPeer() {
  if (memberPc) memberPc.close();
  memberPc = null;
  lastSignalSeq = 0;
  offerSent = false;
}

async function ensureLocalMedia() {
  if (localStream) return localStream;
  localStream = await navigator.mediaDevices.getUserMedia({ video: true, audio: true });
  localVideoEl.srcObject = localStream;
  return localStream;
}

async function register() {
  const member = (await api.post("/api/auth/register", {
    name: document.getElementById("registerName").value.trim(),
    phone: document.getElementById("registerPhone").value.trim(),
    password: document.getElementById("registerPassword").value.trim(),
    gender: document.getElementById("registerGender").value
  })).member;
  currentMember = member;
  persist(memberStoreKey, member);
  renderMemberStatus();
  await refreshDashboard();
}

async function login() {
  const result = await api.post("/api/auth/login", {
    role: "member",
    phone: document.getElementById("loginPhone").value.trim(),
    password: document.getElementById("loginPassword").value.trim()
  });
  currentMember = result.user;
  persist(memberStoreKey, currentMember);
  renderMemberStatus();
  await refreshDashboard();
}

function logout() {
  currentMember = null;
  currentSession = null;
  localStorage.removeItem(memberStoreKey);
  cleanupPeer();
  stopPolling();
  renderMemberStatus();
  updateSessionStatus("queued");
  setMessage(sessionBoxEl, "登录后可发起视频连线申请。");
  setMessage(dashboardBoxEl, "暂无会员数据。");
}

function renderMemberStatus() {
  if (!currentMember) {
    memberStatusEl.className = "status";
    memberStatusEl.textContent = "未登录";
    return;
  }
  memberStatusEl.className = "status good";
  memberStatusEl.textContent = `${currentMember.name} 已登录`;
}

async function applySession() {
  if (!currentMember) throw new Error("请先注册或登录会员");
  await ensureLocalMedia();
  const result = await api.post("/api/sessions/apply", { memberId: currentMember.id });
  currentSession = result.session;
  renderSession();
  startPolling();
}

function categoryName(primaryId) {
  return (window.bootstrapData.categories.find((item) => item.id === primaryId) || {}).name || "未选择";
}

function secondaryName(secondaryId) {
  for (const category of window.bootstrapData.categories) {
    const child = category.children.find((item) => item.id === secondaryId);
    if (child) return child.name;
  }
  return "未选择";
}

async function refreshDashboard() {
  if (!currentMember) return;
  const data = await api.get(`/api/member/${currentMember.id}/dashboard`);
  currentSession = data.sessions.find((item) => ["queued", "active", "plan_ready", "completed", "paid"].includes(item.status)) || null;
  const pending = data.pendingPayment;
  dashboardBoxEl.innerHTML = `
    <div class="stack">
      <div class="meta">
        <span>会员：${data.member.name}</span>
        <span>手机号：${data.member.phone}</span>
        <span>历史会话：${data.sessions.length}</span>
      </div>
      ${
        pending
          ? `
          <div class="list-item">
            <header>
              <div>
                <strong>待支付食疗方案</strong>
                <div class="hint">会话号 ${pending.sessionNo}</div>
              </div>
              ${createStatusLabel("plan_ready")}
            </header>
            <div class="stack">
              <div>调理方向：${pending.diagnosis ? `${categoryName(pending.diagnosis.primaryCategoryId)} / ${secondaryName(pending.diagnosis.secondaryCategoryId)}` : "待顾问录入"}</div>
              <div>总价：<strong>${formatMoney(pending.payment.amount)}</strong></div>
              <div>注意事项：${pending.plan ? pending.plan.precautions || "暂无" : "暂无"}</div>
              <button class="good" data-pay="${pending.payment.id}">在线支付</button>
            </div>
          </div>`
          : `<div class="empty">当前没有待支付方案。</div>`
      }
      <div class="list">
        ${data.sessions.map((session) => `
          <div class="list-item">
            <header>
              <div>
                <strong>${session.sessionNo}</strong>
                <div class="hint">${formatTime(session.queuedAt)}</div>
              </div>
              ${createStatusLabel(session.status)}
            </header>
            <div class="meta">
              <span>录像：${session.recordingStatus}</span>
              <span>截图：${session.mediaAssets.length}</span>
              <span>顾问：${session.consultant ? session.consultant.name : "待接单"}</span>
            </div>
            <div style="margin-top:10px">
              ${session.plan ? `方案金额：${formatMoney(session.plan.totalPrice)}，${session.plan.days} 天，日均 ${formatMoney(session.plan.dailyPrice)}` : "顾问诊断完成后将生成专属食疗方案。"}
            </div>
          </div>`).join("") || `<div class="empty">还没有问诊记录。</div>`}
      </div>
    </div>
  `;
  dashboardBoxEl.querySelectorAll("[data-pay]").forEach((button) => {
    button.addEventListener("click", async () => {
      await api.post(`/api/payments/${button.dataset.pay}/pay`, { memberId: currentMember.id });
      await refreshDashboard();
      await refreshSession();
    });
  });
  renderSession();
}

function renderSession() {
  if (!currentSession) {
    updateSessionStatus("queued");
    setMessage(sessionBoxEl, "登录后可发起视频连线申请。");
    return;
  }
  updateSessionStatus(currentSession.status);
  sessionBoxEl.innerHTML = `
    <div class="stack">
      <div class="meta">
        <span>会话号：${currentSession.sessionNo}</span>
        <span>排队时间：${formatTime(currentSession.queuedAt)}</span>
        <span>录像状态：${currentSession.recordingStatus}</span>
      </div>
      <div>
        ${currentSession.status === "queued" ? "你已进入等待室，请保持摄像头和麦克风授权。" :
          currentSession.status === "active" ? "顾问已接单，正在进行音视频连线。" :
          currentSession.status === "plan_ready" ? "顾问已提交方案，请在下方完成支付。" : "会话已结束。"}
      </div>
    </div>
  `;
}

function startPolling() {
  stopPolling();
  sessionPoller = setInterval(refreshSession, 2000);
  signalPoller = setInterval(pullSignals, 1200);
}

async function refreshSession() {
  if (!currentSession) return;
  currentSession = (await api.get(`/api/sessions/${currentSession.id}`)).session;
  renderSession();
  if (currentSession.status === "active") await connectMemberRtc();
  if (["completed", "plan_ready", "paid", "shipped"].includes(currentSession.status)) await refreshDashboard();
}

async function connectMemberRtc() {
  await ensureLocalMedia();
  if (!memberPc) {
    memberPc = new RTCPeerConnection();
    localStream.getTracks().forEach((track) => memberPc.addTrack(track, localStream));
    memberPc.ontrack = (event) => { remoteAudioEl.srcObject = event.streams[0]; };
    memberPc.onicecandidate = async (event) => {
      if (event.candidate) {
        await api.post(`/api/sessions/${currentSession.id}/signaling`, {
          fromRole: "member", toRole: "consultant", type: "candidate", payload: event.candidate
        });
      }
    };
  }
  if (!offerSent) {
    const offer = await memberPc.createOffer();
    await memberPc.setLocalDescription(offer);
    await api.post(`/api/sessions/${currentSession.id}/signaling`, {
      fromRole: "member", toRole: "consultant", type: "offer", payload: offer
    });
    offerSent = true;
  }
}

async function pullSignals() {
  if (!currentSession || !["active", "queued"].includes(currentSession.status)) return;
  const result = await api.get(`/api/sessions/${currentSession.id}/signaling?role=member&afterSeq=${lastSignalSeq}`);
  for (const message of result.messages) {
    lastSignalSeq = Math.max(lastSignalSeq, message.seq);
    if (!memberPc && message.type === "answer") await connectMemberRtc();
    if (message.type === "answer" && memberPc && !memberPc.currentRemoteDescription) {
      await memberPc.setRemoteDescription(new RTCSessionDescription(message.payload));
    }
    if (message.type === "candidate" && memberPc) {
      try { await memberPc.addIceCandidate(new RTCIceCandidate(message.payload)); } catch (_error) {}
    }
  }
}

document.getElementById("registerBtn").addEventListener("click", async () => { try { await register(); } catch (error) { alert(error.message); } });
document.getElementById("loginBtn").addEventListener("click", async () => { try { await login(); } catch (error) { alert(error.message); } });
document.getElementById("logoutBtn").addEventListener("click", logout);
document.getElementById("applyBtn").addEventListener("click", async () => {
  try { await applySession(); await refreshDashboard(); } catch (error) { alert(error.message); }
});
document.getElementById("refreshBtn").addEventListener("click", async () => { try { await refreshDashboard(); } catch (error) { alert(error.message); } });

(async function init() {
  window.bootstrapData = await api.get("/api/bootstrap");
  renderMemberStatus();
  if (currentMember) {
    await refreshDashboard();
    if (currentSession) startPolling();
  }
})();
