<script setup>
import { computed, onMounted, reactive, ref, watch } from "vue";
import { apiUrl } from "../lib/api";
import CenterToast from "./CenterToast.vue";
import PaginationBar from "./PaginationBar.vue";

const loading = ref(false);
const saving = ref(false);
const feedback = ref("");
const managementData = ref({
  categories: [],
  ingredientMaterials: [],
  products: [],
  stats: { total: 0, primary: 0, addon: 0, homeRecommended: 0 }
});
const pagination = ref({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });

const filters = reactive({
  query: "",
  line: "",
  primaryCategoryId: "",
  secondaryCategoryId: "",
  role: "",
  homeRecommended: ""
});

const dialog = reactive({
  open: false,
  error: ""
});

const productMedia = ref([]);
const mediaLoading = ref(false);
const mediaSaving = ref(false);
const coverInputRef = ref(null);
const galleryInputRef = ref(null);
const videoInputRef = ref(null);
const draggingGalleryMediaId = ref("");

const form = reactive({
  id: "",
  productNumber: "",
  sku: "",
  name: "",
  line: "药膳茶饮",
  price: "",
  baseSalesCount: "",
  sortOrder: "",
  primaryCategoryId: "",
  secondaryCategoryId: "",
  extraSymptomIds: [],
  teaAddonGiftEnabled: false,
  ingredients: [],
  ingredientSearch: "",
  tagsText: "",
  suitableFor: "",
  contraindications: "",
  active: true,
  homeRecommended: false,
  homeRecommendSortOrder: "",
  homeRecommendBadge: "",
  homeRecommendText: ""
});

const lineOptions = [
  { value: "药膳茶饮", label: "药膳茶饮" },
  { value: "24节气茶饮", label: "24节气茶饮" },
  { value: "药膳滋补", label: "药膳滋补" },
  { value: "药膳美食", label: "药膳美食" }
];

function isMallVisibleProduct(product) {
  return product.active && product.line !== "药膳茶饮";
}

async function api(path, options = {}) {
  const response = await fetch(apiUrl(path), {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.message || data.Message || "请求失败");
  }
  return data;
}

function setFeedback(message) {
  feedback.value = message;
  window.setTimeout(() => {
    if (feedback.value === message) feedback.value = "";
  }, 3000);
}

function normalizeCategories(rawCategories) {
  return (rawCategories || []).map((category) => ({
    id: category.id || category.Id,
    name: category.name || category.Name,
    active: typeof (category.active ?? category.Active) === "boolean" ? (category.active ?? category.Active) : true,
    sortOrder: Number(category.sortOrder || category.SortOrder || 0),
    children: (category.children || category.Children || []).map((child) => ({
      id: child.id || child.Id,
      name: child.name || child.Name,
      active: typeof (child.active ?? child.Active) === "boolean" ? (child.active ?? child.Active) : true,
      sortOrder: Number(child.sortOrder || child.SortOrder || 0),
      extraSymptoms: (child.extraSymptoms || child.ExtraSymptoms || []).map((symptom) => ({
        id: symptom.id || symptom.Id,
        name: symptom.name || symptom.Name,
        active: typeof (symptom.active ?? symptom.Active) === "boolean" ? (symptom.active ?? symptom.Active) : true,
        sortOrder: Number(symptom.sortOrder || symptom.SortOrder || 0)
      }))
    }))
  }));
}

function normalizeProducts(rawProducts) {
  return (rawProducts || []).map((product) => ({
    id: product.id || product.Id,
    sku: product.sku || product.Sku || "",
    productNumber: product.productNumber || product.ProductNumber || "",
    name: product.name || product.Name || "",
    line: product.line || product.Line || "",
    price: Number(product.price || product.Price || 0),
    baseSalesCount: Number(product.baseSalesCount ?? product.BaseSalesCount ?? 0),
    sortOrder: Number(product.sortOrder || product.SortOrder || 0),
    primaryCategoryId: product.primaryCategoryId || product.PrimaryCategoryId || "",
    secondaryCategoryId: product.secondaryCategoryId || product.SecondaryCategoryId || "",
    tags: product.tags || product.Tags || [],
    suitableFor: product.suitableFor || product.SuitableFor || "",
    contraindications: product.contraindications || product.Contraindications || "",
    homeRecommended: typeof (product.homeRecommended ?? product.HomeRecommended) === "boolean" ? (product.homeRecommended ?? product.HomeRecommended) : false,
    homeRecommendSortOrder: Number(product.homeRecommendSortOrder || product.HomeRecommendSortOrder || 0),
    homeRecommendBadge: product.homeRecommendBadge || product.HomeRecommendBadge || "",
    homeRecommendText: product.homeRecommendText || product.HomeRecommendText || "",
    active: typeof (product.active ?? product.Active) === "boolean" ? (product.active ?? product.Active) : true,
    teaAddonGiftEnabled: Boolean(product.teaAddonGiftEnabled ?? product.TeaAddonGiftEnabled),
    extraSymptomIds: product.extraSymptomIds || product.ExtraSymptomIds || [],
    extraSymptomNames: product.extraSymptomNames || product.ExtraSymptomNames || [],
    productRole: String(product.productRole || product.ProductRole || "primary").toLowerCase(),
    productRoleLabel: product.productRoleLabel || product.ProductRoleLabel || "主品",
    coverImageUrl: product.coverImageUrl || product.CoverImageUrl || "",
    galleryImageCount: Number(product.galleryImageCount || product.GalleryImageCount || 0),
    hasVideo: Boolean(product.hasVideo || product.HasVideo),
    ingredientCount: Number(product.ingredientCount ?? product.IngredientCount ?? 0),
    ingredients: normalizeIngredients(product.ingredients || product.Ingredients || [])
  }));
}

function normalizeIngredients(rawIngredients) {
  return (rawIngredients || []).map((item, index) => ({
    id: item.id || item.Id || "",
    productId: item.productId || item.ProductId || "",
    materialId: item.materialId || item.MaterialId || "",
    materialName: item.materialName || item.MaterialName || "",
    materialCategory: item.materialCategory || item.MaterialCategory || "",
    materialOfficialSourceBatch: item.materialOfficialSourceBatch || item.MaterialOfficialSourceBatch || "",
    amountGrams: Number(item.amountGrams ?? item.AmountGrams ?? 0),
    unit: item.unit || item.Unit || "g",
    sortOrder: Number(item.sortOrder ?? item.SortOrder ?? index + 1)
  })).sort((left, right) => left.sortOrder - right.sortOrder || left.materialName.localeCompare(right.materialName));
}

function normalizeIngredientMaterials(rawMaterials) {
  return (rawMaterials || []).map((item) => ({
    id: item.id || item.Id || "",
    name: item.name || item.Name || "",
    category: item.category || item.Category || "",
    officialSourceBatch: item.officialSourceBatch || item.OfficialSourceBatch || "",
    active: item.active ?? item.Active ?? true
  }));
}

