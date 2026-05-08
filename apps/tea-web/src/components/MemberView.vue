<script setup>
import { computed, onMounted, reactive, ref } from "vue";

const member = ref(JSON.parse(localStorage.getItem("tea-member") || "null"));
const dashboard = ref(null);
const activeSession = ref(null);
const feedback = ref("");
const busy = ref(false);

const registerForm = reactive({
  name: "",
  phone: "",
  password: "",
  gender: "",
  age: "",
  height: "",
  weight: "",
  city: ""
});

const loginForm = reactive({ phone: "", password: "" });

const activePlan = computed(() => {
  return (
    activeSession.value?.plan ||
    activeSession.value?.Plan ||
    dashboard.value?.sessions?.find((item) => item.plan || item.Plan)?.plan ||
    dashboard.value?.Sessions?.find((item) => item.plan || item.Plan)?.Plan ||
    null
  );
});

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
    if (feedback.value === message) {
      feedback.value = "";
    }
  }, 3000);
}

async function register() {
  busy.value = true;
  try {
    const result = await api("/api/auth/register", {
      method: "POST",
      body: JSON.stringify(registerForm)
    });

    member.value = result.member || result.Member;
    localStorage.setItem("tea-member", JSON.stringify(member.value));
    setFeedback("注册成功，已进入会员状态。");
    await refresh();
  } finally {
    busy.value = false;
  }
}

async function login() {
  busy.value = true;
  try {
    const result = await api("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ role: "member", ...loginForm })
    });

    member.value = result.user || result.User;
    localStorage.setItem("tea-member", JSON.stringify(member.value));
    setFeedback("登录成功，可以直接发起食疗评估。");
    await refresh();
  } finally {
    busy.value = false;
  }
}

function logout() {
  member.value = null;
  dashboard.value = null;
  activeSession.value = null;
  localStorage.removeItem("tea-member");
  setFeedback("已退出会员账号。");
}

async function refresh() {
  if (!member.value) {
    return;
  }

  const result = await api(`/api/member/${member.value.id}/dashboard`);
  dashboard.value = result;
  activeSession.value =
    (result.sessions || result.Sessions || []).find((item) =>
      ["queued", "active", "completed", "plan_ready", "paid"].includes(
        item.session?.status || item.Session?.Status || item.status || item.Status
      )
    ) || null;
}

async function applySession() {
  if (!member.value) {
    setFeedback("请先注册或登录会员。");
    return;
  }

  busy.value = true;
  try {
    await api("/api/sessions/apply", {
      method: "POST",
      body: JSON.stringify({ memberId: member.value.id, MemberId: member.value.id })
    });

    setFeedback("已发起视频评估申请，请等待顾问接入。");
    await refresh();
  } finally {
    busy.value = false;
  }
}

async function pay(paymentId) {
  if (!paymentId) {
    return;
  }

  busy.value = true;
  try {
    await api(`/api/payments/${paymentId}/pay`, {
      method: "POST",
      body: JSON.stringify({ memberId: member.value.id, MemberId: member.value.id })
    });

    setFeedback("支付成功，订单已进入待发货状态。");
    await refresh();
  } finally {
    busy.value = false;
  }
}

function sessionStatus(session) {
  const status = session.session?.status || session.Session?.Status || session.status || session.Status;
  return (
    {
      queued: "排队中",
      active: "连线中",
      completed: "已结束，待出方案",
      plan_ready: "待支付",
      paid: "已支付"
    }[status] || status || "未知"
  );
}

onMounted(refresh);
</script>

