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

function installApiFetchDefaults() {
  if (typeof window === "undefined" || window.__teaApiFetchInstalled) return;

  const nativeFetch = window.fetch.bind(window);
  const targetOrigin = apiOrigin();
  window.fetch = (input, init = {}) => {
    const requestUrl = typeof input === "string" ? input : input?.url;
    const absoluteUrl = new URL(requestUrl || "", window.location.href);
    const nextInit = absoluteUrl.origin === targetOrigin
      ? { credentials: "include", ...init }
      : init;

    return nativeFetch(input, nextInit);
  };
  window.__teaApiFetchInstalled = true;
}

export function apiUrl(path) {
  if (!path) return API_BASE;
  if (/^https?:\/\//i.test(path)) return path;
  return `${API_BASE}${path.startsWith("/") ? path : `/${path}`}`;
}

export function apiOrigin() {
  return API_BASE.replace(/\/+$/, "");
}

installApiFetchDefaults();