function normalizeProductMedia(rawMedia) {
  return (rawMedia || []).map((media) => ({
    id: media.id || media.Id,
    productId: media.productId || media.ProductId || "",
    mediaType: media.mediaType || media.MediaType || "",
    mediaTypeLabel: media.mediaTypeLabel || media.MediaTypeLabel || "产品媒体",
    storageUrl: media.storageUrl || media.StorageUrl || "",
    sortOrder: Number(media.sortOrder || media.SortOrder || 0),
    isCover: typeof (media.isCover ?? media.IsCover) === "boolean" ? (media.isCover ?? media.IsCover) : false,
    createdAt: media.createdAt || media.CreatedAt || ""
  }));
}

const categories = computed(() => managementData.value.categories || []);
const ingredientMaterials = computed(() => managementData.value.ingredientMaterials || []);
const products = computed(() => managementData.value.products || []);
const stats = computed(() => managementData.value.stats || { total: 0, primary: 0, addon: 0, homeRecommended: 0 });

const primaryOptions = computed(() => categories.value.filter((item) => item.active));
const filterSecondaryOptions = computed(() => {
  const primary = categories.value.find((item) => item.id === filters.primaryCategoryId);
  return primary?.children || [];
});
const selectedPrimary = computed(() => categories.value.find((item) => item.id === form.primaryCategoryId) || null);
const secondaryOptions = computed(() => selectedPrimary.value?.children || []);
const selectedSecondary = computed(() => secondaryOptions.value.find((item) => item.id === form.secondaryCategoryId) || null);
const extraSymptomOptions = computed(() => selectedSecondary.value?.extraSymptoms || []);
const selectedRole = computed(() => (form.extraSymptomIds.length ? "addon" : "primary"));
const selectedRoleLabel = computed(() => (selectedRole.value === "addon" ? "附品" : "主品"));
const teaAddonGiftAvailable = computed(() => form.line === "药膳茶饮" && selectedRole.value === "addon");
const dialogTitle = computed(() => (form.id ? "编辑产品" : "新增产品"));
const coverMedia = computed(() => productMedia.value.find((item) => item.mediaType === "cover_image") || null);
const galleryMedia = computed(() => productMedia.value.filter((item) => item.mediaType === "gallery_image"));
const videoMedia = computed(() => productMedia.value.find((item) => item.mediaType === "video") || null);
const selectedIngredientMaterialIds = computed(() => new Set(form.ingredients.map((item) => item.materialId)));
const ingredientMaterialOptions = computed(() => {
  const keyword = form.ingredientSearch.trim().toLowerCase();
  return ingredientMaterials.value
    .filter((item) => !selectedIngredientMaterialIds.value.has(item.id))
    .filter((item) => {
      if (!keyword) return true;
      return `${item.name} ${item.category} ${item.officialSourceBatch}`.toLowerCase().includes(keyword);
    });
});

watch(
  () => filters.primaryCategoryId,
  (value) => {
    if (!value) {
      filters.secondaryCategoryId = "";
      return;
    }
    if (!filterSecondaryOptions.value.some((item) => item.id === filters.secondaryCategoryId)) {
      filters.secondaryCategoryId = "";
    }
  }
);

watch(
  () => form.primaryCategoryId,
  (value) => {
    if (!value) {
      form.secondaryCategoryId = "";
      form.extraSymptomIds = [];
      form.teaAddonGiftEnabled = false;
      return;
    }

    if (!secondaryOptions.value.some((item) => item.id === form.secondaryCategoryId)) {
      form.secondaryCategoryId = secondaryOptions.value[0]?.id || "";
    }
  }
);

watch(
  () => form.secondaryCategoryId,
  () => {
    const validIds = new Set(extraSymptomOptions.value.map((item) => item.id));
    form.extraSymptomIds = form.extraSymptomIds.filter((id) => validIds.has(id));
    if (!teaAddonGiftAvailable.value) {
      form.teaAddonGiftEnabled = false;
    }
  }
);

watch(
  () => [form.line, form.extraSymptomIds.length],
  () => {
    if (!teaAddonGiftAvailable.value) {
      form.teaAddonGiftEnabled = false;
    }
  }
);

function currency(value) {
  return `¥${Number(value || 0).toFixed(2)}`;
}

function parseTags(text) {
  return String(text || "")
    .split(/[、，,\n]+/)
    .map((item) => item.trim())
    .filter(Boolean);
}

function getPrimaryName(primaryCategoryId) {
  return categories.value.find((item) => item.id === primaryCategoryId)?.name || "未设置";
}

function getSecondaryName(primaryCategoryId, secondaryCategoryId) {
  const primary = categories.value.find((item) => item.id === primaryCategoryId);
  return primary?.children?.find((item) => item.id === secondaryCategoryId)?.name || "未设置";
}

function productSummary(product) {
  if (product.extraSymptomNames?.length) {
    return product.extraSymptomNames.join("、");
  }
  return "无附加症状";
}

function productSuitableFor(product) {
  return String(product.suitableFor || "").trim() || "未填写";
}

function resetForm() {
  form.id = "";
  form.productNumber = "";
  form.sku = "";
  form.name = "";
  form.line = "药膳茶饮";
  form.price = "";
  form.baseSalesCount = "";
  form.sortOrder = "";
  form.primaryCategoryId = primaryOptions.value[0]?.id || "";
  form.secondaryCategoryId = "";
  form.extraSymptomIds = [];
  form.teaAddonGiftEnabled = false;
  form.ingredients = [];
  form.ingredientSearch = "";
  form.tagsText = "";
  form.suitableFor = "";
  form.contraindications = "";
  form.active = true;
  form.homeRecommended = false;
  form.homeRecommendSortOrder = "";
  form.homeRecommendBadge = "";
  form.homeRecommendText = "";
}

function fillForm(product) {
  form.id = product.id;
  form.productNumber = product.productNumber || "";
  form.sku = product.sku;
  form.name = product.name;
  form.line = product.line || "药膳茶饮";
  form.price = String(product.price || "");
  form.baseSalesCount = String(product.baseSalesCount ?? 0);
  form.sortOrder = String(product.sortOrder || "");
  form.primaryCategoryId = product.primaryCategoryId || "";
  form.secondaryCategoryId = product.secondaryCategoryId || "";
  form.extraSymptomIds = [...(product.extraSymptomIds || [])];
  form.teaAddonGiftEnabled = Boolean(product.teaAddonGiftEnabled);
  form.ingredients = normalizeIngredients(product.ingredients || []);
  form.ingredientSearch = "";
  form.tagsText = (product.tags || []).join("、");
  form.suitableFor = product.suitableFor || "";
  form.contraindications = product.contraindications || "";
  form.active = product.active;
  form.homeRecommended = Boolean(product.homeRecommended);
  form.homeRecommendSortOrder = product.homeRecommendSortOrder ? String(product.homeRecommendSortOrder) : "";
  form.homeRecommendBadge = product.homeRecommendBadge || "";
  form.homeRecommendText = product.homeRecommendText || "";
}

function openCreateDialog() {
  dialog.error = "";
  resetForm();
  productMedia.value = [];
  dialog.open = true;
}

async function openEditDialog(product) {
  dialog.error = "";
  fillForm(product);
  dialog.open = true;
  await loadProductMedia(product.id);
}

function closeDialog() {
  dialog.open = false;
  dialog.error = "";
  productMedia.value = [];
  resetForm();
}

function toggleExtraSymptom(extraSymptomId) {
  if (form.extraSymptomIds.includes(extraSymptomId)) {
    form.extraSymptomIds = form.extraSymptomIds.filter((id) => id !== extraSymptomId);
    return;
  }
  form.extraSymptomIds = [...form.extraSymptomIds, extraSymptomId];
}

