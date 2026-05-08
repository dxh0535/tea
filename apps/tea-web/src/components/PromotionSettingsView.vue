<script setup>
import { onMounted, reactive, ref } from "vue";
import { apiUrl } from "../lib/api";

const loading = ref(false);
const saving = ref(false);
const feedback = ref("");
const form = reactive({
  promoterCommissionRate: 12,
  cityAgentCommissionRate: 5,
  invitePointsReward: 50,
  settlementDelayDays: 0
});

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) throw new Error(data.message || data.Message || "请求失败");
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

async function refresh() {
  loading.value = true;
  try {
    const result = await api("/api/admin/promotion-settings");
    const settings = result.settings || result.Settings || {};
    form.promoterCommissionRate = Number(settings.promoterCommissionRate || settings.PromoterCommissionRate || 12);
    form.cityAgentCommissionRate = Number(settings.cityAgentCommissionRate || settings.CityAgentCommissionRate || 5);
    form.invitePointsReward = Number(settings.invitePointsReward || settings.InvitePointsReward || 50);
    form.settlementDelayDays = Number(settings.settlementDelayDays || settings.SettlementDelayDays || 0);
  } finally {
    loading.value = false;
  }
}

async function save() {
  saving.value = true;
  try {
    await api("/api/admin/promotion-settings", {
      method: "POST",
      body: JSON.stringify({
        promoterCommissionRate: form.promoterCommissionRate,
        cityAgentCommissionRate: form.cityAgentCommissionRate,
        invitePointsReward: form.invitePointsReward,
        settlementDelayDays: form.settlementDelayDays
      })
    });
    setFeedback("推广参数已保存");
  } finally {
    saving.value = false;
  }
}

onMounted(refresh);
</script>

<template>
  <div class="settings-page">
    <section class="hero-card">
      <div>
        <div class="hero-kicker">推广设置</div>
        <h2>佣金比例与积分奖励</h2>
        <p>统一配置推广员佣金、城市代理佣金、邀请积分和签收后转可结算的等待天数。</p>
      </div>
      <div class="hero-actions">
        <button class="ghost" :disabled="loading" @click="refresh">{{ loading ? "加载中..." : "刷新参数" }}</button>
        <button class="primary" :disabled="saving" @click="save">{{ saving ? "保存中..." : "保存配置" }}</button>
      </div>
      <div v-if="feedback" class="feedback">{{ feedback }}</div>
    </section>

    <section class="panel-card form-grid">
      <label class="field">
        <span>推广员佣金比例（%）</span>
        <input v-model.number="form.promoterCommissionRate" type="number" min="0" max="100" />
      </label>
      <label class="field">
        <span>城市代理佣金比例（%）</span>
        <input v-model.number="form.cityAgentCommissionRate" type="number" min="0" max="100" />
      </label>
      <label class="field">
        <span>邀请积分奖励</span>
        <input v-model.number="form.invitePointsReward" type="number" min="0" />
      </label>
      <label class="field">
        <span>签收后转待结算天数</span>
        <input v-model.number="form.settlementDelayDays" type="number" min="0" />
      </label>
    </section>
  </div>
</template>

<style scoped>
.settings-page,.form-grid{display:grid;gap:16px}
.hero-card,.panel-card{border-radius:28px;background:rgba(255,255,255,.94);border:1px solid rgba(148,163,184,.14);box-shadow:0 18px 36px rgba(15,23,42,.08);padding:22px}
.hero-card{display:grid;gap:16px}
.hero-kicker{font-size:13px;font-weight:800;color:#0f766e}
.hero-card h2{margin:8px 0 0;color:#0f172a}
.hero-card p,.feedback{color:#64748b;line-height:1.7}
.hero-actions{display:flex;gap:12px}
.form-grid{grid-template-columns:repeat(2,minmax(0,1fr))}
.field{display:grid;gap:10px;color:#0f172a;font-weight:700}
input{width:100%;border:1px solid rgba(148,163,184,.28);background:rgba(248,250,252,.94);border-radius:18px;padding:14px 16px;font:inherit}
button{border:none;border-radius:18px;padding:14px 18px;font:inherit;font-weight:800;cursor:pointer}
.primary{color:#fff;background:linear-gradient(135deg,#10233f,#0f8f79)}
.ghost{color:#10233f;background:#fff;border:1px solid rgba(148,163,184,.24)}
@media (max-width: 960px){.form-grid{grid-template-columns:1fr}}
</style>
