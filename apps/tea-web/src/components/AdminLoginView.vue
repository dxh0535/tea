<script setup>
import { reactive, ref } from "vue";
import { apiUrl } from "../lib/api";

const emit = defineEmits(["logged-in"]);

const form = reactive({
  account: "admin",
  password: "admin123"
});

const loading = ref(false);
const error = ref("");

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });

  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "登录失败");
  }

  return data;
}

async function login() {
  loading.value = true;
  error.value = "";

  try {
    const result = await api("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ role: "admin", ...form })
    });
    emit("logged-in", result.user || result.User);
  } catch (err) {
    error.value = err instanceof Error ? err.message : "登录失败";
  } finally {
    loading.value = false;
  }
}
</script>

<template>
  <section class="login-page">
    <div class="login-card">
      <div class="brand-row">
        <div class="brand-mark">食</div>
        <div>
          <div class="brand-title">食疗养生平台</div>
          <div class="brand-subtitle">管理员后台登录</div>
        </div>
      </div>

      <div class="hero-panel">
        <div class="hero-copy">
          <div class="login-kicker">后台入口</div>
          <h1>进入管理工作台</h1>
          <p>
            登录后可统一管理会员档案、诊断记录、订单物流、等级折扣与系统配置，让后台视觉与运营流程保持一套正式产品语言。
          </p>
        </div>

        <div class="hero-badge">
          <span>一人一方</span>
          <small>舌诊面诊 · 对症养生</small>
        </div>
      </div>

      <div class="login-form-card">
        <div class="form-head">
          <div class="form-title">输入管理员账号信息</div>
          <div class="form-subtitle">使用管理员账号登录后台工作台</div>
        </div>

        <div class="login-form">
          <label>
            <span>管理员账号</span>
            <input v-model="form.account" placeholder="请输入管理员账号" />
          </label>
          <label>
            <span>登录密码</span>
            <input v-model="form.password" type="password" placeholder="请输入登录密码" />
          </label>
          <button class="primary" :disabled="loading" @click="login">
            {{ loading ? "登录中..." : "进入后台" }}
          </button>
        </div>
      </div>

      <div v-if="error" class="error-box">{{ error }}</div>
    </div>
  </section>
</template>

<style scoped>
.login-page {
  width: min(100%, 980px);
  margin: 0 auto;
  padding: 32px 24px;
}

.login-card {
  display: grid;
  gap: 24px;
  padding: 34px;
  border-radius: 32px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.12), transparent 28%),
    linear-gradient(180deg, rgba(255, 255, 255, 0.97), rgba(248, 250, 252, 0.97));
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 24px 56px rgba(15, 23, 42, 0.12);
  backdrop-filter: blur(14px);
}

.brand-row {
  display: flex;
  align-items: center;
  gap: 16px;
}

.brand-mark {
  width: 62px;
  height: 62px;
  border-radius: 20px;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 30px;
  font-weight: 900;
  box-shadow: 0 16px 30px rgba(16, 185, 129, 0.24);
}

.brand-title {
  font-size: 30px;
  font-weight: 900;
  color: #0f172a;
}

.brand-subtitle,
.hero-copy p,
.form-subtitle {
  color: #64748b;
  line-height: 1.75;
}

.hero-panel {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 18px;
  padding: 22px 24px;
  border-radius: 28px;
  background:
    radial-gradient(circle at top right, rgba(16, 185, 129, 0.1), transparent 28%),
    linear-gradient(180deg, #ffffff, #f8fbff);
  border: 1px solid rgba(148, 163, 184, 0.14);
}

.login-kicker {
  font-size: 13px;
  font-weight: 800;
  color: #0f766e;
}

.hero-copy h1 {
  margin: 10px 0 12px;
  font-size: 42px;
  line-height: 1.12;
  color: #0f172a;
}

.hero-badge {
  min-width: 180px;
  padding: 16px 18px;
  border-radius: 22px;
  background: #f8fafc;
  border: 1px solid #dbe7f3;
  text-align: right;
}

.hero-badge span {
  display: block;
  font-size: 22px;
  font-weight: 900;
  color: #0f766e;
}

.hero-badge small {
  display: block;
  margin-top: 6px;
  color: #64748b;
  line-height: 1.6;
  font-size: 13px;
}

.login-form-card {
  padding: 24px;
  border-radius: 28px;
  background: #ffffff;
  border: 1px solid rgba(148, 163, 184, 0.14);
}

.form-head {
  margin-bottom: 18px;
}

.form-title {
  font-size: 22px;
  font-weight: 900;
  color: #0f172a;
}

.login-form {
  display: grid;
  gap: 16px;
}

label {
  display: grid;
  gap: 8px;
}

label span {
  font-size: 14px;
  font-weight: 700;
  color: #334155;
}

input {
  width: 100%;
  border: 1px solid #dbe2ea;
  border-radius: 18px;
  padding: 14px 16px;
  background: #f8fafc;
  color: #0f172a;
  font-size: 15px;
}

.primary {
  width: 100%;
  min-height: 52px;
  border: none;
  border-radius: 20px;
  background: linear-gradient(135deg, #10b981, #0f766e);
  color: #ffffff;
  font-size: 16px;
  font-weight: 800;
  cursor: pointer;
}

.primary:disabled {
  opacity: 0.7;
  cursor: not-allowed;
}

.error-box {
  padding: 14px 16px;
  border-radius: 18px;
  background: rgba(239, 68, 68, 0.12);
  border: 1px solid rgba(239, 68, 68, 0.18);
  color: #b91c1c;
  font-size: 14px;
  font-weight: 700;
}

@media (max-width: 860px) {
  .login-card {
    padding: 24px;
  }

  .hero-panel {
    flex-direction: column;
  }

  .hero-badge {
    min-width: 0;
    width: 100%;
    text-align: left;
  }
}
</style>