function addIngredient(material) {
  if (!material?.id || selectedIngredientMaterialIds.value.has(material.id)) return;
  form.ingredients = [
    ...form.ingredients,
    {
      id: "",
      productId: form.id,
      materialId: material.id,
      materialName: material.name,
      materialCategory: material.category,
      materialOfficialSourceBatch: material.officialSourceBatch,
      amountGrams: "",
      unit: "g",
      sortOrder: form.ingredients.length + 1
    }
  ];
  form.ingredientSearch = "";
}

function removeIngredient(materialId) {
  form.ingredients = form.ingredients
    .filter((item) => item.materialId !== materialId)
    .map((item, index) => ({ ...item, sortOrder: index + 1 }));
}

function moveIngredient(materialId, direction) {
  const currentIndex = form.ingredients.findIndex((item) => item.materialId === materialId);
  const nextIndex = currentIndex + direction;
  if (currentIndex < 0 || nextIndex < 0 || nextIndex >= form.ingredients.length) return;
  const next = [...form.ingredients];
  const [moved] = next.splice(currentIndex, 1);
  next.splice(nextIndex, 0, moved);
  form.ingredients = next.map((item, index) => ({ ...item, sortOrder: index + 1 }));
}

async function refresh() {
  loading.value = true;
  try {
    const params = new URLSearchParams({
      query: filters.query.trim(),
      line: filters.line,
      primaryCategoryId: filters.primaryCategoryId,
      secondaryCategoryId: filters.secondaryCategoryId,
      role: filters.role,
      page: String(pagination.value.page || 1),
      pageSize: String(pagination.value.pageSize || 20)
    });
    if (filters.homeRecommended) {
      params.set("homeRecommended", filters.homeRecommended);
    }

    const result = await api(`/api/admin/products?${params}`);

    managementData.value = {
      categories: normalizeCategories(result.categories || result.Categories || []),
      ingredientMaterials: normalizeIngredientMaterials(result.ingredientMaterials || result.IngredientMaterials || []),
      products: normalizeProducts(result.products || result.Products || []),
      stats: result.stats || result.Stats || { total: 0, primary: 0, addon: 0, homeRecommended: 0 }
    };

    pagination.value = {
      page: Number(result.pagination?.page || result.Pagination?.Page || pagination.value.page || 1),
      pageSize: Number(result.pagination?.pageSize || result.Pagination?.PageSize || pagination.value.pageSize || 20),
      totalCount: Number(result.pagination?.totalCount || result.Pagination?.TotalCount || 0),
      totalPages: Number(result.pagination?.totalPages || result.Pagination?.TotalPages || 0)
    };

    if (!form.id && !form.primaryCategoryId && primaryOptions.value.length) {
      resetForm();
    }
  } catch (error) {
    setFeedback(error.message || "加载产品列表失败。");
  } finally {
    loading.value = false;
  }
}

function handleFilterSearch() {
  pagination.value.page = 1;
  refresh();
}

function changePage(page) {
  pagination.value.page = page;
  refresh();
}

function changePageSize(pageSize) {
  pagination.value.page = 1;
  pagination.value.pageSize = pageSize;
  refresh();
}

async function saveProduct() {
  if (!form.sku.trim() || !form.name.trim()) {
    dialog.error = "请先填写产品 SKU 和产品名称。";
    return;
  }

  if (!form.primaryCategoryId || !form.secondaryCategoryId) {
    dialog.error = "请先配置产品归属的大类和二级分类。";
    return;
  }

  const invalidIngredient = form.ingredients.find((item) => !item.materialId || Number(item.amountGrams || 0) <= 0);
  if (invalidIngredient) {
    dialog.error = "配料克数必须大于0。";
    return;
  }

  const baseSalesCount = form.baseSalesCount === "" ? 0 : Number(form.baseSalesCount);
  if (!Number.isInteger(baseSalesCount) || baseSalesCount < 0 || baseSalesCount > 999999) {
    dialog.error = "基础销售包数必须是0到999999之间的整数。";
    return;
  }

  saving.value = true;
  dialog.error = "";

  try {
    const payload = {
      sku: form.sku,
      name: form.name,
      line: form.line,
      price: Number(form.price || 0),
      baseSalesCount,
      sortOrder: form.sortOrder ? Number(form.sortOrder) : null,
      primaryCategoryId: form.primaryCategoryId,
      secondaryCategoryId: form.secondaryCategoryId,
      extraSymptomIds: form.extraSymptomIds,
      teaAddonGiftEnabled: teaAddonGiftAvailable.value ? Boolean(form.teaAddonGiftEnabled) : false,
      ingredients: form.ingredients.map((item, index) => ({
        materialId: item.materialId,
        amountGrams: Number(item.amountGrams || 0),
        sortOrder: index + 1
      })),
      tags: parseTags(form.tagsText),
      suitableFor: form.suitableFor,
      contraindications: form.contraindications,
      active: form.active,
      homeRecommended: form.homeRecommended,
      homeRecommendSortOrder: form.homeRecommendSortOrder ? Number(form.homeRecommendSortOrder) : null,
      homeRecommendBadge: form.homeRecommendBadge,
      homeRecommendText: form.homeRecommendText
    };

    if (form.id) {
      const result = await api(`/api/admin/products/${form.id}`, {
        method: "PUT",
        body: JSON.stringify(payload)
      });
      const updated = normalizeProducts([result.product || result.Product || {}])[0];
      fillForm(updated);
      setFeedback("产品已更新。");
      await refresh();
      await loadProductMedia(form.id);
    } else {
      const result = await api("/api/admin/products", {
        method: "POST",
        body: JSON.stringify(payload)
      });
      const created = normalizeProducts([result.product || result.Product || {}])[0];
      fillForm(created);
      setFeedback("产品已新增，请继续上传图片或视频。");
      await refresh();
      await loadProductMedia(created.id);
    }
  } catch (error) {
    dialog.error = error.message || "保存产品失败。";
  } finally {
    saving.value = false;
  }
}

async function loadProductMedia(productId) {
  if (!productId) {
    productMedia.value = [];
    return;
  }

  mediaLoading.value = true;
  try {
    const result = await api(`/api/admin/products/${productId}/media`);
    productMedia.value = normalizeProductMedia(result.media || result.Media || []);
  } catch (error) {
    dialog.error = error.message || "加载产品媒体失败。";
  } finally {
    mediaLoading.value = false;
  }
}

function triggerMediaPicker(type) {
  if (!form.id) {
    dialog.error = "请先保存产品基础信息，再上传图片或视频。";
    return;
  }

  const input = type === "cover" ? coverInputRef.value : type === "gallery" ? galleryInputRef.value : videoInputRef.value;
  input?.click();
}

function fileToDataUrl(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result || ""));
    reader.onerror = () => reject(new Error("读取文件失败。"));
    reader.readAsDataURL(file);
  });
}