<template>
  <div class="member-page">
    <section class="entry-grid">
      <article class="entry-card register-card">
        <div class="card-head">
          <div>
            <div class="kicker">独立页面</div>
            <h2>会员注册</h2>
          </div>
          <span class="badge warm">首次评估赠体验券</span>
        </div>

        <div class="form-grid">
          <input v-model="registerForm.name" placeholder="姓名" />
          <input v-model="registerForm.phone" placeholder="手机号" />
          <input v-model="registerForm.password" type="password" placeholder="密码" />
          <select v-model="registerForm.gender">
            <option value="">性别</option>
            <option value="女">女</option>
            <option value="男">男</option>
          </select>
          <input v-model="registerForm.age" placeholder="年龄" />
          <input v-model="registerForm.height" placeholder="身高(cm)" />
          <input v-model="registerForm.weight" placeholder="体重(kg)" />
          <input v-model="registerForm.city" placeholder="城市 / 区域" />
        </div>

        <button class="primary wide" :disabled="busy" @click="register">注册并进入食疗服务</button>
      </article>

      <article class="entry-card login-card">
        <div class="card-head">
          <div>
            <div class="kicker">独立页面</div>
            <h2>会员登录</h2>
          </div>
          <span class="badge soft">已注册会员</span>
        </div>

        <div class="login-stack">
          <input v-model="loginForm.phone" placeholder="手机号" />
          <input v-model="loginForm.password" type="password" placeholder="密码" />
        </div>

        <div class="login-actions">
          <button class="primary" :disabled="busy" @click="login">登录</button>
          <button class="ghost" @click="logout">退出</button>
        </div>

        <div class="account-note">
          <strong>{{ member ? member.name : "当前未登录" }}</strong>
          <span>{{ member ? "可直接发起视频评估和在线支付。" : "登录后查看历史方案、订单和支付状态。" }}</span>
        </div>
      </article>
    </section>

    <section class="service-grid">
      <article class="service-card hero-card">
        <div class="hero-pill">会员服务流程</div>
        <h2>我要食疗</h2>
        <p>会员发起申请后进入等待室，顾问接入后根据舌诊、面诊和症状记录生成一人一方的食疗建议。</p>

        <div class="video-stage">
          <div class="video-label">用户端本地预览区</div>
          <div class="video-copy">当前原型已打通业务流程，后续可继续接入真实 WebRTC 视频与录制画面。</div>
        </div>

        <div class="flow-actions">
          <button class="primary" :disabled="busy" @click="applySession">发起视频评估</button>
          <button class="ghost" @click="refresh">刷新状态</button>
        </div>

        <div v-if="feedback" class="feedback">{{ feedback }}</div>
      </article>

      <article class="service-card status-card">
        <div class="card-head compact">
          <div>
            <div class="kicker">当前会话</div>
            <h3>评估进度</h3>
          </div>
          <span class="badge accent">{{ activeSession ? sessionStatus(activeSession) : "未发起" }}</span>
        </div>

        <div class="status-lines">
          <div><span>会员</span><strong>{{ member?.name || "未登录" }}</strong></div>
          <div><span>手机号</span><strong>{{ member?.phone || "--" }}</strong></div>
          <div><span>会话号</span><strong>{{ activeSession?.session?.sessionNo || activeSession?.Session?.SessionNo || "--" }}</strong></div>
          <div><span>方案状态</span><strong>{{ activePlan ? "已生成" : "待生成" }}</strong></div>
        </div>
      </article>

      <article class="service-card plan-card">
        <div class="card-head compact">
          <div>
            <div class="kicker">我的方案</div>
            <h3>食疗建议与支付</h3>
          </div>
        </div>

        <div v-if="dashboard" class="session-list">
          <article
            v-for="session in dashboard.sessions || dashboard.Sessions || []"
            :key="session.session?.id || session.Session?.Id || session.id"
            class="session-row"
          >
            <div>
              <div class="session-no">{{ session.session?.sessionNo || session.Session?.SessionNo }}</div>
              <div class="session-meta">{{ sessionStatus(session) }}</div>
            </div>

            <div class="session-side">
              <div class="price">
                ¥{{
                  Number(session.plan?.totalPrice || session.Plan?.TotalPrice || 0).toFixed(2)
                }}
              </div>
              <button
                v-if="(session.payment?.status || session.Payment?.Status) === 'pending'"
                class="primary"
                :disabled="busy"
                @click="pay(session.payment?.id || session.Payment?.Id)"
              >
                在线支付
              </button>
            </div>
          </article>
        </div>

        <div v-else class="empty-box">登录后可以查看自己的评估记录、食疗方案和支付状态。</div>
      </article>
    </section>
  </div>
</template>

<style scoped>
.member-page {
  display: grid;
  gap: 22px;
}

.entry-grid,
.service-grid {
  display: grid;
  gap: 20px;
}

.entry-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.service-grid {
  grid-template-columns: 1.15fr 0.8fr 1fr;
}

.entry-card,
.service-card {
  border-radius: 28px;
  background: rgba(255, 255, 255, 0.9);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 20px 42px rgba(15, 23, 42, 0.08);
  padding: 22px;
}

