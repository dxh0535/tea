const api = {
  async request(path, options = {}) {
    const response = await fetch(path, {
      headers: {
        "Content-Type": "application/json",
        ...(options.headers || {})
      },
      ...options
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
      throw new Error(data.message || data.error || "请求失败");
    }
    return data;
  },
  get(path) { return this.request(path); },
  post(path, body) {
    return this.request(path, { method: "POST", body: JSON.stringify(body || {}) });
  }
};

function formatTime(value) {
  if (!value) return "未记录";
  return new Date(value).toLocaleString("zh-CN", {
    year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit"
  });
}

function formatMoney(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function createStatusLabel(status) {
  const map = {
    queued: ["排队中", "warn"],
    active: ["连线中", "good"],
    completed: ["已结束待方案", "warn"],
    plan_ready: ["待支付", "warn"],
    paid: ["已支付", "good"],
    shipped: ["已发货", "good"]
  };
  const matched = map[status] || [status || "未知状态", ""];
  return `<span class="status ${matched[1]}">${matched[0]}</span>`;
}

async function blobToDataUrl(blob) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result);
    reader.onerror = reject;
    reader.readAsDataURL(blob);
  });
}

function persist(key, value) {
  localStorage.setItem(key, JSON.stringify(value));
}

function restore(key) {
  const raw = localStorage.getItem(key);
  if (!raw) return null;
  try { return JSON.parse(raw); } catch (_error) { return null; }
}
