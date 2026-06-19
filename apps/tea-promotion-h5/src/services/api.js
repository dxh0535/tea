function resolveDefaultApiBase() {
  if (typeof window === "undefined") {
    return "http://localhost:5188";
  }

  const host = window.location.hostname;
  if (host === "promotion.tea.ipdns.vip" || host === "promo.tea.ipdns.vip") {
    return "https://api.tea.ipdns.vip";
  }

  return "";
}

export const API_BASE = import.meta.env.VITE_API_BASE || resolveDefaultApiBase();

export function apiUrl(path) {
  if (!path) return API_BASE;
  if (/^https?:\/\//i.test(path)) return path;
  if (!API_BASE) return path.startsWith("/") ? path : `/${path}`;
  return `${API_BASE}${path.startsWith("/") ? path : `/${path}`}`;
}

export async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    credentials: "include",
    headers: {
      "Content-Type": "application/json",
      ...(options.headers || {})
    },
    ...options
  });

  if (!response.ok) {
    let message = "请求失败，请稍后重试";
    try {
      const payload = await response.json();
      message = payload.message || payload.Message || message;
    } catch {
      message = response.statusText || message;
    }
    const error = new Error(message);
    error.status = response.status;
    throw error;
  }

  if (response.status === 204) return null;
  return await response.json();
}