async function uploadProductMedia(files, mediaType, inputElement) {
  if (!form.id || !files?.length) {
    if (inputElement) inputElement.value = "";
    return;
  }

  mediaSaving.value = true;
  dialog.error = "";

  try {
    const queue = mediaType === "video" ? [files[0]] : Array.from(files);
    for (const file of queue) {
      const dataUrl = await fileToDataUrl(file);
      await api(`/api/admin/products/${form.id}/media`, {
        method: "POST",
        body: JSON.stringify({
          mediaType,
          dataUrl
        })
      });
    }

    await loadProductMedia(form.id);
    await refresh();
    setFeedback(mediaType === "video" ? "产品视频已上传。" : "产品图片已上传。");
  } catch (error) {
    dialog.error = error.message || "上传产品媒体失败。";
  } finally {
    mediaSaving.value = false;
    if (inputElement) inputElement.value = "";
  }
}

async function handleCoverSelected(event) {
  await uploadProductMedia(event.target.files, "cover_image", event.target);
}

async function handleGallerySelected(event) {
  await uploadProductMedia(event.target.files, "gallery_image", event.target);
}

async function handleVideoSelected(event) {
  await uploadProductMedia(event.target.files, "video", event.target);
}

async function deleteProductMediaItem(media) {
  mediaSaving.value = true;
  dialog.error = "";
  try {
    await api(`/api/admin/product-media/${media.id}`, {
      method: "DELETE"
    });
    await loadProductMedia(form.id);
    await refresh();
    setFeedback("产品媒体已删除。");
  } catch (error) {
    dialog.error = error.message || "删除产品媒体失败。";
  } finally {
    mediaSaving.value = false;
  }
}

async function setCoverMediaItem(media) {
  mediaSaving.value = true;
  dialog.error = "";
  try {
    await api(`/api/admin/product-media/${media.id}/set-cover`, {
      method: "POST",
      body: JSON.stringify({})
    });
    await loadProductMedia(form.id);
    await refresh();
    setFeedback("产品主图已更新。");
  } catch (error) {
    dialog.error = error.message || "设置主图失败。";
  } finally {
    mediaSaving.value = false;
  }
}

async function persistGalleryOrder() {
  if (!form.id || !galleryMedia.value.length) {
    return;
  }

  mediaSaving.value = true;
  dialog.error = "";
  try {
    const result = await api(`/api/admin/products/${form.id}/media/reorder`, {
      method: "POST",
      body: JSON.stringify({
        mediaIds: galleryMedia.value.map((item) => item.id)
      })
    });
    productMedia.value = normalizeProductMedia(result.media || result.Media || []);
    await refresh();
    setFeedback("辅图顺序已更新。");
  } catch (error) {
    dialog.error = error.message || "保存辅图顺序失败。";
    await loadProductMedia(form.id);
  } finally {
    mediaSaving.value = false;
  }
}

function handleGalleryDragStart(media) {
  draggingGalleryMediaId.value = media.id;
}

async function handleGalleryDrop(targetMedia) {
  const sourceId = draggingGalleryMediaId.value;
  draggingGalleryMediaId.value = "";
  if (!sourceId || sourceId === targetMedia.id) {
    return;
  }

  const reordered = [...productMedia.value];
  const sourceIndex = reordered.findIndex((item) => item.id === sourceId);
  const targetIndex = reordered.findIndex((item) => item.id === targetMedia.id);
  if (sourceIndex < 0 || targetIndex < 0) {
    return;
  }

  const [moved] = reordered.splice(sourceIndex, 1);
  reordered.splice(targetIndex, 0, moved);
  productMedia.value = reordered.map((item, index) => ({
    ...item,
    sortOrder: index + 1
  }));

  await persistGalleryOrder();
}

function handleGalleryDragEnd() {
  draggingGalleryMediaId.value = "";
}

async function toggleProduct(product) {
  saving.value = true;
  try {
    await api(`/api/admin/products/${product.id}/toggle`, {
      method: "POST",
      body: JSON.stringify({ active: !product.active })
    });
    setFeedback(product.active ? "产品已停用。" : "产品已启用。");
    await refresh();
  } catch (error) {
    setFeedback(error.message || "切换产品状态失败。");
  } finally {
    saving.value = false;
  }
}

async function deleteProduct(product) {
  if (!product?.id) return;
  const confirmed = window.confirm(`确认删除产品「${product.name}」吗？删除后不可恢复；已被历史方案使用的产品将无法删除。`);
  if (!confirmed) return;

  saving.value = true;
  try {
    await api(`/api/admin/products/${product.id}`, {
      method: "DELETE"
    });
    if (form.id === product.id) {
      closeDialog();
    }
    setFeedback("产品已删除。");
    await refresh();
  } catch (error) {
    setFeedback(error.message || "删除产品失败。");
  } finally {
    saving.value = false;
  }
}

onMounted(async () => {
  await refresh();
  if (!form.primaryCategoryId && primaryOptions.value.length) {
    resetForm();
  }
});
</script>

