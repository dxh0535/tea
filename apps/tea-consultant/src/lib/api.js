export const API_BASE = import.meta.env.VITE_API_BASE || "http://localhost:5188";

export function apiUrl(path) {
  if (!path) return API_BASE;
  if (/^https?:\/\//i.test(path)) return path;
  return `${API_BASE}${path.startsWith("/") ? path : `/${path}`}`;
}

export function apiOrigin() {
  return API_BASE.replace(/\/+$/, "");
}
