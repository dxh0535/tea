function resolveDefaultApiBase() {
  if (typeof window === "undefined") {
    return "http://localhost:5188";
  }

  const host = window.location.hostname;
  if (host === "user.tea.ipdns.vip" || host === "member.tea.ipdns.vip") {
    return "https://api.tea.ipdns.vip";
  }

  return "http://localhost:5188";
}

export const API_BASE = import.meta.env.VITE_API_BASE || resolveDefaultApiBase();

export function apiUrl(path) {
  if (!path) return API_BASE;
  if (/^https?:\/\//i.test(path)) return path;
  return `${API_BASE}${path.startsWith("/") ? path : `/${path}`}`;
}

export function apiOrigin() {
  return API_BASE.replace(/\/+$/, "");
}