<template>
  <div class="product-management-page">
    <section class="hero-card">
      <div class="hero-copy">
        <div class="hero-kicker">产品库与病症归属</div>
        <h2>产品管理</h2>
        <p>这里维护主品、附品、病症归属与推荐基础数据。列表改成一行一个产品，方便运营快速扫读和就近操作。</p>
      </div>

      <div class="hero-actions">
        <button class="ghost" :disabled="loading" @click="handleFilterSearch">{{ loading ? "刷新中..." : "刷新产品" }}</button>
        <button class="primary" :disabled="saving" @click="openCreateDialog">新增产品</button>
      </div>

      <div class="filters-card">
        <input v-model="filters.query" placeholder="搜索产品名称、产品编号或 SKU" />
        <select v-model="filters.line">
          <option value="">全部产品线</option>
          <option v-for="item in lineOptions" :key="item.value" :value="item.value">{{ item.label }}</option>
        </select>
        <select v-model="filters.primaryCategoryId">
          <option value="">全部调理大类</option>
          <option v-for="item in primaryOptions" :key="item.id" :value="item.id">{{ item.name }}</option>
        </select>
        <select v-model="filters.secondaryCategoryId">
          <option value="">全部二级分类</option>
          <option v-for="item in filterSecondaryOptions" :key="item.id" :value="item.id">{{ item.name }}</option>
        </select>
        <select v-model="filters.role">
          <option value="">全部角色</option>
          <option value="primary">主品</option>
          <option value="addon">附品</option>
        </select>
        <select v-model="filters.homeRecommended">
          <option value="">全部推荐状态</option>
          <option value="true">只看首页推荐</option>
          <option value="false">非首页推荐</option>
        </select>
        <button class="primary compact" :disabled="loading" @click="handleFilterSearch">应用筛选</button>
      </div>

    </section>

    <section class="stats-grid">
      <article class="stat-card">
        <span>产品总数</span>
        <strong>{{ stats.total }}</strong>
      </article>
      <article class="stat-card">
        <span>主品</span>
        <strong>{{ stats.primary }}</strong>
      </article>
      <article class="stat-card">
        <span>附品</span>
        <strong>{{ stats.addon }}</strong>
      </article>
      <article class="stat-card">
        <span>首页推荐</span>
        <strong>{{ stats.homeRecommended || stats.HomeRecommended || 0 }}</strong>
      </article>
    </section>

    <section class="panel-card list-panel">
      <div class="panel-head">
        <div>
          <div class="panel-kicker">产品列表</div>
          <h3>病症归属产品</h3>
        </div>
        <span class="status-chip">{{ Number(pagination.totalCount || products.length) }} 个产品</span>
      </div>

      <div v-if="products.length" class="product-row-list">
        <article v-for="product in products" :key="product.id" class="product-row-card" :class="{ inactive: !product.active }">
          <div class="product-media-summary">
            <div class="cover-thumb" :class="{ empty: !product.coverImageUrl }">
              <img v-if="product.coverImageUrl" :src="product.coverImageUrl" :alt="product.name" />
              <span v-else>暂无主图</span>
            </div>
            <span v-if="product.hasVideo" class="status-chip video">视频</span>
          </div>

          <div class="product-main">
            <div class="product-title-row">
              <h4>{{ product.name }}</h4>
              <span class="status-chip" :class="{ addon: product.productRole === 'addon' }">{{ product.productRoleLabel }}</span>
              <span v-if="product.teaAddonGiftEnabled && product.line === '药膳茶饮' && product.productRole === 'addon'" class="status-chip recommend">附品免费</span>
              <span class="status-chip soft">{{ product.active ? "启用中" : "已停用" }}</span>
              <span class="status-chip" :class="{ recommend: isMallVisibleProduct(product) }">
                {{ isMallVisibleProduct(product) ? "商城可见" : product.line === "药膳茶饮" ? "仅定制" : "商城隐藏" }}
              </span>
              <span v-if="product.homeRecommended" class="status-chip recommend">{{ product.homeRecommendBadge || "首页推荐" }}</span>
            </div>
            <div class="product-sub-row">
              编号 {{ product.productNumber || "--" }} · SKU {{ product.sku || "--" }} · {{ product.line || "未分类" }}
              · 基础销量 {{ product.baseSalesCount || 0 }} 包
              <template v-if="product.ingredientCount"> · 配料 {{ product.ingredientCount }} 项</template>
              <template v-if="product.galleryImageCount"> · {{ product.galleryImageCount }} 张辅图</template>
              <template v-if="product.homeRecommended"> · 推荐排序 {{ product.homeRecommendSortOrder || 999 }}</template>
            </div>
          </div>

          <div class="product-syndrome">
            <div class="info-line"><span>调理大类</span><strong>{{ getPrimaryName(product.primaryCategoryId) }}</strong></div>
            <div class="info-line"><span>二级分类</span><strong>{{ getSecondaryName(product.primaryCategoryId, product.secondaryCategoryId) }}</strong></div>
            <div class="info-line"><span>附加症状</span><strong>{{ productSummary(product) }}</strong></div>
          </div>

          <div class="product-suitable">
            <div class="info-line"><span>适配说明</span><strong>{{ productSuitableFor(product) }}</strong></div>
            <div class="info-line" v-if="product.homeRecommended"><span>推荐语</span><strong>{{ product.homeRecommendText || "未填写" }}</strong></div>
            <div class="info-line"><span>排序</span><strong>{{ product.sortOrder || "--" }}</strong></div>
          </div>

          <div class="product-price-action">
            <div class="price-box">
              <span>产品价格</span>
              <strong>{{ currency(product.price) }}</strong>
            </div>
            <div class="row-actions">
              <button class="ghost compact" :disabled="saving" @click="openEditDialog(product)">编辑</button>
              <button class="ghost compact" :disabled="saving" @click="toggleProduct(product)">
                {{ product.active ? "停用" : "启用" }}
              </button>
              <button class="ghost danger compact" :disabled="saving" @click="deleteProduct(product)">删除</button>
            </div>
          </div>
        </article>
      </div>

      <div v-else class="empty-box">暂无产品数据</div>

      <PaginationBar
        :page="pagination.page"
        :page-size="pagination.pageSize"
        :total-count="pagination.totalCount"
        :total-pages="pagination.totalPages"
        @change-page="changePage"
        @change-page-size="changePageSize"
      />
    </section>

    <div v-if="dialog.open" class="dialog-mask" @click.self="closeDialog">
      <section class="dialog-card">
        <div class="dialog-head">
          <div>
            <div class="panel-kicker">产品表单</div>
            <h3>{{ dialogTitle }}</h3>
          </div>
          <span class="status-chip" :class="{ addon: selectedRole === 'addon' }">{{ selectedRoleLabel }}</span>
        </div>

        <div class="dialog-grid">
          <label>
            产品编号
            <input :value="form.productNumber || '保存后自动生成'" readonly class="readonly-input" />
          </label>
          <label>
            产品 SKU
            <input v-model="form.sku" placeholder="例如 TY001" />
          </label>
          <label>
            产品名称
            <input v-model="form.name" placeholder="例如 清润茶饮1号" />
          </label>
          <label>
            产品线
            <select v-model="form.line">
              <option v-for="item in lineOptions" :key="item.value" :value="item.value">{{ item.label }}</option>
            </select>
          </label>
          <label>
            售价
            <input v-model="form.price" type="number" min="0.01" step="0.01" placeholder="39.00" />
          </label>
          <label>
            基础销售包数
            <input v-model="form.baseSalesCount" type="number" min="0" max="999999" step="1" placeholder="默认 0" />
          </label>
          <label>
            调理大类
            <select v-model="form.primaryCategoryId">
              <option value="">请选择调理大类</option>
              <option v-for="item in primaryOptions" :key="item.id" :value="item.id">{{ item.name }}</option>
            </select>
          </label>
          <label>
            二级分类
            <select v-model="form.secondaryCategoryId">
              <option value="">请选择二级分类</option>
              <option v-for="item in secondaryOptions" :key="item.id" :value="item.id">{{ item.name }}</option>
            </select>
          </label>
          <label>
            排序
            <input v-model="form.sortOrder" type="number" min="1" placeholder="自动递增" />
          </label>
          <label>
            状态
            <select v-model="form.active">
              <option :value="true">启用</option>
              <option :value="false">停用</option>
            </select>
          </label>
        </div>

        <div class="nested-card">
          <div class="nested-head">
            <div>
              <div class="panel-kicker">附加症状</div>
              <strong>可不选、可多选</strong>
            </div>
            <span class="hint-text">选择后自动按附品处理，并在顾问端推荐时排在主品后面。</span>
          </div>

          <div class="chip-row selector-row">
            <button
              v-for="symptom in extraSymptomOptions"
              :key="symptom.id"
              type="button"
              :class="['chip selector-chip', { active: form.extraSymptomIds.includes(symptom.id) }]"
              @click="toggleExtraSymptom(symptom.id)"
            >
              {{ symptom.name }}
            </button>
            <div v-if="!extraSymptomOptions.length" class="empty-inline">请先选择二级分类</div>
          </div>

          <label v-if="teaAddonGiftAvailable" class="check-line gift-toggle-line">
            <input v-model="form.teaAddonGiftEnabled" type="checkbox" />
            此附加产品免费赠送
          </label>
        </div>

        <div class="nested-card">
          <div class="nested-head">
            <div>
              <div class="panel-kicker">首页推荐</div>
              <strong>会员端首页运营位</strong>
            </div>
            <span class="hint-text">勾选后会展示在会员端首页推荐产品模块。</span>
          </div>

          <label class="check-line">
            <input v-model="form.homeRecommended" type="checkbox" />
            设置为首页推荐产品
          </label>

          <div class="dialog-grid compact-grid">
            <label>
              推荐排序
              <input v-model="form.homeRecommendSortOrder" type="number" min="1" placeholder="默认 999" />
            </label>
            <label>
              推荐标签
              <input v-model="form.homeRecommendBadge" maxlength="30" placeholder="例如 热推 / 新品 / 调理推荐" />
            </label>
          </div>

          <label>
            推荐语
            <input v-model="form.homeRecommendText" maxlength="120" placeholder="例如：适合睡眠养护人群" />
          </label>
        </div>

        <div class="nested-card ingredient-card">
          <div class="nested-head">
            <div>
              <div class="panel-kicker">保密配料</div>
              <strong>药食同源材料与单份克数</strong>
            </div>
            <span class="hint-text">仅后台展示，单位固定为 g，后续用于配料员打印。</span>
          </div>

          <div class="ingredient-picker">
            <input v-model="form.ingredientSearch" type="search" placeholder="输入材料名称、分类或批次，下面列表自动筛选" />
          </div>

          <div v-if="ingredientMaterialOptions.length" class="ingredient-material-list">
            <button
              v-for="material in ingredientMaterialOptions"
              :key="material.id"
              type="button"
              class="ingredient-material-option"
              @click="addIngredient(material)"
            >
              <strong>{{ material.name }}</strong>
              <span>{{ material.category || "未分类" }} · {{ material.officialSourceBatch || "未标注批次" }}</span>
              <em v-if="!material.active">已停用</em>
            </button>
          </div>
          <div v-else class="empty-inline">没有匹配的可添加材料</div>

          <div v-if="form.ingredients.length" class="ingredient-list">
            <article v-for="(ingredient, index) in form.ingredients" :key="ingredient.materialId" class="ingredient-row">
              <div>
                <strong>{{ ingredient.materialName || ingredient.materialId }}</strong>
                <span class="hint-text">
                  {{ ingredient.materialCategory || "材料" }} · {{ ingredient.materialOfficialSourceBatch || "已绑定材料" }}
                </span>
              </div>
              <label class="amount-field">
                <input v-model="ingredient.amountGrams" type="number" min="0.001" step="0.001" placeholder="0.000" />
                <span>g</span>
              </label>
              <div class="ingredient-actions">
                <button type="button" class="ghost compact" :disabled="index === 0" @click="moveIngredient(ingredient.materialId, -1)">上移</button>
                <button type="button" class="ghost compact" :disabled="index === form.ingredients.length - 1" @click="moveIngredient(ingredient.materialId, 1)">下移</button>
                <button type="button" class="ghost danger compact" @click="removeIngredient(ingredient.materialId)">删除</button>
              </div>
            </article>
          </div>
          <div v-else class="empty-inline">暂未配置配料</div>
        </div>

        <div class="nested-card media-card">
          <div class="nested-head">
            <div>
              <div class="panel-kicker">产品媒体</div>
              <strong>主图、辅图与视频</strong>
            </div>
            <span class="hint-text">
              {{ form.id ? "主图 1 张、辅图多张、视频 1 个。优先上传到七牛，失败自动回退本地。" : "请先保存产品基础信息，再上传主图、辅图和视频。" }}
            </span>
          </div>

          <input ref="coverInputRef" type="file" accept="image/*" class="file-input-hidden" @change="handleCoverSelected" />
          <input ref="galleryInputRef" type="file" accept="image/*" multiple class="file-input-hidden" @change="handleGallerySelected" />
          <input ref="videoInputRef" type="file" accept="video/*" class="file-input-hidden" @change="handleVideoSelected" />

          <div class="media-toolbar">
            <button type="button" class="ghost compact" :disabled="mediaSaving || !form.id" @click="triggerMediaPicker('cover')">上传主图</button>
            <button type="button" class="ghost compact" :disabled="mediaSaving || !form.id" @click="triggerMediaPicker('gallery')">上传辅图</button>
            <button type="button" class="ghost compact" :disabled="mediaSaving || !form.id" @click="triggerMediaPicker('video')">上传视频</button>
          </div>

          <div v-if="mediaLoading" class="empty-inline">产品媒体加载中...</div>
          <div v-else class="media-groups">
            <div class="media-section">
              <div class="media-section-head">
                <strong>主图</strong>
                <span class="hint-text">列表默认展示主图缩略图</span>
              </div>
              <div v-if="coverMedia" class="media-preview-card">
                <div class="media-image-preview">
                  <img :src="coverMedia.storageUrl" alt="产品主图" />
                </div>
                <div class="media-preview-actions">
                  <span class="status-chip">当前主图</span>
                  <button type="button" class="ghost compact" :disabled="mediaSaving" @click="deleteProductMediaItem(coverMedia)">删除</button>
                </div>
              </div>
              <div v-else class="empty-inline">暂无主图</div>
            </div>

            <div class="media-section">
              <div class="media-section-head">
                <strong>辅图</strong>
                <span class="hint-text">可上传多张，必要时可设为主图</span>
              </div>
              <div v-if="galleryMedia.length" class="media-gallery-grid">
                <article
                  v-for="media in galleryMedia"
                  :key="media.id"
                  class="media-gallery-item"
                  :class="{ dragging: draggingGalleryMediaId === media.id }"
                  draggable="true"
                  @dragstart="handleGalleryDragStart(media)"
                  @dragover.prevent
                  @drop="handleGalleryDrop(media)"
                  @dragend="handleGalleryDragEnd"
                >
                  <div class="media-image-preview">
                    <img :src="media.storageUrl" alt="产品辅图" />
                  </div>
                  <div class="media-gallery-meta">
                    <span class="drag-hint">拖拽排序</span>
                    <span class="hint-text">第 {{ media.sortOrder }} 位</span>
                  </div>
                  <div class="media-preview-actions">
                    <button type="button" class="ghost compact" :disabled="mediaSaving" @click="setCoverMediaItem(media)">设为主图</button>
                    <button type="button" class="ghost compact" :disabled="mediaSaving" @click="deleteProductMediaItem(media)">删除</button>
                  </div>
                </article>
              </div>
              <div v-else class="empty-inline">暂无辅图</div>
            </div>

            <div class="media-section">
              <div class="media-section-head">
                <strong>视频</strong>
                <span class="hint-text">列表仅显示视频标记，不直接播放</span>
              </div>
              <div v-if="videoMedia" class="media-preview-card video">
                <video :src="videoMedia.storageUrl" controls preload="metadata"></video>
                <div class="media-preview-actions">
                  <span class="status-chip video">视频已上传</span>
                  <button type="button" class="ghost compact" :disabled="mediaSaving" @click="deleteProductMediaItem(videoMedia)">删除</button>
                </div>
              </div>
              <div v-else class="empty-inline">暂无视频</div>
            </div>
          </div>
        </div>

        <label>
          功效标签
          <input v-model="form.tagsText" placeholder="多个标签可用顿号、逗号或换行分隔" />
        </label>

        <label>
          适配说明
          <textarea v-model="form.suitableFor" placeholder="例如：适合脾胃调理、轻养修复、日常调理"></textarea>
        </label>

        <label>
          禁忌说明
          <textarea v-model="form.contraindications" placeholder="例如：孕期慎用、特殊疾病人群需先咨询"></textarea>
        </label>

        <div v-if="dialog.error" class="error-box">{{ dialog.error }}</div>

        <div class="dialog-actions">
          <button class="ghost" :disabled="saving" @click="closeDialog">取消</button>
          <button class="primary" :disabled="saving" @click="saveProduct">{{ saving ? "保存中..." : "保存产品" }}</button>
        </div>
      </section>
    </div>

    <CenterToast :message="feedback" />
  </div>
