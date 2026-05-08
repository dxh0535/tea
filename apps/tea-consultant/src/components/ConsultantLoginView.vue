<script setup>
import { reactive, ref } from "vue";
import { apiUrl } from "../lib/api";

const loginForm = reactive({
  account: "consultant01",
  password: "123456"
});
const submitting = ref(false);
const feedback = ref("");

async function login() {
  if (submitting.value) return;
  submitting.value = true;
  feedback.value = "";

  try {
    const response = await fetch(apiUrl("/api/auth/login"), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        role: "consultant",
        account: loginForm.account,
        password: loginForm.password
      })
    });
    const data = await response.json();
    if (!response.ok) {
      throw new Error(data.message || data.Message || "登录失败，请稍后重试。");
    }

    const consultant = data.user || data.User || null;
    localStorage.setItem("tea-consultant", JSON.stringify(consultant));
    window.dispatchEvent(new CustomEvent("tea-consultant-auth-changed", { detail: { consultant } }));
  } catch (error) {
    feedback.value = error.message || "登录失败，请稍后重试。";
  } finally {
    submitting.value = false;
  }
}
</script>

<template>
  <section class="login-page">
    <div class="login-panel">
      <div class="login-brand">
        <div class="brand-mark">食</div>
        <div>
          <div class="brand-title">顾问登录</div>
          <div class="brand-subtitle">进入食疗养生平台顾问工作台</div>
        </div>
      </div>

      <div class="login-copy">
        登录后可查看接诊队列、发起视频接诊、提交辨证与食疗方案。
      </div>

      <div v-if="feedback" class="login-feedback">{{ feedback }}</div>

      <div class="login-form">
        <label>
          <span>顾问账号</span>
          <input v-model="loginForm.account" placeholder="请输入顾问账号" />
        </label>
        <label>
          <span>登录密码</span>
          <input v-model="loginForm.password" type="password" placeholder="请输入登录密码" />
        </label>
        <button type="button" :disabled="submitting" @click="login">
          {{ submitting ? "正在登录..." : "登录工作台" }}
        </button>
      </div>
    </div>
  </section>
</template>

<style scoped>
.login-page {
  min-height: calc(100vh - 80px);
  display: grid;
  place-items: center;
}

.login-panel {
  width: min(100%, 520px);
  display: grid;
  gap: 18px;
  padding: 30px;
  border-radius: 32px;
  background: rgba(255, 255, 255, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 28px 52px rgba(15, 23, 42, 0.1);
  backdrop-filter: blur(18px);
}

.login-brand {
  display: flex;
  align-items: center;
  gap: 14px;
}

.brand-mark {
  display: grid;
  place-items: center;
  width: 56px;
  height: 56px;
  border-radius: 20px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 24px;
  font-weight: 900;
  box-shadow: 0 18px 28px rgba(16, 185, 129, 0.24);
}

.brand-title {
  font-size: 28px;
  font-weight: 800;
  color: #0f172a;
}

.brand-subtitle {
  margin-top: 4px;
  font-size: 14px;
  color: #64748b;
}

.login-copy {
  color: #475569;
  font-size: 15px;
  line-height: 1.8;
}

.login-feedback {
  padding: 12px 14px;
  border-radius: 16px;
  background: rgba(254, 242, 242, 0.92);
  color: #b91c1c;
  font-size: 14px;
  font-weight: 700;
}

.login-form {
  display: grid;
  gap: 16px;
}

.login-form label {
  display: grid;
  gap: 8px;
}

.login-form span {
  color: #334155;
  font-size: 14px;
  font-weight: 700;
}

.login-form input {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 18px;
  padding: 13px 16px;
  background: #f8fafc;
  color: #0f172a;
  font-size: 15px;
}

.login-form button {
  margin-top: 6px;
  border: none;
  border-radius: 18px;
  padding: 14px 18px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 16px;
  font-weight: 800;
  cursor: pointer;
  box-shadow: 0 18px 28px rgba(16, 185, 129, 0.24);
}

.login-form button:disabled {
  opacity: 0.65;
  cursor: not-allowed;
}
</style>
