const fixedMemberRoutes = new Set([
  "/",
  "/login",
  "/register",
  "/wechat-bind",
  "/consultation",
  "/online-chat",
  "/products",
  "/records",
  "/search",
  "/therapy-diary",
  "/promotion",
  "/promotion-apply",
  "/commission-records",
  "/settlement-records",
  "/point-records",
  "/invite-code",
  "/wallet",
  "/profile",
  "/address-settings"
]);

export function normalizeMemberPath(pathname) {
  const cleanPath = String(pathname || "/").split(/[?#]/)[0] || "/";
  if (fixedMemberRoutes.has(cleanPath)) return cleanPath;

  if (cleanPath.startsWith("/records/")) {
    const id = cleanPath.slice("/records/".length).trim();
    return id ? `/records/${id}` : "/records";
  }

  if (cleanPath.startsWith("/plan-payment/")) {
    const id = cleanPath.slice("/plan-payment/".length).trim();
    return id ? `/plan-payment/${id}` : "/online-chat";
  }

  if (cleanPath.startsWith("/search-result/")) {
    const id = cleanPath.slice("/search-result/".length).trim();
    return id ? `/search-result/${id}` : "/search";
  }

  if (cleanPath.startsWith("/customer-feedbacks/")) {
    const id = cleanPath.slice("/customer-feedbacks/".length).trim();
    return id ? `/customer-feedbacks/${id}` : "/therapy-diary";
  }

  if (cleanPath.startsWith("/products/")) {
    const id = cleanPath.slice("/products/".length).trim();
    return id ? `/products/${id}` : "/products";
  }

  return "/";
}