</template>

<style scoped>
.product-management-page {
  display: grid;
  gap: 22px;
}

.hero-card,
.panel-card,
.dialog-card {
  border-radius: 30px;
  background: rgba(255, 255, 255, 0.95);
  border: 1px solid rgba(148, 163, 184, 0.16);
  box-shadow: 0 24px 50px rgba(15, 23, 42, 0.08);
}

.hero-card,
.panel-card {
  padding: 28px;
}

.hero-card,
.hero-copy,
.filters-card,
.stats-grid,
.product-row-list,
.dialog-grid,
.dialog-actions {
  display: grid;
  gap: 16px;
}

.hero-card {
  gap: 22px;
}

.hero-copy {
  gap: 10px;
}

.hero-kicker,
.panel-kicker {
  font-size: 13px;
  font-weight: 700;
  color: #0f8f79;
  letter-spacing: 0.08em;
}

.hero-copy h2,
.panel-head h3,
.dialog-head h3 {
  margin: 0;
  font-size: 42px;
  line-height: 1;
  color: #10233f;
}

.hero-copy p,
.hint-text {
  margin: 0;
  font-size: 16px;
  line-height: 1.7;
  color: #64748b;
}

.hero-actions,
.panel-head,
.dialog-head,
.nested-head,
.product-title-row,
.info-line,
.product-price-action,
.row-actions,
.dialog-mask {
  display: flex;
}

