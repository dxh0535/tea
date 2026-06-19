const fixedMemberRoutes = new Set([
  "/",
  "/login",
  "/register",
  "/wechat-bind",
  "/consultation",
  "/online-chat",
  "/classroom",
  "/classroom/my",
  "/wellness-classroom",
  "/products",
  "/seasonal-health",
  "/records",
  "/search",
  "/constitution-test",
  "/my-constitution",
  "/nodule-polyp",
  "/therapy-diary",
  "/customer-feedbacks",
  "/invite-code",
  "/wallet",
  "/profile",
  "/address-settings"
]);

const legacyPromotionRoutes = new Set([
  "/promotion",
  "/promotion-apply",
  "/commission-records",
  "/settlement-records",
  "/point-records"
]);

export function normalizeMemberPath(pathname) {
  const cleanPath = String(pathname || "/").split(/[?#]/)[0] || "/";
  if (legacyPromotionRoutes.has(cleanPath)) return "/profile";
  if (fixedMemberRoutes.has(cleanPath)) return cleanPath;

  if (cleanPath.startsWith("/records/")) {
    const id = cleanPath.slice("/records/".length).trim();
    return id ? `/records/${id}` : "/records";
  }

  if (cleanPath.startsWith("/my-constitution/")) {
    const id = cleanPath.slice("/my-constitution/".length).trim();
    return id ? `/my-constitution/${id}` : "/my-constitution";
  }

  if (cleanPath.startsWith("/plan-payment/")) {
    const id = cleanPath.slice("/plan-payment/".length).trim();
    return id ? `/plan-payment/${id}` : "/online-chat";
  }

  if (cleanPath.startsWith("/search-result/")) {
    const id = cleanPath.slice("/search-result/".length).trim();
    return id ? `/search-result/${id}` : "/search";
  }

  if (cleanPath.startsWith("/nodule-polyp/")) {
    const segments = cleanPath.split("/").filter(Boolean);
    const id = segments[1] || "";
    if (!id) return "/nodule-polyp";
    if (segments[2] === "test") return `/nodule-polyp/${id}/test`;
    if (segments[2] === "result") return `/nodule-polyp/${id}/result`;
    if (segments[2] === "solutions") return `/nodule-polyp/${id}/solutions`;
    return `/nodule-polyp/${id}`;
  }

  if (cleanPath.startsWith("/viscera-diagnosis/")) {
    const id = cleanPath.slice("/viscera-diagnosis/".length).trim();
    return id ? `/viscera-diagnosis/${id}` : "/";
  }

  if (cleanPath.startsWith("/customer-feedbacks/")) {
    const id = cleanPath.slice("/customer-feedbacks/".length).trim();
    return id ? `/customer-feedbacks/${id}` : "/customer-feedbacks";
  }

  if (cleanPath.startsWith("/wellness-classroom/")) {
    const id = cleanPath.slice("/wellness-classroom/".length).trim();
    return id ? `/wellness-classroom/${id}` : "/wellness-classroom";
  }

  if (cleanPath.startsWith("/classroom/category/")) {
    const id = cleanPath.slice("/classroom/category/".length).trim();
    return id ? `/classroom/category/${id}` : "/classroom";
  }

  if (cleanPath.startsWith("/classroom/contents/")) {
    const id = cleanPath.slice("/classroom/contents/".length).trim();
    return id ? `/classroom/contents/${id}` : "/classroom";
  }

  if (cleanPath.startsWith("/classroom/topics/")) {
    const id = cleanPath.slice("/classroom/topics/".length).trim();
    return id ? `/classroom/topics/${id}` : "/classroom";
  }

  if (cleanPath.startsWith("/products/")) {
    const id = cleanPath.slice("/products/".length).trim();
    return id ? `/products/${id}` : "/products";
  }

  if (cleanPath.startsWith("/tea-products/")) {
    const id = cleanPath.slice("/tea-products/".length).trim();
    return id ? `/tea-products/${id}` : "/search";
  }

  if (cleanPath.startsWith("/tea-product-checkout/")) {
    const id = cleanPath.slice("/tea-product-checkout/".length).trim();
    return id ? `/tea-product-checkout/${id}` : "/search";
  }

  if (cleanPath.startsWith("/product-checkout/")) {
    const id = cleanPath.slice("/product-checkout/".length).trim();
    return id ? `/product-checkout/${id}` : "/products";
  }

  return "/";
}
