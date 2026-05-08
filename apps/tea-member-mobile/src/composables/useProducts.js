function formatCurrency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

export function normalizeMemberProduct(raw) {
  return {
    id: raw?.id || raw?.Id || "",
    sku: raw?.sku || raw?.Sku || "",
    name: raw?.name || raw?.Name || "",
    line: raw?.line || raw?.Line || "",
    price: Number(raw?.price || raw?.Price || 0),
    homeRecommendBadge: raw?.homeRecommendBadge || raw?.HomeRecommendBadge || "",
    homeRecommendText: raw?.homeRecommendText || raw?.HomeRecommendText || "",
    suitableFor: raw?.suitableFor || raw?.SuitableFor || "",
    contraindications: raw?.contraindications || raw?.Contraindications || "",
    primaryCategoryName: raw?.primaryCategoryName || raw?.PrimaryCategoryName || "",
    secondaryCategoryName: raw?.secondaryCategoryName || raw?.SecondaryCategoryName || "",
    productRoleLabel: raw?.productRoleLabel || raw?.ProductRoleLabel || "",
    isTeaDrink: Boolean(raw?.isTeaDrink ?? raw?.IsTeaDrink),
    coverImageUrl: raw?.coverImageUrl || raw?.CoverImageUrl || "",
    hasVideo: Boolean(raw?.hasVideo || raw?.HasVideo)
  };
}

export function productPriceLabel(product) {
  const normalized = normalizeMemberProduct(product);
  return normalized.isTeaDrink ? `${formatCurrency(normalized.price)}/天起` : `${formatCurrency(normalized.price)}/份`;
}

export function productMediaUrl(media) {
  return media?.storageUrl || media?.StorageUrl || "";
}

export function productMediaType(media) {
  return media?.mediaType || media?.MediaType || "";
}