.hero-actions,
.panel-head,
.dialog-head,
.nested-head,
.product-title-row,
.info-line,
.product-price-action {
  justify-content: space-between;
  gap: 16px;
}

.hero-actions {
  justify-content: flex-end;
}

.filters-card {
  grid-template-columns: minmax(240px, 1.8fr) repeat(5, minmax(150px, 1fr)) auto;
  align-items: center;
}

.stats-grid {
  grid-template-columns: repeat(4, minmax(0, 1fr));
}

.stat-card,
.nested-card,
.product-row-card {
  border-radius: 26px;
  border: 1px solid rgba(148, 163, 184, 0.16);
}

.stat-card {
  padding: 20px 22px;
  background: linear-gradient(145deg, rgba(248, 250, 252, 0.98), rgba(241, 245, 249, 0.96));
  display: grid;
  gap: 8px;
}

.stat-card span,
.price-box span,
.info-line span {
  font-size: 14px;
  color: #64748b;
}

.stat-card strong,
.price-box strong {
  font-size: 30px;
  color: #10233f;
}

.product-row-list {
  gap: 14px;
}

.product-row-card {
  padding: 22px 24px;
  background: linear-gradient(145deg, rgba(248, 250, 252, 0.92), rgba(255, 255, 255, 0.98));
  display: grid;
  grid-template-columns: 132px minmax(240px, 1.05fr) minmax(250px, 0.92fr) minmax(220px, 0.82fr) minmax(200px, 0.62fr);
  align-items: center;
  gap: 18px;
  transition: transform 0.18s ease, box-shadow 0.18s ease, border-color 0.18s ease;
}

.product-row-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 18px 30px rgba(15, 23, 42, 0.08);
  border-color: rgba(15, 143, 121, 0.24);
}

.product-row-card.inactive {
  opacity: 0.72;
}

.product-main,
.product-syndrome,
.product-suitable,
.price-box {
  display: grid;
  gap: 10px;
}

.product-media-summary,
.media-toolbar,
.media-preview-actions,
.media-section-head {
  display: flex;
}

.product-media-summary,
.media-preview-actions {
  flex-direction: column;
  gap: 10px;
}

.media-toolbar,
.media-section-head {
  justify-content: space-between;
  gap: 12px;
  align-items: center;
}

.cover-thumb,
.media-image-preview {
  overflow: hidden;
  border-radius: 22px;
  background: rgba(241, 245, 249, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
}

.cover-thumb {
  width: 132px;
  height: 100px;
  display: grid;
  place-items: center;
  color: #64748b;
  font-size: 13px;
  font-weight: 700;
}

.cover-thumb.empty {
  border-style: dashed;
}

.cover-thumb img,
.media-image-preview img,
.media-preview-card video {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
}

.product-main h4 {
  margin: 0;
  font-size: 26px;
  color: #10233f;
}

.product-sub-row {
  font-size: 14px;
  color: #64748b;
}

.product-title-row {
  align-items: center;
  justify-content: flex-start;
  flex-wrap: wrap;
}

.status-chip,
.chip {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  border-radius: 999px;
  font-size: 13px;
  font-weight: 800;
  padding: 8px 14px;
}

.status-chip {
  background: rgba(15, 143, 121, 0.12);
  color: #0f8f79;
}

.status-chip.soft {
  background: rgba(241, 245, 249, 0.94);
  color: #475569;
}

.status-chip.video {
  background: rgba(59, 130, 246, 0.12);
  color: #2563eb;
}

.status-chip.recommend {
  background: rgba(250, 204, 21, 0.18);
  color: #a16207;
}

.status-chip.addon,
.chip.active {
  background: rgba(221, 107, 32, 0.14);
  color: #b45309;
}

.check-line {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  min-height: auto;
  padding: 0;
  color: #10233f;
  font-weight: 800;
}

.check-line input {
  width: 18px;
  height: 18px;
  accent-color: #0f8f79;
}

.compact-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.info-line {
  align-items: baseline;
  gap: 12px;
}

.info-line strong {
  flex: 1;
  font-size: 15px;
  font-weight: 700;
  color: #10233f;
  line-height: 1.5;
}

.product-price-action {
  align-items: center;
}

.price-box {
  justify-items: end;
  text-align: right;
}

.row-actions {
  gap: 10px;
  justify-content: flex-end;
}

.nested-card {
  padding: 18px;
  background: linear-gradient(145deg, rgba(248, 250, 252, 0.98), rgba(241, 245, 249, 0.96));
  display: grid;
  gap: 14px;
}

.media-card,
.media-groups,
.media-section,
.media-preview-card,
.media-gallery-item,
.media-gallery-meta,
.ingredient-card,
.ingredient-list {
  display: grid;
  gap: 14px;
}

.ingredient-picker {
  display: grid;
  grid-template-columns: 1fr;
}

.ingredient-material-list {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(168px, 1fr));
  gap: 10px;
  max-height: 260px;
  overflow: auto;
  padding: 10px;
  border-radius: 18px;
  border: 1px solid rgba(148, 163, 184, 0.18);
  background: rgba(255, 255, 255, 0.72);
}

.ingredient-material-option {
  position: relative;
  display: grid;
  gap: 5px;
  min-height: 72px;
  padding: 12px;
  border-radius: 16px;
  border: 1px solid rgba(148, 163, 184, 0.18);
  background: rgba(255, 255, 255, 0.92);
  color: #10233f;
  text-align: left;
  cursor: pointer;
  transition: border-color 0.2s ease, box-shadow 0.2s ease, transform 0.2s ease;
}