.register-card {
  background: linear-gradient(180deg, rgba(255, 255, 255, 0.98), rgba(240, 253, 244, 0.96));
}

.login-card {
  background: linear-gradient(180deg, rgba(255, 255, 255, 0.98), rgba(239, 246, 255, 0.96));
}

.card-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
  margin-bottom: 18px;
}

.card-head.compact {
  margin-bottom: 14px;
}

.kicker {
  font-size: 12px;
  font-weight: 700;
  color: #0f766e;
}

h2,
h3 {
  margin: 6px 0 0;
  color: #0f172a;
}

.badge {
  display: inline-flex;
  align-items: center;
  padding: 7px 12px;
  border-radius: 999px;
  font-size: 12px;
  font-weight: 700;
}

.badge.warm {
  background: #fff7ed;
  color: #c2410c;
}

.badge.soft {
  background: #ecfeff;
  color: #0f766e;
}

.badge.accent {
  background: #ecfdf5;
  color: #047857;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}

.login-stack {
  display: grid;
  gap: 12px;
}

input,
select {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 16px;
  padding: 12px 14px;
  background: #f8fafc;
  color: #0f172a;
}

button {
  border: none;
  border-radius: 16px;
  padding: 12px 16px;
  font-weight: 700;
  cursor: pointer;
}

button:disabled {
  opacity: 0.6;
  cursor: not-allowed;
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

.wide {
  width: 100%;
  margin-top: 16px;
}

.login-actions,
.flow-actions {
  display: flex;
  gap: 12px;
  margin-top: 16px;
}

.account-note {
  display: grid;
  gap: 4px;
  margin-top: 16px;
  padding: 14px 16px;
  border-radius: 18px;
  background: rgba(255, 255, 255, 0.74);
  border: 1px solid rgba(148, 163, 184, 0.16);
  color: #475569;
}

.hero-card {
  background: linear-gradient(135deg, #059669, #0f766e 55%, #0ea5e9);
  color: #ffffff;
}

.hero-pill {
  display: inline-flex;
  align-items: center;
  padding: 8px 12px;
  border-radius: 999px;
  background: rgba(255, 255, 255, 0.18);
  font-size: 12px;
  font-weight: 700;
}

.hero-card h2 {
  color: #ffffff;
  margin-top: 14px;
  font-size: 40px;
}

.hero-card p {
  margin: 12px 0 0;
  line-height: 1.8;
  color: rgba(240, 253, 244, 0.92);
}

.video-stage {
  margin-top: 20px;
  min-height: 220px;
  border-radius: 26px;
  background: linear-gradient(135deg, rgba(15, 23, 42, 0.88), rgba(30, 41, 59, 0.88));
  padding: 22px;
}

.video-label {
  display: inline-flex;
  padding: 8px 12px;
  border-radius: 999px;
  background: rgba(255, 255, 255, 0.12);
  font-size: 12px;
  font-weight: 700;
}

.video-copy {
  margin-top: 18px;
  max-width: 420px;
  line-height: 1.8;
  color: rgba(226, 232, 240, 0.92);
}

.feedback {
  margin-top: 14px;
  padding: 12px 14px;
  border-radius: 16px;
  background: rgba(255, 255, 255, 0.16);
  font-weight: 700;
}

.status-lines {
  display: grid;
  gap: 12px;
}

.status-lines div {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 12px 14px;
  border-radius: 16px;
  background: #f8fafc;
}

.status-lines span {
  color: #64748b;
}

.session-list {
  display: grid;
  gap: 12px;
}

.session-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  padding: 14px;
  border-radius: 18px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
}

.session-no {
  font-weight: 800;
  color: #0f172a;
}

.session-meta {
  margin-top: 4px;
  color: #64748b;
  font-size: 12px;
}

.session-side {
  display: grid;
  gap: 8px;
  justify-items: end;
}

.price {
  font-size: 20px;
  font-weight: 900;
  color: #0f172a;
}

.empty-box {
  padding: 18px;
  border-radius: 18px;
  background: #f8fafc;
  color: #64748b;
}

@media (max-width: 1180px) {
  .service-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 900px) {
  .entry-grid,
  .form-grid {
    grid-template-columns: 1fr;
  }

  .login-actions,
  .flow-actions,
  .session-row {
    flex-direction: column;
    align-items: stretch;
  }
}
</style>