.ingredient-material-option:hover {
  transform: translateY(-1px);
  border-color: rgba(20, 184, 166, 0.42);
  box-shadow: 0 12px 28px rgba(15, 118, 110, 0.12);
}

.ingredient-material-option strong {
  font-size: 15px;
}

.ingredient-material-option span {
  color: #64748b;
  font-size: 12px;
  line-height: 1.45;
}

.ingredient-material-option em {
  position: absolute;
  top: 8px;
  right: 8px;
  padding: 2px 7px;
  border-radius: 999px;
  background: rgba(245, 158, 11, 0.12);
  color: #b45309;
  font-size: 11px;
  font-style: normal;
  font-weight: 900;
}

.ingredient-row {
  display: grid;
  grid-template-columns: minmax(240px, 1fr) 180px auto;
  gap: 12px;
  align-items: center;
  padding: 14px;
  border-radius: 18px;
  border: 1px solid rgba(148, 163, 184, 0.16);
  background: rgba(255, 255, 255, 0.86);
}

.ingredient-row > div:first-child {
  display: grid;
  gap: 4px;
}

.ingredient-row strong {
  color: #10233f;
  font-size: 16px;
}

.amount-field {
  position: relative;
}

.amount-field input {
  padding-right: 42px;
}

.amount-field span {
  position: absolute;
  right: 14px;
  bottom: 14px;
  color: #64748b;
  font-weight: 900;
}

.ingredient-actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 8px;
}

.media-groups {
  gap: 18px;
}

.media-section {
  padding: 18px;
  border-radius: 22px;
  border: 1px solid rgba(148, 163, 184, 0.16);
  background: rgba(255, 255, 255, 0.82);
  min-height: 320px;
  align-content: start;
}

.media-gallery-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(160px, 1fr));
  gap: 14px;
  align-content: start;
}

.media-gallery-item {
  padding: 12px;
  border-radius: 20px;
  background: rgba(248, 250, 252, 0.92);
  border: 1px solid rgba(148, 163, 184, 0.16);
  cursor: grab;
  transition: transform 0.18s ease, border-color 0.18s ease, box-shadow 0.18s ease, opacity 0.18s ease;
}

.media-gallery-item:hover {
  transform: translateY(-1px);
  border-color: rgba(15, 143, 121, 0.22);
  box-shadow: 0 14px 26px rgba(15, 23, 42, 0.08);
}

.media-gallery-item.dragging {
  opacity: 0.6;
  transform: scale(0.98);
}

.media-image-preview {
  min-height: 160px;
}

.media-preview-card {
  align-content: start;
  min-height: 220px;
}

.media-section:first-child .media-preview-card {
  justify-items: start;
}

.media-section:first-child .media-image-preview {
  width: min(280px, 100%);
  min-height: 180px;
}

.media-gallery-meta {
  gap: 6px;
}

.drag-hint {
  font-size: 13px;
  font-weight: 800;
  color: #0f8f79;
}

.media-preview-card.video video {
  min-height: 180px;
  border-radius: 22px;
  overflow: hidden;
}

.file-input-hidden {
  display: none;
}

.nested-head {
  align-items: flex-start;
}

label {
  display: grid;
  gap: 8px;
  font-size: 14px;
  font-weight: 700;
  color: #334155;
}

input,
select,
textarea,
button {
  font: inherit;
}

input,
select,
textarea {
  border-radius: 18px;
  border: 1px solid rgba(148, 163, 184, 0.22);
  background: rgba(255, 255, 255, 0.95);
  color: #10233f;
  padding: 14px 16px;
  outline: none;
  transition: border-color 0.18s ease, box-shadow 0.18s ease;
}

input:focus,
select:focus,
textarea:focus {
  border-color: rgba(15, 143, 121, 0.32);
  box-shadow: 0 0 0 4px rgba(15, 143, 121, 0.08);
}

.readonly-input {
  background: rgba(241, 245, 249, 0.86);
  color: #64748b;
  cursor: default;
}

textarea {
  min-height: 108px;
  resize: vertical;
}

button {
  border: none;
  cursor: pointer;
  transition: transform 0.18s ease, opacity 0.18s ease;
}

button:hover {
  transform: translateY(-1px);
}

button:disabled {
  opacity: 0.6;
  cursor: default;
  transform: none;
}

.primary,
.ghost,
.selector-chip {
  border-radius: 18px;
  padding: 14px 18px;
  font-weight: 800;
}

.compact {
  padding: 12px 16px;
}

.primary {
  background: linear-gradient(135deg, #0f8f79, #13b89b);
  color: white;
}

.ghost {
  background: rgba(241, 245, 249, 0.88);
  color: #10233f;
  border: 1px solid rgba(148, 163, 184, 0.18);
}

.ghost.danger {
  background: rgba(254, 242, 242, 0.95);
  color: #b91c1c;
  border-color: rgba(248, 113, 113, 0.34);
}

.error-box {
  border-radius: 18px;
  padding: 12px 14px;
  font-size: 14px;
  font-weight: 700;
}

.error-box {
  background: rgba(239, 68, 68, 0.12);
  color: #b91c1c;
}

.chip-row,
.row-actions {
  display: flex;
  flex-wrap: wrap;
}

.chip-row {
  gap: 12px;
}

.selector-chip {
  background: rgba(241, 245, 249, 0.92);
  color: #475569;
  border: 1px solid rgba(148, 163, 184, 0.12);
}

.empty-box,
.empty-inline {
  border-radius: 18px;
  background: rgba(241, 245, 249, 0.82);
  border: 1px dashed rgba(148, 163, 184, 0.22);
  color: #64748b;
  padding: 20px;
  text-align: center;
}

.empty-inline {
  width: 100%;
  padding: 14px;
}

.dialog-mask {
  position: fixed;
  inset: 0;
  align-items: center;
  justify-content: center;
  padding: 28px;
  background: rgba(15, 23, 42, 0.26);
  backdrop-filter: blur(4px);
  z-index: 50;
}

.dialog-card {
  width: min(1100px, 100%);
  max-height: calc(100vh - 56px);
  overflow: auto;
  padding: 28px;
  display: grid;
  gap: 20px;
}

.dialog-grid,
.dialog-actions {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}

.dialog-actions {
  display: grid;
}

@media (max-width: 1560px) {
  .product-row-card {
    grid-template-columns: 132px minmax(240px, 1fr) minmax(240px, 1fr) minmax(220px, 0.8fr);
  }

  .product-price-action {
    grid-column: 1 / -1;
  }
}

@media (max-width: 1380px) {
  .filters-card {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 1080px) {
  .stats-grid,
  .dialog-grid,
  .dialog-actions,
  .product-row-card {
    grid-template-columns: 1fr;
  }

  .product-price-action,
  .nested-head,
  .panel-head,
  .dialog-head,
  .media-toolbar,
  .media-section-head {
    flex-direction: column;
    align-items: flex-start;
  }

  .price-box {
    justify-items: start;
    text-align: left;
  }

  .ingredient-picker,
  .ingredient-row {
    grid-template-columns: 1fr;
  }

  .ingredient-actions {
    justify-content: flex-start;
  }

  .cover-thumb {
    width: 100%;
    height: 180px;
  }
}
</style>
